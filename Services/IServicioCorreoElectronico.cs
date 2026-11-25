using System;
using System.Threading.Tasks;

namespace SilogisApi.Services
{
    /// <summary>
    /// Resultado detallado del intento de envío mediante el proveedor de correo activo.
    /// </summary>
    public sealed record ResultadoEnvioCorreo(
        bool Exitoso,
        string? ErrorDetalle = null,
        string? ProveedorUsado = null);

    /// <summary>
    /// Contrato para el servicio de envío de correos electrónicos e invitaciones.
    /// El proveedor se selecciona por variable de entorno (Clerk, SMTP o Resend).
    /// </summary>
    public interface IServicioCorreoElectronico
    {
        /// <summary>
        /// Envía una invitación de activación de cuenta al galponjador designado.
        /// </summary>
        Task<bool> EnviarInvitacionAsync(
            string correoDestino,
            string nombreCompleto,
            string nombreColiseo,
            string codigoColiseo,
            string rolEtiqueta,
            string nombreUsuario,
            string urlActivacion,
            DateTimeOffset expira);

        /// <summary>
        /// Envía una invitación e informa el evento asignado y el detalle exacto del proveedor.
        /// </summary>
        async Task<ResultadoEnvioCorreo> EnviarInvitacionDetalladaAsync(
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
            var exitoso = await EnviarInvitacionAsync(
                correoDestino,
                nombreCompleto,
                nombreColiseo,
                codigoColiseo,
                rolEtiqueta,
                nombreUsuario,
                urlActivacion,
                expira);

            return new ResultadoEnvioCorreo(
                exitoso,
                exitoso ? null : "El proveedor de correo no pudo entregar el mensaje.",
                ObtenerProveedorActivo());
        }

        /// <summary>
        /// Envía un correo de prueba para verificar la configuración antes de invitar galponjadores.
        /// </summary>
        Task<bool> EnviarCorreoPruebaAsync(string correoDestino, string nombreColiseo);

        /// <summary>
        /// Envía un correo de prueba devolviendo el detalle del proveedor si ocurriera un fallo.
        /// </summary>
        async Task<ResultadoEnvioCorreo> EnviarCorreoPruebaDetalladoAsync(
            string correoDestino,
            string nombreColiseo)
        {
            var exitoso = await EnviarCorreoPruebaAsync(correoDestino, nombreColiseo);
            return new ResultadoEnvioCorreo(
                exitoso,
                exitoso ? null : "No se pudo completar el envío de prueba con el proveedor configurado.",
                ObtenerProveedorActivo());
        }

        /// <summary>
        /// Devuelve el nombre del proveedor configurado (Clerk, Smtp o Resend).
        /// </summary>
        string ObtenerProveedorActivo() => string.Empty;

        /// <summary>
        /// Verifica si las variables de entorno de correo están configuradas
        /// (proveedor, remitente, host/key según proveedor).
        /// </summary>
        bool EstaConfigurado();
    }
}
