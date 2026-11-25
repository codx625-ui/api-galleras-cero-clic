using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    /// <summary>
    /// Contrato común para aislar cada entidad operativa dentro de su empresa o coliseo.
    /// </summary>
    public interface IEntidadPorEmpresa
    {
        int EmpresaId { get; set; }
    }

    /// <summary>
    /// Representa una empresa o coliseo registrado de forma independiente en la plataforma.
    /// </summary>
    public class EmpresaColiseo
    {
        public int Id { get; set; }

        [Required]
        [StringLength(24)]
        public string CodigoAcceso { get; set; } = string.Empty;

        [Required]
        [StringLength(150)]
        public string NombreComercial { get; set; } = string.Empty;

        [StringLength(180)]
        public string? RazonSocial { get; set; }

        [StringLength(11)]
        public string? Ruc { get; set; }

        [Required]
        [StringLength(80)]
        public string Ciudad { get; set; } = "Lima";

        [StringLength(200)]
        public string? Direccion { get; set; }

        [StringLength(20)]
        public string? Telefono { get; set; }

        [StringLength(150)]
        public string? CorreoContacto { get; set; }

        public bool Activa { get; set; } = true;

        [StringLength(400)]
        public string? PuestosCongeladosJson { get; set; }

        public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

        [JsonIgnore]
        public ICollection<UsuarioSistema> Usuarios { get; set; } = new List<UsuarioSistema>();

        [JsonIgnore]
        public ICollection<DuenioEmpresa> Duenios { get; set; } = new List<DuenioEmpresa>();

        [JsonIgnore]
        public ICollection<PersonalEvento> PersonalEventos { get; set; } = new List<PersonalEvento>();

        [JsonIgnore]
        public ICollection<EventoGallera> Eventos { get; set; } = new List<EventoGallera>();
    }
}
