using System;
using System.Collections.Generic;
using SilogisApi.Services;

namespace SilogisApi.Models
{
    public class EventoPortadaPublicaDto
    {
        public string Nombre { get; set; } = string.Empty;
        public string NombreColiseo { get; set; } = string.Empty;
        public string Ciudad { get; set; } = "Lima";
        public string? Ubicacion { get; set; }
        public DateTimeOffset Fecha { get; set; }
        public EstadoEvento Estado { get; set; }
        public int TotalGalpones { get; set; }
        public int TotalPeleas { get; set; }
        public int PeleasFinalizadas { get; set; }
        public string? CodigoPublicoTv { get; set; }
    }

    public class PeleaPortadaPublicaDto
    {
        public int NumeroPelea { get; set; }
        public EstadoPelea Estado { get; set; }
        public string GalponRojo { get; set; } = string.Empty;
        public string GalponAzul { get; set; } = string.Empty;
        public string AnilloRojo { get; set; } = string.Empty;
        public string AnilloAzul { get; set; } = string.Empty;
        public string? CodigoPublicoTv { get; set; }
    }

    public class ResumenPortadaPublicaDto
    {
        public DateTimeOffset FechaConsultaUtc { get; set; } = DateTimeOffset.UtcNow;
        public int TotalColiseosActivos { get; set; }
        public int TotalEventosActivos { get; set; }
        public int TotalPeleasRegistradas { get; set; }
        public EventoPortadaPublicaDto? EventoDestacadoEnVivo { get; set; }
        public PeleaPortadaPublicaDto? PeleaDestacadaEnVivo { get; set; }
        public List<EventoPortadaPublicaDto> EventosCartelera { get; set; } = new();
    }

    /// <summary>
    /// Proyecta únicamente campos públicos en lista blanca para la portada principal.
    /// Nunca expone datos financieros, usuarios, correos, documentos ni códigos TV revocados.
    /// </summary>
    public static class MapeadorPortadaPublica
    {
        public static bool EsEventoVisibleEnPortada(EventoGallera evento)
        {
            return evento.Estado != EstadoEvento.Configuracion && !evento.TvPublicaRevocada;
        }

        public static string? ResolverCodigoPublicoVisible(EventoGallera evento)
        {
            if (evento.Estado == EstadoEvento.Finalizado || evento.TvPublicaRevocada)
            {
                return null;
            }

            return CodigoPublicoEvento.EsValido(evento.CodigoPublico)
                ? evento.CodigoPublico
                : null;
        }

        public static EventoPortadaPublicaDto ConvertirEvento(
            EventoGallera evento,
            string? nombreColiseo,
            string? ciudad,
            int totalGalpones,
            int totalPeleas,
            int peleasFinalizadas,
            bool incluirCodigoTv = true)
        {
            var ubicacionSaneada = MapeadorTvPublica.SanearTexto(evento.Ubicacion, 140);
            var ciudadSaneada = MapeadorTvPublica.SanearTexto(ciudad, 60);
            var coliseoSaneado = MapeadorTvPublica.SanearTexto(nombreColiseo, 120);

            return new EventoPortadaPublicaDto
            {
                Nombre = MapeadorTvPublica.SanearTexto(evento.Nombre, 140),
                NombreColiseo = string.IsNullOrWhiteSpace(coliseoSaneado) ? "Coliseo Oficial" : coliseoSaneado,
                Ciudad = string.IsNullOrWhiteSpace(ciudadSaneada) ? "Lima" : ciudadSaneada,
                Ubicacion = string.IsNullOrWhiteSpace(ubicacionSaneada) ? null : ubicacionSaneada,
                Fecha = evento.Fecha,
                Estado = evento.Estado,
                TotalGalpones = Math.Max(0, totalGalpones),
                TotalPeleas = Math.Max(0, totalPeleas),
                PeleasFinalizadas = Math.Max(0, peleasFinalizadas),
                CodigoPublicoTv = incluirCodigoTv ? ResolverCodigoPublicoVisible(evento) : null
            };
        }

        public static PeleaPortadaPublicaDto ConvertirPeleaDestacada(
            int numeroPelea,
            EstadoPelea estado,
            string? galponRojo,
            string? galponAzul,
            string? anilloRojo,
            string? anilloAzul,
            string? codigoPublicoTv)
        {
            var rojo = MapeadorTvPublica.SanearTexto(galponRojo, 100);
            var azul = MapeadorTvPublica.SanearTexto(galponAzul, 100);

            return new PeleaPortadaPublicaDto
            {
                NumeroPelea = Math.Max(1, numeroPelea),
                Estado = estado,
                GalponRojo = string.IsNullOrWhiteSpace(rojo) ? "Esquina Roja" : rojo,
                GalponAzul = string.IsNullOrWhiteSpace(azul) ? "Esquina Azul" : azul,
                AnilloRojo = MapeadorTvPublica.SanearTexto(anilloRojo, 40),
                AnilloAzul = MapeadorTvPublica.SanearTexto(anilloAzul, 40),
                CodigoPublicoTv = CodigoPublicoEvento.EsValido(codigoPublicoTv) ? codigoPublicoTv : null
            };
        }
    }
}
