using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SilogisApi.Atributos;
using SilogisApi.Data;
using SilogisApi.Filtros;
using SilogisApi.Models;
using SilogisApi.Services;

namespace SilogisApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TaquillaController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly IAutenticacionServicio _autenticacionServicio;
        private readonly AdministradorTransmisionesApuestas _transmisionesApuestas;
        private readonly AdministradorTransmisionesTorneo _transmisionesTorneo;

        public TaquillaController(
            ApplicationDbContext context,
            IAutenticacionServicio autenticacionServicio,
            AdministradorTransmisionesApuestas transmisionesApuestas,
            AdministradorTransmisionesTorneo transmisionesTorneo)
        {
            _context = context;
            _autenticacionServicio = autenticacionServicio;
            _transmisionesApuestas = transmisionesApuestas;
            _transmisionesTorneo = transmisionesTorneo;
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.Taquilla, RolUsuario.Tesorero)]
        [HttpGet]
        public async Task<ActionResult<ResumenTaquillaDto>> ObtenerResumen([FromQuery] int eventoId)
        {
            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return NotFound("Evento no encontrado.");
            }

            var ventas = await _context.VentasTaquilla
                .AsNoTracking()
                .Where(v => v.EventoId == eventoId)
                .OrderByDescending(v => v.FechaVenta)
                .ToListAsync();

            var totalBoletos = ventas.Sum(v => v.CantidadBoletos + v.CantidadNinos);
            var totalRecaudado = ventas.Sum(v => v.TotalSoles);

            var boletosPorTipo = ventas
                .GroupBy(v => v.TipoEntrada)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.CantidadBoletos));

            var recaudacionPorMetodo = ventas
                .GroupBy(v => v.MetodoPago)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.TotalSoles));

            var resumen = new ResumenTaquillaDto
            {
                EventoId = eventoId,
                TotalBoletosVendidos = totalBoletos > 0 ? totalBoletos : evento.CantidadEntradasVendidas,
                TotalRecaudadoSoles = totalRecaudado > 0 ? totalRecaudado : (evento.CantidadEntradasVendidas * evento.PrecioEntradaTaquillaSoles),
                BoletosPorTipo = boletosPorTipo,
                RecaudacionPorMetodo = recaudacionPorMetodo,
                Ventas = ventas
            };

            return Ok(resumen);
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.Taquilla)]
        [HttpPost]
        public async Task<ActionResult<VentaTaquilla>> RegistrarVenta([FromBody] PeticionVentaTaquillaDto peticion)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var evento = await _context.EventosGallera.FirstOrDefaultAsync(e => e.Id == peticion.EventoId);
            if (evento is null)
            {
                return NotFound("Evento no encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest(new { mensaje = "No se pueden registrar ventas en un evento finalizado." });
            }

            if (peticion.CantidadBoletos <= 0)
            {
                return BadRequest(new { mensaje = "La cantidad de boletos debe ser al menos 1." });
            }

            if (peticion.CantidadNinos < 0 || peticion.CantidadNinos > peticion.CantidadBoletos)
            {
                return BadRequest(new { mensaje = "Cada niño debe estar acompañado por al menos un adulto con boleto." });
            }

            if (peticion.CantidadBoletos > 1000000
                || peticion.CantidadNinos > 1000000
                || peticion.CantidadBoletos + (long)peticion.CantidadNinos > 1000000)
            {
                return BadRequest(new { mensaje = "La cantidad de adultos y niños excede el máximo permitido." });
            }

            if (evento.PrecioEntradaTaquillaSoles <= 0
                || evento.PrecioEntradaTaquillaSoles > 10000m
                || evento.PrecioEntradaNinoSoles < 0
                || evento.PrecioEntradaNinoSoles > 10000m
                || evento.PrecioEntradaTaquillaSoles == evento.PrecioEntradaNinoSoles)
            {
                return BadRequest(new { mensaje = "Las tarifas de adulto y niño deben estar configuradas con valores distintos." });
            }

            if (evento.PrecioEntradaTaquillaSoles != decimal.Round(evento.PrecioEntradaTaquillaSoles, 2)
                || evento.PrecioEntradaNinoSoles != decimal.Round(evento.PrecioEntradaNinoSoles, 2))
            {
                return BadRequest(new { mensaje = "Las tarifas deben expresarse con un máximo de dos decimales." });
            }

            // Validar zona seleccionada y determinar precio unitario por zona
            var tiposValidos = new[] { "General", "Estandar", "Balcon" };
            if (!tiposValidos.Contains(peticion.TipoEntrada))
            {
                return BadRequest(new { mensaje = "El tipo de entrada debe ser General, Estandar o Balcon." });
            }

            var precioUnitario = peticion.TipoEntrada switch
            {
                "Estandar" when evento.PrecioEntradaEstandarSoles > 0 => evento.PrecioEntradaEstandarSoles,
                "Balcon"   when evento.PrecioEntradaBalconSoles   > 0 => evento.PrecioEntradaBalconSoles,
                // Si la zona elegida no tiene precio configurado, cae al precio general
                _ => evento.PrecioEntradaTaquillaSoles
            };

            var metodoPago = peticion.MetodoPago?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(metodoPago) || metodoPago.Length > 50)
            {
                return BadRequest(new { mensaje = "El medio de pago es obligatorio (máximo 50 caracteres)." });
            }

            var numeroComprobante = string.IsNullOrWhiteSpace(peticion.NumeroComprobante)
                ? null
                : peticion.NumeroComprobante.Trim();
            if (numeroComprobante is not null && numeroComprobante.Length > 80)
            {
                return BadRequest(new { mensaje = "El número de comprobante no puede superar los 80 caracteres." });
            }

            var nombreComprador = peticion.NombreComprador?.Trim();
            if (string.IsNullOrWhiteSpace(nombreComprador) || nombreComprador.Length > 500)
            {
                return BadRequest(new { mensaje = "Ingrese el nombre del comprador (máximo 500 caracteres)." });
            }

            var claveIdempotencia = string.IsNullOrWhiteSpace(peticion.ClaveIdempotencia)
                ? null
                : peticion.ClaveIdempotencia.Trim();
            if (claveIdempotencia is not null && claveIdempotencia.Length > 80)
            {
                return BadRequest(new { mensaje = "La clave de idempotencia no puede superar los 80 caracteres." });
            }

            if (claveIdempotencia is not null)
            {
                var ventaExistente = await _context.VentasTaquilla
                    .AsNoTracking()
                    .FirstOrDefaultAsync(v => v.EventoId == peticion.EventoId && v.ClaveIdempotencia == claveIdempotencia);
                if (ventaExistente is not null)
                {
                    return Ok(ventaExistente);
                }
            }

            var montoTotal = peticion.CantidadBoletos * precioUnitario
                + peticion.CantidadNinos * evento.PrecioEntradaNinoSoles;

            if (montoTotal > 9_999_999_999.99m)
            {
                return BadRequest(new { mensaje = "El monto total excede el máximo permitido." });
            }

            var nombreTaquillero = !string.IsNullOrWhiteSpace(usuario.NombreCompleto)
                ? (usuario.NombreCompleto.Length > 100 ? usuario.NombreCompleto[..100] : usuario.NombreCompleto)
                : usuario.NombreUsuario;

            var venta = new VentaTaquilla
            {
                EventoId = peticion.EventoId,
                TipoEntrada = peticion.TipoEntrada,
                CantidadBoletos = peticion.CantidadBoletos,
                CantidadNinos = peticion.CantidadNinos,
                PrecioUnitarioSoles = precioUnitario,
                PrecioUnitarioNinoSoles = evento.PrecioEntradaNinoSoles,
                TotalSoles = montoTotal,
                MetodoPago = metodoPago,
                NumeroComprobante = numeroComprobante,
                NombreComprador = nombreComprador,
                UsuarioTaquilleroId = usuario.Id,
                NombreUsuarioTaquillero = nombreTaquillero,
                ClaveIdempotencia = claveIdempotencia,
                FechaVenta = DateTime.UtcNow
            };

            var incrementoEntradas = peticion.CantidadBoletos + peticion.CantidadNinos;
            var usarTransaccion = _context.Database.IsRelational();
            await using var transaccion = usarTransaccion
                ? await _context.Database.BeginTransactionAsync()
                : null;

            try
            {
                _context.VentasTaquilla.Add(venta);
                await _context.SaveChangesAsync();

                if (usarTransaccion)
                {
                    await _context.EventosGallera
                        .Where(e => e.Id == peticion.EventoId)
                        .ExecuteUpdateAsync(s => s.SetProperty(
                            e => e.CantidadEntradasVendidas,
                            e => e.CantidadEntradasVendidas + incrementoEntradas));
                }
                else
                {
                    evento.CantidadEntradasVendidas += incrementoEntradas;
                    await _context.SaveChangesAsync();
                }

                if (transaccion is not null)
                {
                    await transaccion.CommitAsync();
                }
            }
            catch (DbUpdateException) when (claveIdempotencia is not null)
            {
                if (transaccion is not null)
                {
                    await transaccion.RollbackAsync();
                }
                _context.ChangeTracker.Clear();

                var existenteConcurrente = await _context.VentasTaquilla
                    .AsNoTracking()
                    .FirstOrDefaultAsync(v => v.EventoId == peticion.EventoId && v.ClaveIdempotencia == claveIdempotencia);
                if (existenteConcurrente is not null)
                {
                    return Ok(existenteConcurrente);
                }

                throw;
            }
            catch
            {
                if (transaccion is not null)
                {
                    await transaccion.RollbackAsync();
                }
                throw;
            }

            _transmisionesApuestas.Publicar(peticion.EventoId, "PadronActualizado");
            _transmisionesTorneo.Publicar(peticion.EventoId, "TesoreriaActualizada");

            return Ok(venta);
        }

        private async Task<UsuarioSistema?> ValidarUsuarioAsync()
        {
            if (HttpContext.Items.TryGetValue(AutorizacionApiFiltro.ClaveUsuarioAutenticado, out var autenticado)
                && autenticado is UsuarioSistema usuarioFiltro)
            {
                return usuarioFiltro;
            }

            var encabezado = Request.Headers["Authorization"].ToString();
            if (!encabezado.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var token = encabezado["Bearer ".Length..].Trim();
            return string.IsNullOrWhiteSpace(token)
                ? null
                : await _autenticacionServicio.ValidarTokenAsync(token);
        }

    }
}
