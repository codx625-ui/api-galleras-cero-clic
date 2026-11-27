using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SilogisApi.Data;
using SilogisApi.Models;

namespace SilogisApi.Controllers
{
    [ApiController]
    [Route("api/portada")]
    [AllowAnonymous]
    [EnableRateLimiting("tv-publico")]
    public class PortadaPublicaController : ControllerBase
    {
        private const string ClaveCacheResumen = "portada_publica_resumen_v1";
        private static readonly TimeSpan DuracionCache = TimeSpan.FromSeconds(20);

        private readonly ApplicationDbContext _context;
        private readonly IMemoryCache _memoria;

        public PortadaPublicaController(
            ApplicationDbContext context,
            IMemoryCache memoria)
        {
            _context = context;
            _memoria = memoria;
        }

        [HttpGet("resumen")]
        public async Task<ActionResult<ResumenPortadaPublicaDto>> ObtenerResumen(CancellationToken cancelar)
        {
            if (_memoria.TryGetValue(ClaveCacheResumen, out ResumenPortadaPublicaDto? enCache)
                && enCache is not null)
            {
                return Ok(enCache);
            }

            var totalColiseosActivos = await _context.EmpresasColiseo
                .IgnoreQueryFilters()
                .AsNoTracking()
                .CountAsync(e => e.Activa, cancelar);

            var totalPeleasRegistradas = await _context.PeleasCombate
                .IgnoreQueryFilters()
                .AsNoTracking()
                .CountAsync(cancelar);

            var eventosCrudos = await _context.EventosGallera
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(e => e.Empresa)
                .Where(e => e.VisibleEnPortada
                    && e.Estado != EstadoEvento.Configuracion
                    && !e.TvPublicaRevocada)
                .Where(e => e.Empresa == null || e.Empresa.Activa)
                .OrderBy(e =>
                    e.Estado == EstadoEvento.EnProgreso ? 0
                    : e.Estado == EstadoEvento.InscripcionAbierta ? 1
                    : e.Estado == EstadoEvento.InscripcionCerrada ? 2
                    : 3)
                .ThenByDescending(e => e.Fecha)
                .Take(9)
                .ToListAsync(cancelar);

            var eventoIds = eventosCrudos.Select(e => e.Id).ToList();

            var conteoGalponesPorEvento = eventoIds.Count == 0
                ? new Dictionary<int, int>()
                : await _context.Galpones
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(g => eventoIds.Contains(g.EventoId))
                    .GroupBy(g => g.EventoId)
                    .Select(g => new { EventoId = g.Key, Cantidad = g.Count() })
                    .ToDictionaryAsync(x => x.EventoId, x => x.Cantidad, cancelar);

            var conteoPeleasPorEvento = eventoIds.Count == 0
                ? new Dictionary<int, (int Total, int Finalizadas)>()
                : (await _context.PeleasCombate
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(p => eventoIds.Contains(p.EventoId))
                    .GroupBy(p => p.EventoId)
                    .Select(g => new
                    {
                        EventoId = g.Key,
                        Total = g.Count(),
                        Finalizadas = g.Count(p =>
                            p.Estado == EstadoPelea.Finalizada || p.Estado == EstadoPelea.Descalificada)
                    })
                    .ToListAsync(cancelar))
                    .ToDictionary(x => x.EventoId, x => (x.Total, x.Finalizadas));

            var cartelera = new List<EventoPortadaPublicaDto>(eventosCrudos.Count);
            EventoGallera? eventoEnVivoEntidad = null;
            EventoPortadaPublicaDto? eventoDestacadoEnVivo = null;

            foreach (var ev in eventosCrudos)
            {
                if (!MapeadorPortadaPublica.EsEventoVisibleEnPortada(ev))
                {
                    continue;
                }

                conteoGalponesPorEvento.TryGetValue(ev.Id, out var totalGalpones);
                conteoPeleasPorEvento.TryGetValue(ev.Id, out var conteoPeleas);

                var dto = MapeadorPortadaPublica.ConvertirEvento(
                    ev,
                    ev.Empresa?.NombreComercial,
                    ev.Empresa?.Ciudad,
                    totalGalpones,
                    conteoPeleas.Total,
                    conteoPeleas.Finalizadas,
                    incluirCodigoTv: ev.CompartirTvEnPortada);

                cartelera.Add(dto);

                if (eventoDestacadoEnVivo is null && ev.Estado == EstadoEvento.EnProgreso)
                {
                    eventoDestacadoEnVivo = dto;
                    eventoEnVivoEntidad = ev;
                }
            }

            PeleaPortadaPublicaDto? peleaDestacada = null;
            if (eventoEnVivoEntidad is not null)
            {
                var pelea = await _context.PeleasCombate
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(p => p.EventoId == eventoEnVivoEntidad.Id
                        && (p.Estado == EstadoPelea.EnRuedo
                            || p.Estado == EstadoPelea.Pausada
                            || p.Estado == EstadoPelea.Programada))
                    .OrderBy(p =>
                        p.Estado == EstadoPelea.EnRuedo ? 0
                        : p.Estado == EstadoPelea.Pausada ? 1
                        : 2)
                    .ThenBy(p => p.NumeroPelea)
                    .Select(p => new
                    {
                        p.NumeroPelea,
                        p.Estado,
                        GalponRojo = p.GalloRojo != null && p.GalloRojo.Galpon != null
                            ? p.GalloRojo.Galpon.NombreGalpon
                            : null,
                        GalponAzul = p.GalloAzul != null && p.GalloAzul.Galpon != null
                            ? p.GalloAzul.Galpon.NombreGalpon
                            : null,
                        AnilloRojo = p.GalloRojo != null ? p.GalloRojo.NumeroAnillo : null,
                        AnilloAzul = p.GalloAzul != null ? p.GalloAzul.NumeroAnillo : null
                    })
                    .FirstOrDefaultAsync(cancelar);

                if (pelea is not null)
                {
                    peleaDestacada = MapeadorPortadaPublica.ConvertirPeleaDestacada(
                        pelea.NumeroPelea,
                        pelea.Estado,
                        pelea.GalponRojo,
                        pelea.GalponAzul,
                        pelea.AnilloRojo,
                        pelea.AnilloAzul,
                        eventoEnVivoEntidad.CompartirTvEnPortada ? eventoDestacadoEnVivo?.CodigoPublicoTv : null);
                }
            }

            var totalEventosActivos = cartelera.Count(e => e.Estado != EstadoEvento.Finalizado);

            var resumen = new ResumenPortadaPublicaDto
            {
                FechaConsultaUtc = DateTimeOffset.UtcNow,
                TotalColiseosActivos = totalColiseosActivos,
                TotalEventosActivos = totalEventosActivos,
                TotalPeleasRegistradas = totalPeleasRegistradas,
                EventoDestacadoEnVivo = eventoDestacadoEnVivo,
                PeleaDestacadaEnVivo = peleaDestacada,
                EventosCartelera = cartelera
            };

            _memoria.Set(ClaveCacheResumen, resumen, DuracionCache);
            return Ok(resumen);
        }
    }
}
