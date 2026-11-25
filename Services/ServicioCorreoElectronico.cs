using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace SilogisApi.Services
{
    /// <summary>
    /// Servicio de envío de correos electrónicos e invitaciones.
    /// Proveedor configurable vía variable de entorno Correo__Proveedor:
    ///   - "Clerk"  → Invitations API oficial de Clerk
    ///   - "Smtp"   → Gmail u otro servidor SMTP con StartTLS
    ///   - "Resend" → API REST de Resend.com
    /// </summary>
    public class ServicioCorreoElectronico : IServicioCorreoElectronico
    {
        private readonly IConfiguration _configuracion;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<ServicioCorreoElectronico> _logger;

        // Zona horaria Lima con respaldo seguro para contenedores Linux sin tzdata
        private static readonly TimeZoneInfo _zonaLima = ResolverZonaLima();

        private static TimeZoneInfo ResolverZonaLima()
        {
            foreach (var id in new[] { "America/Lima", "SA Pacific Standard Time" })
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(id);
                }
                catch (TimeZoneNotFoundException)
                {
                }
                catch (InvalidTimeZoneException)
                {
                }
            }

            return TimeZoneInfo.CreateCustomTimeZone("Lima-UTC-5", TimeSpan.FromHours(-5), "Hora de Lima", "Hora de Lima");
        }

        public ServicioCorreoElectronico(
            IConfiguration configuracion,
            IHttpClientFactory httpClientFactory,
            ILogger<ServicioCorreoElectronico> logger)
        {
            _configuracion = configuracion;
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        // ─────────────────────────────────────────────────────────────────
        // Verificación de configuración
        // ─────────────────────────────────────────────────────────────────

        public string ObtenerProveedorActivo()
        {
            return (_configuracion["Correo:Proveedor"] ?? string.Empty).Trim();
        }

        public bool EstaConfigurado()
        {
            var proveedor = ObtenerProveedorActivo();
            if (string.IsNullOrWhiteSpace(proveedor))
            {
                return false;
            }

            if (string.Equals(proveedor, "Clerk", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(_configuracion["Clerk:ClaveSecreta"]) ||
                       !string.IsNullOrWhiteSpace(_configuracion["CLERK_SECRET_KEY"]);
            }

            if (string.Equals(proveedor, "Smtp", StringComparison.OrdinalIgnoreCase))
            {
                return
                    !string.IsNullOrWhiteSpace(_configuracion["Correo:SmtpHost"]) &&
                    !string.IsNullOrWhiteSpace(_configuracion["Correo:SmtpUsuario"]) &&
                    !string.IsNullOrWhiteSpace(_configuracion["Correo:SmtpClave"]) &&
                    !string.IsNullOrWhiteSpace(_configuracion["Correo:RemitenteCorreo"]);
            }

            if (string.Equals(proveedor, "Resend", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(_configuracion["Correo:ResendApiKey"]) &&
                       !string.IsNullOrWhiteSpace(_configuracion["Correo:RemitenteCorreo"]);
            }

            return false;
        }

        // ─────────────────────────────────────────────────────────────────
        // Envío de invitación real al galponjador
        // ─────────────────────────────────────────────────────────────────

        public async Task<bool> EnviarInvitacionAsync(
            string correoDestino,
            string nombreCompleto,
            string nombreColiseo,
            string codigoColiseo,
            string rolEtiqueta,
            string nombreUsuario,
            string urlActivacion,
            DateTimeOffset expira)
        {
            var resultado = await EnviarInvitacionDetalladaAsync(
                correoDestino,
                nombreCompleto,
                nombreColiseo,
                codigoColiseo,
                rolEtiqueta,
                nombreUsuario,
                urlActivacion,
                expira);

            return resultado.Exitoso;
        }

        public async Task<ResultadoEnvioCorreo> EnviarInvitacionDetalladaAsync(
            string correoDestino,
            string nombreCompleto,
            string nombreColiseo,
            string codigoColiseo,
            string rolEtiqueta,
            string nombreUsuario,
            string urlActivacion,
            DateTimeOffset expira,
            string? nombreEvento = null)
        {
            var proveedor = ObtenerProveedorActivo();
            if (string.Equals(proveedor, "Clerk", StringComparison.OrdinalIgnoreCase))
            {
                return await EnviarViaClerkDetalladoAsync(
                    correoDestino,
                    urlActivacion,
                    nombreColiseo,
                    codigoColiseo,
                    rolEtiqueta,
                    nombreUsuario,
                    nombreEvento);
            }

            var sufijoEvento = string.IsNullOrWhiteSpace(nombreEvento)
                ? string.Empty
                : $" · {nombreEvento.Trim()}";
            var asunto = $"Invitación al equipo de {nombreColiseo.Trim()}{sufijoEvento}";
            var expiracionLima = TimeZoneInfo.ConvertTime(expira, _zonaLima);
            var fechaExpiraTexto = expiracionLima.ToString("dd/MM/yyyy 'a las' HH:mm");
            var cuerpoHtml = ConstruirPlantillaInvitacion(
                nombreCompleto,
                nombreColiseo,
                codigoColiseo,
                rolEtiqueta,
                nombreUsuario,
                urlActivacion,
                fechaExpiraTexto,
                nombreEvento);

            var lineaEvento = string.IsNullOrWhiteSpace(nombreEvento)
                ? string.Empty
                : $"Evento asignado: {nombreEvento}\n";
            var cuerpoTexto =
                $"Hola {nombreCompleto},\n\n" +
                $"Has sido designado como {rolEtiqueta} en {nombreColiseo} ({codigoColiseo}).\n" +
                lineaEvento +
                $"Tu usuario: @{nombreUsuario}\n\n" +
                $"Activa tu cuenta antes del {fechaExpiraTexto} (hora Lima):\n{urlActivacion}\n\n" +
                "Si no esperabas este correo, ignóralo.";

            return await EnviarDetalladoAsync(correoDestino, nombreCompleto, asunto, cuerpoHtml, cuerpoTexto);
        }

        // ─────────────────────────────────────────────────────────────────
        // Correo de prueba de configuración
        // ─────────────────────────────────────────────────────────────────

        public async Task<bool> EnviarCorreoPruebaAsync(string correoDestino, string nombreColiseo)
        {
            var resultado = await EnviarCorreoPruebaDetalladoAsync(correoDestino, nombreColiseo);
            return resultado.Exitoso;
        }

        public async Task<ResultadoEnvioCorreo> EnviarCorreoPruebaDetalladoAsync(
            string correoDestino,
            string nombreColiseo)
        {
            var proveedor = ObtenerProveedorActivo();
            if (string.Equals(proveedor, "Clerk", StringComparison.OrdinalIgnoreCase))
            {
                var urlBase = _configuracion["Aplicacion:UrlFrontend"] ?? "http://localhost:3000";
                return await EnviarViaClerkDetalladoAsync(
                    correoDestino,
                    $"{urlBase.TrimEnd('/')}/login",
                    nombreColiseo,
                    "COL-PRUEBA",
                    "Administrador",
                    "duenio",
                    null);
            }

            var asunto = $"[Prueba] Configuración de correo — {nombreColiseo.Trim()}";
            var cuerpoHtml = $"""
                <div style="font-family:Arial,sans-serif;max-width:560px;margin:0 auto;padding:24px;background:#0a0a0a;color:#e5e5e5;border-radius:8px;">
                  <h2 style="color:#d4a843;margin-top:0;">Correo de prueba exitoso</h2>
                  <p>La configuración de correo del coliseo <strong>{WebUtility.HtmlEncode(nombreColiseo)}</strong> funciona correctamente.</p>
                  <p style="color:#9ca3af;font-size:13px;">Puedes comenzar a invitar trabajadores con el botón "Enviar invitación por correo".</p>
                </div>
                """;
            var cuerpoTexto = $"Prueba de correo exitosa para el coliseo {nombreColiseo}.";

            return await EnviarDetalladoAsync(correoDestino, "Administrador", asunto, cuerpoHtml, cuerpoTexto);
        }

        // ─────────────────────────────────────────────────────────────────
        // Despacho interno según proveedor configurado
        // ─────────────────────────────────────────────────────────────────

        private async Task<ResultadoEnvioCorreo> EnviarDetalladoAsync(
            string correoDestino,
            string nombreDestinatario,
            string asunto,
            string cuerpoHtml,
            string cuerpoTexto)
        {
            var proveedor = ObtenerProveedorActivo();

            try
            {
                if (string.Equals(proveedor, "Smtp", StringComparison.OrdinalIgnoreCase))
                {
                    var okSmtp = await EnviarViaSmtpAsync(correoDestino, nombreDestinatario, asunto, cuerpoHtml, cuerpoTexto);
                    return new ResultadoEnvioCorreo(
                        okSmtp,
                        okSmtp ? null : "El servidor SMTP no pudo entregar el mensaje.",
                        "Smtp");
                }

                if (string.Equals(proveedor, "Resend", StringComparison.OrdinalIgnoreCase))
                {
                    return await EnviarViaResendDetalladoAsync(correoDestino, asunto, cuerpoHtml, cuerpoTexto);
                }

                _logger.LogWarning("Correo__Proveedor no configurado o desconocido: '{Proveedor}'", proveedor);
                return new ResultadoEnvioCorreo(
                    false,
                    "El proveedor de correo no está configurado en el servidor.",
                    proveedor);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al enviar correo a {Destino} vía {Proveedor}", correoDestino, proveedor);
                return new ResultadoEnvioCorreo(
                    false,
                    "No se pudo entregar el correo con el proveedor configurado. Verifique los ajustes de correo del servidor.",
                    proveedor);
            }
        }

        // ─────────────────────────────────────────────────────────────────
        // Proveedor SMTP con MailKit
        // ─────────────────────────────────────────────────────────────────

        private async Task<bool> EnviarViaSmtpAsync(
            string correoDestino,
            string nombreDestinatario,
            string asunto,
            string cuerpoHtml,
            string cuerpoTexto)
        {
            var host = _configuracion["Correo:SmtpHost"] ?? "smtp.gmail.com";
            var puerto = _configuracion.GetValue<int?>("Correo:SmtpPuerto") ?? 587;
            var usuario = _configuracion["Correo:SmtpUsuario"] ?? string.Empty;
            var clave = _configuracion["Correo:SmtpClave"] ?? string.Empty;
            var remitenteCorreo = _configuracion["Correo:RemitenteCorreo"] ?? usuario;
            var remitenteNombre = _configuracion["Correo:RemitenteNombre"] ?? "Coliseo Gallero";

            var mensaje = new MimeMessage();
            mensaje.From.Add(new MailboxAddress(remitenteNombre, remitenteCorreo));
            mensaje.To.Add(new MailboxAddress(nombreDestinatario, correoDestino));
            mensaje.Subject = asunto;

            var cuerpo = new BodyBuilder
            {
                HtmlBody = cuerpoHtml,
                TextBody = cuerpoTexto
            };
            mensaje.Body = cuerpo.ToMessageBody();

            using var cliente = new SmtpClient();
            cliente.Timeout = 10_000;

            await cliente.ConnectAsync(host, puerto, SecureSocketOptions.Auto);
            await cliente.AuthenticateAsync(usuario, clave);
            await cliente.SendAsync(mensaje);
            await cliente.DisconnectAsync(quit: true);

            _logger.LogInformation("Correo enviado vía SMTP a {Destino}", correoDestino);
            return true;
        }

        // ─────────────────────────────────────────────────────────────────
        // Proveedor Resend
        // ─────────────────────────────────────────────────────────────────

        private async Task<ResultadoEnvioCorreo> EnviarViaResendDetalladoAsync(
            string correoDestino,
            string asunto,
            string cuerpoHtml,
            string cuerpoTexto)
        {
            var apiKey = _configuracion["Correo:ResendApiKey"] ?? string.Empty;
            var remitenteCorreo = _configuracion["Correo:RemitenteCorreo"] ?? string.Empty;
            var remitenteNombre = _configuracion["Correo:RemitenteNombre"] ?? "Coliseo Gallero";

            var payload = new
            {
                from = $"{remitenteNombre} <{remitenteCorreo}>",
                to = new[] { correoDestino },
                subject = asunto,
                html = cuerpoHtml,
                text = cuerpoTexto
            };

            var cliente = _httpClientFactory.CreateClient();
            cliente.Timeout = TimeSpan.FromSeconds(10);
            cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            var contenido = new StringContent(
                JsonSerializer.Serialize(payload),
                Encoding.UTF8,
                "application/json");

            var respuesta = await cliente.PostAsync("https://api.resend.com/emails", contenido);

            if (respuesta.IsSuccessStatusCode)
            {
                _logger.LogInformation("Correo enviado vía Resend a {Destino}", correoDestino);
                return new ResultadoEnvioCorreo(true, null, "Resend");
            }

            var error = await respuesta.Content.ReadAsStringAsync();
            _logger.LogError("Resend rechazó el correo a {Destino}: {Error}", correoDestino, error);
            return new ResultadoEnvioCorreo(
                false,
                "Resend rechazó el envío del correo. Verifica la clave API y el remitente.",
                "Resend");
        }

        // ─────────────────────────────────────────────────────────────────
        // Proveedor Clerk (Invitations API oficial de Clerk)
        // ─────────────────────────────────────────────────────────────────

        private async Task<ResultadoEnvioCorreo> EnviarViaClerkDetalladoAsync(
            string correoDestino,
            string urlRedireccion,
            string nombreColiseo,
            string codigoColiseo,
            string rolEtiqueta,
            string nombreUsuario,
            string? nombreEvento)
        {
            var claveSecreta = (_configuracion["Clerk:ClaveSecreta"] ?? _configuracion["CLERK_SECRET_KEY"])?.Trim();
            if (string.IsNullOrWhiteSpace(claveSecreta))
            {
                _logger.LogError("No se configuró Clerk:ClaveSecreta ni CLERK_SECRET_KEY en la API.");
                return new ResultadoEnvioCorreo(
                    false,
                    "Falta configurar la clave secreta de Clerk en el servidor.",
                    "Clerk");
            }

            var correoNormalizado = correoDestino.Trim().ToLowerInvariant();
            try
            {
                var cliente = _httpClientFactory.CreateClient();
                cliente.Timeout = TimeSpan.FromSeconds(10);
                cliente.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", claveSecreta);

                var metadatos = new Dictionary<string, string>
                {
                    { "coliseo", nombreColiseo },
                    { "codigoColiseo", codigoColiseo },
                    { "rol", rolEtiqueta },
                    { "nombreUsuario", nombreUsuario }
                };
                if (!string.IsNullOrWhiteSpace(nombreEvento))
                {
                    metadatos["evento"] = nombreEvento.Trim();
                }

                var payload = new
                {
                    email_address = correoNormalizado,
                    redirect_url = urlRedireccion,
                    public_metadata = metadatos,
                    notify = true,
                    ignore_existing = true
                };

                var jsonPayload = JsonSerializer.Serialize(payload);
                using var contenidoInicial = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
                var respuesta = await cliente.PostAsync("https://api.clerk.com/v1/invitations", contenidoInicial);

                if (respuesta.IsSuccessStatusCode)
                {
                    _logger.LogInformation("Invitación despachada con éxito vía Clerk a {Destino}", correoNormalizado);
                    return new ResultadoEnvioCorreo(true, null, "Clerk");
                }

                var detalleError = await respuesta.Content.ReadAsStringAsync();

                // Si existe una invitación pendiente previa en Clerk para ese correo, la revocamos y reintentamos una vez.
                if (EsErrorInvitacionPendienteDuplicada(respuesta.StatusCode, detalleError))
                {
                    var revocadas = await RevocarInvitacionesPendientesClerkAsync(cliente, correoNormalizado);
                    if (revocadas > 0)
                    {
                        using var contenidoReintento = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
                        var respuestaReintento = await cliente.PostAsync("https://api.clerk.com/v1/invitations", contenidoReintento);
                        if (respuestaReintento.IsSuccessStatusCode)
                        {
                            _logger.LogInformation(
                                "Invitación reemitida vía Clerk tras revocar {Cantidad} invitación(es) previa(s) para {Destino}",
                                revocadas,
                                correoNormalizado);
                            return new ResultadoEnvioCorreo(true, null, "Clerk");
                        }

                        detalleError = await respuestaReintento.Content.ReadAsStringAsync();
                    }
                }

                _logger.LogError(
                    "Clerk rechazó el envío de invitación a {Destino} ({Codigo}): {Error}",
                    correoNormalizado,
                    (int)respuesta.StatusCode,
                    detalleError);

                var mensajeLegible = ExtraerMensajeErrorClerk(detalleError, respuesta.StatusCode);
                return new ResultadoEnvioCorreo(false, mensajeLegible, "Clerk");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error de red al llamar a la API de invitaciones de Clerk para {Destino}", correoNormalizado);
                return new ResultadoEnvioCorreo(
                    false,
                    "No se pudo conectar con la API de Clerk para enviar la invitación.",
                    "Clerk");
            }
        }

        private static bool EsErrorInvitacionPendienteDuplicada(HttpStatusCode codigo, string cuerpoError)
        {
            if (codigo != HttpStatusCode.BadRequest && codigo != HttpStatusCode.UnprocessableEntity)
            {
                return false;
            }

            var texto = cuerpoError.ToLowerInvariant();
            return texto.Contains("duplicate", StringComparison.Ordinal)
                || texto.Contains("already", StringComparison.Ordinal)
                || texto.Contains("pending", StringComparison.Ordinal);
        }

        private async Task<int> RevocarInvitacionesPendientesClerkAsync(HttpClient cliente, string correoNormalizado)
        {
            var urlLista = $"https://api.clerk.com/v1/invitations?status=pending&query={Uri.EscapeDataString(correoNormalizado)}&limit=20";
            using var respLista = await cliente.GetAsync(urlLista);
            if (!respLista.IsSuccessStatusCode)
            {
                return 0;
            }

            var jsonLista = await respLista.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(jsonLista))
            {
                return 0;
            }

            var revocadas = 0;
            using var doc = JsonDocument.Parse(jsonLista);
            JsonElement arreglo = doc.RootElement;
            if (arreglo.ValueKind == JsonValueKind.Object && arreglo.TryGetProperty("data", out var dataProp))
            {
                arreglo = dataProp;
            }

            if (arreglo.ValueKind != JsonValueKind.Array)
            {
                return 0;
            }

            foreach (var item in arreglo.EnumerateArray())
            {
                var id = item.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
                var correo = item.TryGetProperty("email_address", out var emailProp) ? emailProp.GetString() : null;

                if (string.IsNullOrWhiteSpace(id)
                    || !string.Equals(correo?.Trim(), correoNormalizado, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                using var contenidoVacio = new StringContent("{}", Encoding.UTF8, "application/json");
                using var respRevocar = await cliente.PostAsync(
                    $"https://api.clerk.com/v1/invitations/{Uri.EscapeDataString(id)}/revoke",
                    contenidoVacio);

                if (respRevocar.IsSuccessStatusCode)
                {
                    revocadas++;
                }
            }

            return revocadas;
        }

        private static string ExtraerMensajeErrorClerk(string cuerpoError, HttpStatusCode codigo)
        {
            if (!string.IsNullOrWhiteSpace(cuerpoError))
            {
                try
                {
                    using var doc = JsonDocument.Parse(cuerpoError);
                    if (doc.RootElement.TryGetProperty("errors", out var errores)
                        && errores.ValueKind == JsonValueKind.Array
                        && errores.GetArrayLength() > 0)
                    {
                        var primero = errores[0];
                        var codigoClerk = primero.TryGetProperty("code", out var codeProp)
                            ? codeProp.GetString() ?? string.Empty
                            : string.Empty;
                        var msgClerk = primero.TryGetProperty("long_message", out var longProp)
                            ? longProp.GetString()
                            : primero.TryGetProperty("message", out var msgProp)
                                ? msgProp.GetString()
                                : null;

                        if (codigoClerk.Contains("duplicate", StringComparison.OrdinalIgnoreCase))
                        {
                            return "Ya existe una invitación activa en Clerk para ese correo electrónico.";
                        }

                        if (!string.IsNullOrWhiteSpace(msgClerk))
                        {
                            return $"Clerk rechazó la invitación: {msgClerk}";
                        }
                    }
                }
                catch (JsonException)
                {
                    // Continuar con mensaje genérico en español
                }
            }

            return codigo == HttpStatusCode.Unauthorized || codigo == HttpStatusCode.Forbidden
                ? "La clave secreta de Clerk no fue aceptada por la API de invitaciones."
                : "Clerk no pudo procesar el envío de la invitación. Verifica el correo del destinatario y la configuración de Clerk.";
        }

        // ─────────────────────────────────────────────────────────────────
        // Plantilla HTML de invitación (para proveedores SMTP / Resend)
        // ─────────────────────────────────────────────────────────────────

        private static string ConstruirPlantillaInvitacion(
            string nombreCompleto,
            string nombreColiseo,
            string codigoColiseo,
            string rolEtiqueta,
            string nombreUsuario,
            string urlActivacion,
            string fechaExpira,
            string? nombreEvento)
        {
            var nombreSafe = WebUtility.HtmlEncode(nombreCompleto);
            var coliseoSafe = WebUtility.HtmlEncode(nombreColiseo);
            var codigoSafe = WebUtility.HtmlEncode(codigoColiseo);
            var rolSafe = WebUtility.HtmlEncode(rolEtiqueta);
            var usuarioSafe = WebUtility.HtmlEncode(nombreUsuario);
            var urlSafe = WebUtility.HtmlEncode(urlActivacion);
            var fechaSafe = WebUtility.HtmlEncode(fechaExpira);
            var filaEventoHtml = string.IsNullOrWhiteSpace(nombreEvento)
                ? string.Empty
                : $"""
                                      <tr>
                                        <td style="color:#6b7280;font-size:12px;padding-bottom:12px;">Evento</td>
                                        <td style="color:#e5e5e5;font-size:14px;padding-bottom:12px;">{WebUtility.HtmlEncode(nombreEvento)}</td>
                                      </tr>
                  """;

            return $"""
                <!DOCTYPE html>
                <html lang="es">
                <head>
                  <meta charset="UTF-8"/>
                  <meta name="viewport" content="width=device-width,initial-scale=1"/>
                  <title>Invitación al equipo</title>
                </head>
                <body style="margin:0;padding:0;background:#111111;font-family:Arial,Helvetica,sans-serif;">
                  <table width="100%" cellpadding="0" cellspacing="0" style="background:#111111;padding:40px 0;">
                    <tr>
                      <td align="center">
                        <table width="560" cellpadding="0" cellspacing="0" style="background:#1a1a1a;border-radius:12px;overflow:hidden;border:1px solid #2a2a2a;">

                          <tr>
                            <td style="background:#0a0a0a;padding:28px 32px;border-bottom:2px solid #d4a843;">
                              <p style="margin:0;color:#9ca3af;font-size:11px;text-transform:uppercase;letter-spacing:2px;">Sistema de Gestión Gallera</p>
                              <h1 style="margin:8px 0 0;color:#d4a843;font-size:22px;font-weight:700;">{coliseoSafe}</h1>
                              <p style="margin:4px 0 0;color:#6b7280;font-size:12px;">Código: {codigoSafe}</p>
                            </td>
                          </tr>

                          <tr>
                            <td style="padding:32px;">
                              <h2 style="margin:0 0 16px;color:#e5e5e5;font-size:18px;">Hola, {nombreSafe}</h2>
                              <p style="margin:0 0 24px;color:#9ca3af;font-size:15px;line-height:1.6;">
                                Has sido designado como miembro del equipo de <strong style="color:#e5e5e5;">{coliseoSafe}</strong>.
                                A continuación encontrarás los datos de tu puesto:
                              </p>

                              <table width="100%" cellpadding="0" cellspacing="0" style="background:#0f0f0f;border-radius:8px;border:1px solid #2a2a2a;margin-bottom:28px;">
                                <tr>
                                  <td style="padding:20px 24px;">
                                    <table width="100%" cellpadding="0" cellspacing="0">
                                      <tr>
                                        <td style="color:#6b7280;font-size:12px;padding-bottom:12px;width:40%;">Rol asignado</td>
                                        <td style="color:#d4a843;font-size:14px;font-weight:600;padding-bottom:12px;">{rolSafe}</td>
                                      </tr>
                                      {filaEventoHtml}
                                      <tr>
                                        <td style="color:#6b7280;font-size:12px;padding-bottom:12px;">Usuario</td>
                                        <td style="color:#e5e5e5;font-size:14px;font-family:monospace;padding-bottom:12px;">@{usuarioSafe}</td>
                                      </tr>
                                      <tr>
                                        <td style="color:#6b7280;font-size:12px;">Coliseo</td>
                                        <td style="color:#e5e5e5;font-size:14px;font-family:monospace;">{codigoSafe}</td>
                                      </tr>
                                    </table>
                                  </td>
                                </tr>
                              </table>

                              <table width="100%" cellpadding="0" cellspacing="0" style="margin-bottom:24px;">
                                <tr>
                                  <td align="center">
                                    <a href="{urlSafe}"
                                       style="display:inline-block;background:#d4a843;color:#000000;text-decoration:none;font-size:15px;font-weight:700;padding:14px 36px;border-radius:8px;letter-spacing:0.3px;">
                                      Activar mi cuenta
                                    </a>
                                  </td>
                                </tr>
                              </table>

                              <p style="margin:0 0 8px;color:#6b7280;font-size:12px;text-align:center;">
                                Este enlace vence el <strong style="color:#9ca3af;">{fechaSafe}</strong> (hora de Lima).
                              </p>
                              <p style="margin:0;color:#4b5563;font-size:11px;text-align:center;">
                                Si no esperabas esta invitación, puedes ignorar este correo.
                              </p>
                            </td>
                          </tr>

                          <tr>
                            <td style="padding:16px 32px;background:#0a0a0a;border-top:1px solid #2a2a2a;text-align:center;">
                              <p style="margin:0;color:#4b5563;font-size:11px;">Sistema de Gestión Gallera — {coliseoSafe}</p>
                            </td>
                          </tr>

                        </table>
                      </td>
                    </tr>
                  </table>
                </body>
                </html>
                """;
        }
    }
}
