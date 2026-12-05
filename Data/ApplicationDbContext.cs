using Microsoft.EntityFrameworkCore;
using SilogisApi.Models;
using SilogisApi.Services;

namespace SilogisApi.Data
{
    public class ApplicationDbContext : DbContext
    {
        private readonly IContextoEmpresaActual? _contextoEmpresa;

        public int? EmpresaActualId => _contextoEmpresa?.EmpresaId;

        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options,
            IContextoEmpresaActual? contextoEmpresa = null
        ) : base(options)
        {
            _contextoEmpresa = contextoEmpresa;
        }

        // Entidad raíz multiempresa (cada coliseo registrado)
        public DbSet<EmpresaColiseo> EmpresasColiseo { get; set; }

        // Modelos oficiales del sistema de coliseo gallero (Etapas 1, 2 y 3)
        public DbSet<EventoGallera> EventosGallera { get; set; }
        public DbSet<Galpon> Galpones { get; set; }
        public DbSet<GalloCombate> GallosCombate { get; set; }
        public DbSet<PeleaCombate> PeleasCombate { get; set; }
        public DbSet<DictamenPelea> DictamenesPelea { get; set; }

        // Módulos RBAC y Control de Entrada (Fase 1 y 2)
        public DbSet<UsuarioSistema> UsuariosSistema { get; set; }
        public DbSet<DuenioEmpresa> DueniosEmpresa { get; set; }
        public DbSet<PersonalEvento> PersonalEvento { get; set; }
        public DbSet<VentaTaquilla> VentasTaquilla { get; set; }
        public DbSet<PagoInscripcion> PagosInscripcion { get; set; }
        public DbSet<AperturaCajaTesoreria> AperturasCajaTesoreria { get; set; }
        public DbSet<MovimientoTesoreria> MovimientosTesoreria { get; set; }
        public DbSet<CorteCajaTesoreria> CortesCajaTesoreria { get; set; }
        public DbSet<BitacoraTesoreria> BitacoraTesoreria { get; set; }
        public DbSet<RegistroAuditoria> RegistrosAuditoria { get; set; }

        // Módulo de Apuestas (Intermediación y Emparejamiento P2P)
        public DbSet<VentanaApuestasPelea> VentanasApuestasPelea { get; set; }
        public DbSet<ReingresoGallo> ReingresosGallo { get; set; }
        public DbSet<PactoApuesta> PactosApuesta { get; set; }
        public DbSet<AporteApuesta> AportesApuestas { get; set; }
        public DbSet<EmparejamientoApuesta> EmparejamientosApuestas { get; set; }

        // Módulo de Invitaciones por Correo (activación segura de cuentas de trabajadores)
        public DbSet<InvitacionPersonal> InvitacionesPersonal { get; set; }

        // Módulo de Administración de Nivel Plataforma (sin vínculo con empresas)
        public DbSet<PropietarioPlataforma> PropietariosPlataforma { get; set; }
        public DbSet<BitacoraPlataforma> BitacoraPlataforma { get; set; }
        public DbSet<ConfiguracionPlataforma> ConfiguracionesPlataforma { get; set; }

        // Módulo de Acceso Rápido por Dispositivo (sesión rápida sin contraseñas en cliente)
        public DbSet<AccesoRapidoDispositivo> AccesosRapidosDispositivo { get; set; }

        // Módulo de Blanqueo y Retención de Datos (Actas de depuración)
        public DbSet<ActaDepuracionDatos> ActasDepuracionDatos { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Configuracion de EmpresaColiseo
            modelBuilder.Entity<EmpresaColiseo>()
                .HasIndex(e => e.CodigoAcceso)
                .IsUnique();

            // Configuracion de UsuarioSistema
            modelBuilder.Entity<UsuarioSistema>()
                .HasIndex(u => new { u.EmpresaId, u.NombreUsuario })
                .IsUnique();

            modelBuilder.Entity<UsuarioSistema>()
                .HasIndex(u => new { u.EmpresaId, u.Activo });

            modelBuilder.Entity<UsuarioSistema>()
                .HasIndex(u => u.ClerkUsuarioId)
                .IsUnique()
                .HasFilter("\"ClerkUsuarioId\" IS NOT NULL");

            modelBuilder.Entity<UsuarioSistema>()
                .HasIndex(u => u.CorreoElectronico);

            modelBuilder.Entity<UsuarioSistema>()
                .HasOne(u => u.Empresa)
                .WithMany(e => e.Usuarios)
                .HasForeignKey(u => u.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            // Configuracion de DuenioEmpresa (tabla dedicada de duenos por empresa)
            modelBuilder.Entity<DuenioEmpresa>()
                .HasIndex(d => d.EmpresaId);

            modelBuilder.Entity<DuenioEmpresa>()
                .HasIndex(d => d.UsuarioSistemaId)
                .IsUnique();

            modelBuilder.Entity<DuenioEmpresa>()
                .HasIndex(d => d.ClerkUsuarioId)
                .IsUnique()
                .HasFilter("\"ClerkUsuarioId\" IS NOT NULL");

            modelBuilder.Entity<DuenioEmpresa>()
                .HasIndex(d => d.CorreoElectronico);

            modelBuilder.Entity<DuenioEmpresa>()
                .HasOne(d => d.Empresa)
                .WithMany(e => e.Duenios)
                .HasForeignKey(d => d.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<DuenioEmpresa>()
                .HasOne(d => d.UsuarioSistema)
                .WithMany()
                .HasForeignKey(d => d.UsuarioSistemaId)
                .OnDelete(DeleteBehavior.Cascade);

            // Configuracion de PersonalEvento (personal invitado por Clerk/correo o inscrito manualmente por empresa y evento)
            modelBuilder.Entity<PersonalEvento>()
                .HasIndex(p => new { p.EmpresaId, p.EventoId });

            modelBuilder.Entity<PersonalEvento>()
                .HasIndex(p => new { p.EmpresaId, p.Activo });

            modelBuilder.Entity<PersonalEvento>()
                .HasIndex(p => p.UsuarioSistemaId)
                .IsUnique();

            modelBuilder.Entity<PersonalEvento>()
                .HasIndex(p => p.ClerkUsuarioId)
                .IsUnique()
                .HasFilter("\"ClerkUsuarioId\" IS NOT NULL");

            modelBuilder.Entity<PersonalEvento>()
                .HasIndex(p => p.InvitacionPersonalId);

            modelBuilder.Entity<PersonalEvento>()
                .HasOne(p => p.Empresa)
                .WithMany(e => e.PersonalEventos)
                .HasForeignKey(p => p.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PersonalEvento>()
                .HasOne(p => p.Evento)
                .WithMany()
                .HasForeignKey(p => p.EventoId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<PersonalEvento>()
                .HasOne(p => p.UsuarioSistema)
                .WithMany()
                .HasForeignKey(p => p.UsuarioSistemaId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PersonalEvento>()
                .HasOne(p => p.InvitacionPersonal)
                .WithMany()
                .HasForeignKey(p => p.InvitacionPersonalId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<PersonalEvento>()
                .HasOne(p => p.RegistradoPorUsuario)
                .WithMany()
                .HasForeignKey(p => p.RegistradoPorUsuarioId)
                .OnDelete(DeleteBehavior.SetNull);

            // Configuracion de VentaTaquilla
            modelBuilder.Entity<VentaTaquilla>()
                .Property(v => v.PrecioUnitarioSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<VentaTaquilla>()
                .Property(v => v.PrecioUnitarioNinoSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<VentaTaquilla>()
                .Property(v => v.TotalSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<VentaTaquilla>()
                .HasOne(v => v.Empresa)
                .WithMany()
                .HasForeignKey(v => v.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<VentaTaquilla>()
                .HasOne(v => v.Evento)
                .WithMany()
                .HasForeignKey(v => v.EventoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<VentaTaquilla>()
                .HasOne(v => v.UsuarioTaquillero)
                .WithMany()
                .HasForeignKey(v => v.UsuarioTaquilleroId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<VentaTaquilla>()
                .HasIndex(v => v.UsuarioTaquilleroId)
                .HasFilter("\"UsuarioTaquilleroId\" IS NOT NULL");

            modelBuilder.Entity<VentaTaquilla>()
                .HasIndex(v => new { v.EventoId, v.ClaveIdempotencia })
                .IsUnique()
                .HasFilter("\"ClaveIdempotencia\" IS NOT NULL");

            modelBuilder.Entity<VentaTaquilla>()
                .HasIndex(v => new { v.EventoId, v.FechaVenta });

            // Configuracion de PagoInscripcion
            modelBuilder.Entity<PagoInscripcion>()
                .Property(p => p.TarifaUnitariaSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<PagoInscripcion>()
                .Property(p => p.TotalSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<PagoInscripcion>()
                .HasOne(p => p.Empresa)
                .WithMany()
                .HasForeignKey(p => p.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PagoInscripcion>()
                .HasOne(p => p.Evento)
                .WithMany()
                .HasForeignKey(p => p.EventoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PagoInscripcion>()
                .HasOne(p => p.Galpon)
                .WithMany()
                .HasForeignKey(p => p.GalponId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PagoInscripcion>()
                .HasOne(p => p.UsuarioCobrador)
                .WithMany()
                .HasForeignKey(p => p.UsuarioCobradorId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<PagoInscripcion>()
                .HasIndex(p => new { p.EmpresaId, p.EventoId });

            modelBuilder.Entity<PagoInscripcion>()
                .HasIndex(p => new { p.EventoId, p.GalponId });

            modelBuilder.Entity<PagoInscripcion>()
                .HasIndex(p => new { p.EventoId, p.FechaPago });

            modelBuilder.Entity<PagoInscripcion>()
                .HasIndex(p => new { p.EventoId, p.ClaveIdempotencia })
                .IsUnique()
                .HasFilter("\"ClaveIdempotencia\" IS NOT NULL");

            modelBuilder.Entity<AperturaCajaTesoreria>()
                .Property(a => a.FondoInicialEfectivoSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<AperturaCajaTesoreria>()
                .HasIndex(a => new { a.EventoId, a.FechaApertura });

            modelBuilder.Entity<AperturaCajaTesoreria>()
                .HasIndex(a => new { a.EventoId, a.ClaveIdempotencia })
                .IsUnique()
                .HasFilter("\"ClaveIdempotencia\" IS NOT NULL");

            modelBuilder.Entity<AperturaCajaTesoreria>()
                .HasOne(a => a.Empresa)
                .WithMany()
                .HasForeignKey(a => a.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AperturaCajaTesoreria>()
                .HasOne(a => a.Evento)
                .WithMany()
                .HasForeignKey(a => a.EventoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AperturaCajaTesoreria>()
                .HasOne(a => a.UsuarioResponsable)
                .WithMany()
                .HasForeignKey(a => a.UsuarioResponsableId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<MovimientoTesoreria>()
                .Property(m => m.MontoSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<MovimientoTesoreria>()
                .HasIndex(m => new { m.EventoId, m.FechaRegistro });

            modelBuilder.Entity<MovimientoTesoreria>()
                .HasIndex(m => new { m.EventoId, m.Naturaleza });

            modelBuilder.Entity<MovimientoTesoreria>()
                .HasIndex(m => new { m.EventoId, m.ClaveIdempotencia })
                .IsUnique()
                .HasFilter("\"ClaveIdempotencia\" IS NOT NULL");

            modelBuilder.Entity<MovimientoTesoreria>()
                .HasIndex(m => m.MovimientoOrigenId)
                .IsUnique()
                .HasFilter("\"MovimientoOrigenId\" IS NOT NULL AND \"Naturaleza\" IN (2, 3)");

            modelBuilder.Entity<MovimientoTesoreria>()
                .HasOne(m => m.Empresa)
                .WithMany()
                .HasForeignKey(m => m.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<MovimientoTesoreria>()
                .HasOne(m => m.Evento)
                .WithMany()
                .HasForeignKey(m => m.EventoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<MovimientoTesoreria>()
                .HasOne(m => m.MovimientoOrigen)
                .WithMany()
                .HasForeignKey(m => m.MovimientoOrigenId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<MovimientoTesoreria>()
                .HasOne(m => m.AperturaCaja)
                .WithMany()
                .HasForeignKey(m => m.AperturaCajaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<MovimientoTesoreria>()
                .HasOne(m => m.Pelea)
                .WithMany()
                .HasForeignKey(m => m.PeleaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<MovimientoTesoreria>()
                .HasOne(m => m.UsuarioResponsable)
                .WithMany()
                .HasForeignKey(m => m.UsuarioResponsableId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<MovimientoTesoreria>()
                .HasIndex(m => new { m.EventoId, m.PeleaId })
                .HasFilter("\"PeleaId\" IS NOT NULL");

            modelBuilder.Entity<CorteCajaTesoreria>()
                .Property(c => c.SaldoInicialSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<CorteCajaTesoreria>()
                .Property(c => c.IngresosEfectivoPeriodoSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<CorteCajaTesoreria>()
                .Property(c => c.EgresosEfectivoPeriodoSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<CorteCajaTesoreria>()
                .Property(c => c.SaldoSistemaSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<CorteCajaTesoreria>()
                .Property(c => c.EfectivoContadoSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<CorteCajaTesoreria>()
                .Property(c => c.DiferenciaSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<CorteCajaTesoreria>()
                .Property(c => c.TotalDigitalPeriodoSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<CorteCajaTesoreria>()
                .HasIndex(c => new { c.EventoId, c.FechaCorte });

            modelBuilder.Entity<CorteCajaTesoreria>()
                .HasIndex(c => new { c.EventoId, c.ClaveIdempotencia })
                .IsUnique()
                .HasFilter("\"ClaveIdempotencia\" IS NOT NULL");

            modelBuilder.Entity<CorteCajaTesoreria>()
                .HasOne(c => c.Empresa)
                .WithMany()
                .HasForeignKey(c => c.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<CorteCajaTesoreria>()
                .HasOne(c => c.AperturaCaja)
                .WithMany()
                .HasForeignKey(c => c.AperturaCajaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<CorteCajaTesoreria>()
                .HasOne(c => c.CorteOrigen)
                .WithMany()
                .HasForeignKey(c => c.CorteOrigenId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<CorteCajaTesoreria>()
                .HasOne(c => c.UsuarioResponsable)
                .WithMany()
                .HasForeignKey(c => c.UsuarioResponsableId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<BitacoraTesoreria>()
                .Property(b => b.MontoSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<BitacoraTesoreria>()
                .HasIndex(b => new { b.EmpresaId, b.EventoId, b.FechaRegistro });

            modelBuilder.Entity<BitacoraTesoreria>()
                .HasIndex(b => new { b.EventoId, b.TipoAccion, b.FechaRegistro });

            modelBuilder.Entity<BitacoraTesoreria>()
                .HasOne(b => b.Empresa)
                .WithMany()
                .HasForeignKey(b => b.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<BitacoraTesoreria>()
                .HasOne(b => b.Evento)
                .WithMany()
                .HasForeignKey(b => b.EventoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<BitacoraTesoreria>()
                .HasOne(b => b.AperturaCaja)
                .WithMany()
                .HasForeignKey(b => b.AperturaCajaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<BitacoraTesoreria>()
                .HasOne(b => b.UsuarioResponsable)
                .WithMany()
                .HasForeignKey(b => b.UsuarioResponsableId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<RegistroAuditoria>()
                .Property(registro => registro.MontoRegistradoSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<RegistroAuditoria>()
                .HasIndex(registro => new { registro.EventoId, registro.FechaRegistro });

            modelBuilder.Entity<RegistroAuditoria>()
                .HasIndex(registro => new { registro.EventoId, registro.Rol, registro.FechaRegistro });

            modelBuilder.Entity<RegistroAuditoria>()
                .HasIndex(registro => registro.UsuarioSistemaId);

            modelBuilder.Entity<RegistroAuditoria>()
                .HasOne(registro => registro.Empresa)
                .WithMany()
                .HasForeignKey(registro => registro.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<RegistroAuditoria>()
                .HasOne(registro => registro.UsuarioSistema)
                .WithMany()
                .HasForeignKey(registro => registro.UsuarioSistemaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<RegistroAuditoria>()
                .HasOne(registro => registro.Evento)
                .WithMany()
                .HasForeignKey(registro => registro.EventoId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<CorteCajaTesoreria>()
                .HasOne(c => c.Evento)
                .WithMany()
                .HasForeignKey(c => c.EventoId)
                .OnDelete(DeleteBehavior.Restrict);

            // Configuracion de EventoGallera
            modelBuilder.Entity<EventoGallera>()
                .HasOne(e => e.Empresa)
                .WithMany(emp => emp.Eventos)
                .HasForeignKey(e => e.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<EventoGallera>()
                .HasIndex(e => new { e.EmpresaId, e.NumeroEvento })
                .IsUnique();

            // El código público identifica la pantalla TV y su QR: único a nivel global (todas las empresas).
            modelBuilder.Entity<EventoGallera>()
                .HasIndex(e => e.CodigoPublico)
                .IsUnique();

            modelBuilder.Entity<EventoGallera>()
                .HasIndex(e => new { e.EmpresaId, e.Fecha });

            modelBuilder.Entity<EventoGallera>()
                .Property(e => e.ToleranciaPesoGramos)
                .HasPrecision(8, 2);

            modelBuilder.Entity<EventoGallera>()
                .Property(e => e.TarifaInscripcionSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<EventoGallera>()
                .Property(e => e.PrecioEntradaTaquillaSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<EventoGallera>()
                .Property(e => e.PrecioEntradaNinoSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<EventoGallera>()
                .Property(e => e.PrecioEntradaEstandarSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<EventoGallera>()
                .Property(e => e.PrecioEntradaBalconSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<EventoGallera>()
                .Property(e => e.PorcentajeComisionApuesta)
                .HasPrecision(5, 2);

            modelBuilder.Entity<EventoGallera>()
                .Property(e => e.PorcentajeComisionEmpate)
                .HasPrecision(5, 2);

            modelBuilder.Entity<EventoGallera>()
                .Property(e => e.PorcentajePozoPremios)
                .HasPrecision(5, 2);

            // Configuracion de Galpon
            modelBuilder.Entity<Galpon>()
                .HasOne(t => t.Empresa)
                .WithMany()
                .HasForeignKey(t => t.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Galpon>()
                .HasOne(t => t.Evento)
                .WithMany(e => e.Galpones)
                .HasForeignKey(t => t.EventoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Galpon>()
                .HasIndex(t => new { t.EventoId, t.NombreGalpon });

            // Configuracion de GalloCombate
            modelBuilder.Entity<GalloCombate>()
                .Property(g => g.PesoGramos)
                .HasPrecision(8, 2);

            modelBuilder.Entity<GalloCombate>()
                .HasOne(g => g.Empresa)
                .WithMany()
                .HasForeignKey(g => g.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<GalloCombate>()
                .HasOne(g => g.Evento)
                .WithMany(e => e.Gallos)
                .HasForeignKey(g => g.EventoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<GalloCombate>()
                .HasOne(g => g.Galpon)
                .WithMany(t => t.Gallos)
                .HasForeignKey(g => g.GalponId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<GalloCombate>()
                .HasIndex(g => new { g.EventoId, g.GalponId });

            modelBuilder.Entity<GalloCombate>()
                .HasIndex(g => new { g.EventoId, g.EstadoSanitario });

            // Configuracion de PeleaCombate
            modelBuilder.Entity<PeleaCombate>()
                .Property(p => p.DiferenciaPesoGramos)
                .HasPrecision(8, 2);

            modelBuilder.Entity<PeleaCombate>()
                .Property(p => p.MontoApuestaPactadaSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<PeleaCombate>()
                .Property(p => p.VersionRegistro)
                .IsConcurrencyToken();

            modelBuilder.Entity<PeleaCombate>()
                .HasIndex(p => new { p.EventoId, p.Estado, p.TipoPelea, p.NumeroPelea });

            modelBuilder.Entity<PeleaCombate>()
                .HasIndex(p => new { p.EventoId, p.NumeroPelea })
                .IsUnique();

            modelBuilder.Entity<PeleaCombate>()
                .HasOne(p => p.Empresa)
                .WithMany()
                .HasForeignKey(p => p.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PeleaCombate>()
                .HasOne(p => p.Evento)
                .WithMany(e => e.Peleas)
                .HasForeignKey(p => p.EventoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PeleaCombate>()
                .HasOne(p => p.GalloRojo)
                .WithMany()
                .HasForeignKey(p => p.GalloRojoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PeleaCombate>()
                .HasOne(p => p.GalloAzul)
                .WithMany()
                .HasForeignKey(p => p.GalloAzulId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PeleaCombate>()
                .HasOne(p => p.GalloGanador)
                .WithMany()
                .HasForeignKey(p => p.GalloGanadorId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<PeleaCombate>()
                .HasOne(p => p.GalponGanadora)
                .WithMany()
                .HasForeignKey(p => p.GalponGanadoraId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<DictamenPelea>()
                .HasIndex(d => new { d.PeleaId, d.FechaRegistro });

            modelBuilder.Entity<DictamenPelea>()
                .HasIndex(d => new { d.PeleaId, d.JuezUsuarioId })
                .IsUnique();

            modelBuilder.Entity<DictamenPelea>()
                .HasOne(d => d.Empresa)
                .WithMany()
                .HasForeignKey(d => d.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<DictamenPelea>()
                .HasOne(d => d.Pelea)
                .WithMany()
                .HasForeignKey(d => d.PeleaId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<DictamenPelea>()
                .HasOne(d => d.JuezUsuario)
                .WithMany()
                .HasForeignKey(d => d.JuezUsuarioId)
                .OnDelete(DeleteBehavior.Restrict);

            // Configuracion de PactoApuesta
            modelBuilder.Entity<PactoApuesta>()
                .Property(p => p.MontoTotalRojoSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<PactoApuesta>()
                .Property(p => p.MontoTotalAzulSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<PactoApuesta>()
                .HasIndex(p => new { p.EventoId, p.PeleaId });

            modelBuilder.Entity<PactoApuesta>()
                .HasIndex(p => new { p.EventoId, p.ClaveIdempotencia })
                .IsUnique()
                .HasFilter("\"ClaveIdempotencia\" IS NOT NULL");

            modelBuilder.Entity<PactoApuesta>()
                .HasIndex(p => p.VentanaApuestasId)
                .HasFilter("\"VentanaApuestasId\" IS NOT NULL");

            modelBuilder.Entity<PactoApuesta>()
                .HasOne(p => p.Empresa)
                .WithMany()
                .HasForeignKey(p => p.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PactoApuesta>()
                .HasOne(p => p.Evento)
                .WithMany()
                .HasForeignKey(p => p.EventoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PactoApuesta>()
                .HasOne(p => p.Pelea)
                .WithMany()
                .HasForeignKey(p => p.PeleaId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PactoApuesta>()
                .HasOne(p => p.VentanaApuestas)
                .WithMany()
                .HasForeignKey(p => p.VentanaApuestasId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<PactoApuesta>()
                .HasOne(p => p.GalponRoja)
                .WithMany()
                .HasForeignKey(p => p.GalponRojaId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<PactoApuesta>()
                .HasOne(p => p.GalponAzul)
                .WithMany()
                .HasForeignKey(p => p.GalponAzulId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<PactoApuesta>()
                .HasOne(p => p.GalloRojo)
                .WithMany()
                .HasForeignKey(p => p.GalloRojoId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<PactoApuesta>()
                .HasOne(p => p.GalloAzul)
                .WithMany()
                .HasForeignKey(p => p.GalloAzulId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<PactoApuesta>()
                .HasOne(p => p.UsuarioOperador)
                .WithMany()
                .HasForeignKey(p => p.UsuarioOperadorId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<PactoApuesta>()
                .HasOne(p => p.UsuarioAnulacionNav)
                .WithMany()
                .HasForeignKey(p => p.UsuarioAnulacionId)
                .OnDelete(DeleteBehavior.SetNull);

            // Configuracion de VentanaApuestasPelea
            modelBuilder.Entity<VentanaApuestasPelea>()
                .HasOne(v => v.Empresa)
                .WithMany()
                .HasForeignKey(v => v.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<VentanaApuestasPelea>()
                .HasOne(v => v.Evento)
                .WithMany()
                .HasForeignKey(v => v.EventoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<VentanaApuestasPelea>()
                .HasOne(v => v.Pelea)
                .WithMany()
                .HasForeignKey(v => v.PeleaId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<VentanaApuestasPelea>()
                .HasOne(v => v.UsuarioApertura)
                .WithMany()
                .HasForeignKey(v => v.UsuarioAperturaId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<VentanaApuestasPelea>()
                .HasOne(v => v.UsuarioCierre)
                .WithMany()
                .HasForeignKey(v => v.UsuarioCierreId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<VentanaApuestasPelea>()
                .HasIndex(v => new { v.EventoId, v.PeleaId, v.FechaInicioUtc });

            modelBuilder.Entity<VentanaApuestasPelea>()
                .HasIndex(v => v.EventoId)
                .IsUnique()
                .HasFilter("\"Estado\" IN (1, 5)");

            // Configuracion de ReingresoGallo
            modelBuilder.Entity<ReingresoGallo>()
                .Property(r => r.PesoVerificadoGramos)
                .HasPrecision(8, 2);

            modelBuilder.Entity<ReingresoGallo>()
                .HasOne(r => r.Empresa)
                .WithMany()
                .HasForeignKey(r => r.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ReingresoGallo>()
                .HasOne(r => r.Evento)
                .WithMany()
                .HasForeignKey(r => r.EventoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ReingresoGallo>()
                .HasOne(r => r.Gallo)
                .WithMany()
                .HasForeignKey(r => r.GalloId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ReingresoGallo>()
                .HasOne(r => r.Galpon)
                .WithMany()
                .HasForeignKey(r => r.GalponId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ReingresoGallo>()
                .HasOne(r => r.UsuarioAutorizador)
                .WithMany()
                .HasForeignKey(r => r.UsuarioAutorizadorId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<ReingresoGallo>()
                .HasIndex(r => new { r.GalloId, r.NumeroParticipacionAutorizada })
                .IsUnique();

            // Configuracion de AporteApuesta
            modelBuilder.Entity<AporteApuesta>()
                .Property(a => a.MontoAportadoSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<AporteApuesta>()
                .Property(a => a.MontoEmparejadoSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<AporteApuesta>()
                .Property(a => a.MontoReembolsadoSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<AporteApuesta>()
                .Property(a => a.MontoReembolsoAnticipadoEntregadoSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<AporteApuesta>()
                .Property(a => a.MontoPremioPagadoSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<AporteApuesta>()
                .Property(a => a.MontoComisionCobradaSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<AporteApuesta>()
                .HasIndex(a => new { a.EventoId, a.PeleaId, a.FechaRegistro });

            modelBuilder.Entity<AporteApuesta>()
                .HasIndex(a => new { a.EventoId, a.ClaveIdempotencia })
                .IsUnique()
                .HasFilter("\"ClaveIdempotencia\" IS NOT NULL");

            modelBuilder.Entity<AporteApuesta>()
                .HasIndex(a => new { a.EventoId, a.DocumentoIdentidad })
                .HasFilter("\"DocumentoIdentidad\" IS NOT NULL");

            modelBuilder.Entity<AporteApuesta>()
                .HasIndex(a => new { a.EventoId, a.NombreApostador });

            modelBuilder.Entity<AporteApuesta>()
                .HasOne(a => a.Empresa)
                .WithMany()
                .HasForeignKey(a => a.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AporteApuesta>()
                .HasOne(a => a.Evento)
                .WithMany()
                .HasForeignKey(a => a.EventoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<AporteApuesta>()
                .HasOne(a => a.Pelea)
                .WithMany()
                .HasForeignKey(a => a.PeleaId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<AporteApuesta>()
                .HasOne(a => a.VentanaApuestas)
                .WithMany()
                .HasForeignKey(a => a.VentanaApuestasId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AporteApuesta>()
                .HasIndex(a => a.VentanaApuestasId)
                .HasFilter("\"VentanaApuestasId\" IS NOT NULL");

            modelBuilder.Entity<AporteApuesta>()
                .HasOne(a => a.PactoApuesta)
                .WithMany()
                .HasForeignKey(a => a.PactoApuestaId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AporteApuesta>()
                .HasIndex(a => a.PactoApuestaId)
                .HasFilter("\"PactoApuestaId\" IS NOT NULL");

            modelBuilder.Entity<AporteApuesta>()
                .HasOne(a => a.Galpon)
                .WithMany()
                .HasForeignKey(a => a.GalponId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AporteApuesta>()
                .HasOne(a => a.VentaTaquilla)
                .WithMany()
                .HasForeignKey(a => a.VentaTaquillaId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AporteApuesta>()
                .HasOne(a => a.UsuarioOperador)
                .WithMany()
                .HasForeignKey(a => a.UsuarioOperadorId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AporteApuesta>()
                .HasOne(a => a.UsuarioEntregaNav)
                .WithMany()
                .HasForeignKey(a => a.UsuarioEntregaId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<AporteApuesta>()
                .HasOne(a => a.UsuarioReembolsoAnticipadoNav)
                .WithMany()
                .HasForeignKey(a => a.UsuarioReembolsoAnticipadoId)
                .OnDelete(DeleteBehavior.SetNull);

            // Configuracion de EmparejamientoApuesta
            modelBuilder.Entity<EmparejamientoApuesta>()
                .Property(e => e.MontoEmparejadoSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<EmparejamientoApuesta>()
                .Property(e => e.MontoRojoSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<EmparejamientoApuesta>()
                .Property(e => e.MontoAzulSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<EmparejamientoApuesta>()
                .Property(e => e.MontoComisionSoles)
                .HasPrecision(12, 2);

            modelBuilder.Entity<EmparejamientoApuesta>()
                .HasIndex(e => new { e.EventoId, e.PeleaId });

            modelBuilder.Entity<EmparejamientoApuesta>()
                .HasIndex(e => e.PactoApuestaId)
                .HasFilter("\"PactoApuestaId\" IS NOT NULL");

            modelBuilder.Entity<EmparejamientoApuesta>()
                .HasOne(e => e.Empresa)
                .WithMany()
                .HasForeignKey(e => e.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<EmparejamientoApuesta>()
                .HasOne(e => e.PactoApuesta)
                .WithMany()
                .HasForeignKey(e => e.PactoApuestaId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<EmparejamientoApuesta>()
                .HasOne(e => e.AporteRojo)
                .WithMany()
                .HasForeignKey(e => e.AporteRojoId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<EmparejamientoApuesta>()
                .HasOne(e => e.AporteAzul)
                .WithMany()
                .HasForeignKey(e => e.AporteAzulId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<EmparejamientoApuesta>()
                .HasOne(e => e.Evento)
                .WithMany()
                .HasForeignKey(e => e.EventoId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<EmparejamientoApuesta>()
                .HasOne(e => e.Pelea)
                .WithMany()
                .HasForeignKey(e => e.PeleaId)
                .OnDelete(DeleteBehavior.Cascade);

            // Indices por empresa en entidades operativas
            modelBuilder.Entity<Galpon>().HasIndex(t => new { t.EmpresaId, t.EventoId });
            modelBuilder.Entity<GalloCombate>().HasIndex(g => new { g.EmpresaId, g.EventoId });
            modelBuilder.Entity<PeleaCombate>().HasIndex(p => new { p.EmpresaId, p.EventoId });
            modelBuilder.Entity<DictamenPelea>().HasIndex(d => new { d.EmpresaId, d.PeleaId });
            modelBuilder.Entity<VentaTaquilla>().HasIndex(v => new { v.EmpresaId, v.EventoId });
            modelBuilder.Entity<AperturaCajaTesoreria>().HasIndex(a => new { a.EmpresaId, a.EventoId });
            modelBuilder.Entity<MovimientoTesoreria>().HasIndex(m => new { m.EmpresaId, m.EventoId });
            modelBuilder.Entity<CorteCajaTesoreria>().HasIndex(c => new { c.EmpresaId, c.EventoId });
            modelBuilder.Entity<PactoApuesta>().HasIndex(p => new { p.EmpresaId, p.EventoId });
            modelBuilder.Entity<VentanaApuestasPelea>().HasIndex(v => new { v.EmpresaId, v.EventoId });
            modelBuilder.Entity<ReingresoGallo>().HasIndex(r => new { r.EmpresaId, r.EventoId });
            modelBuilder.Entity<AporteApuesta>().HasIndex(a => new { a.EmpresaId, a.EventoId });
            modelBuilder.Entity<EmparejamientoApuesta>().HasIndex(e => new { e.EmpresaId, e.EventoId });
            modelBuilder.Entity<RegistroAuditoria>().HasIndex(r => new { r.EmpresaId, r.FechaRegistro });

            // Filtros globales de aislamiento multiempresa por petición
            modelBuilder.Entity<UsuarioSistema>().HasQueryFilter(u => EmpresaActualId == null || u.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<DuenioEmpresa>().HasQueryFilter(d => EmpresaActualId == null || d.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<PersonalEvento>().HasQueryFilter(p => EmpresaActualId == null || p.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<EventoGallera>().HasQueryFilter(e => EmpresaActualId == null || e.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<RegistroAuditoria>().HasQueryFilter(r => EmpresaActualId == null || r.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<Galpon>().HasQueryFilter(t => EmpresaActualId == null || t.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<GalloCombate>().HasQueryFilter(g => EmpresaActualId == null || g.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<PeleaCombate>().HasQueryFilter(p => EmpresaActualId == null || p.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<DictamenPelea>().HasQueryFilter(d => EmpresaActualId == null || d.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<VentaTaquilla>().HasQueryFilter(v => EmpresaActualId == null || v.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<PagoInscripcion>().HasQueryFilter(p => EmpresaActualId == null || p.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<AperturaCajaTesoreria>().HasQueryFilter(a => EmpresaActualId == null || a.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<MovimientoTesoreria>().HasQueryFilter(m => EmpresaActualId == null || m.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<CorteCajaTesoreria>().HasQueryFilter(c => EmpresaActualId == null || c.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<BitacoraTesoreria>().HasQueryFilter(b => EmpresaActualId == null || b.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<PactoApuesta>().HasQueryFilter(p => EmpresaActualId == null || p.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<VentanaApuestasPelea>().HasQueryFilter(v => EmpresaActualId == null || v.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<ReingresoGallo>().HasQueryFilter(r => EmpresaActualId == null || r.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<AporteApuesta>().HasQueryFilter(a => EmpresaActualId == null || a.EmpresaId == EmpresaActualId);
            modelBuilder.Entity<EmparejamientoApuesta>().HasQueryFilter(e => EmpresaActualId == null || e.EmpresaId == EmpresaActualId);

            // Configuracion de InvitacionPersonal
            modelBuilder.Entity<InvitacionPersonal>()
                .HasIndex(i => new { i.EmpresaId, i.UsuarioSistemaId });

            modelBuilder.Entity<InvitacionPersonal>()
                .HasIndex(i => new { i.EmpresaId, i.EventoId });

            modelBuilder.Entity<InvitacionPersonal>()
                .HasIndex(i => new { i.Estado, i.FechaExpiracion });

            modelBuilder.Entity<InvitacionPersonal>()
                .HasIndex(i => i.TokenIndiceSha256)
                .HasFilter("\"TokenIndiceSha256\" IS NOT NULL");

            modelBuilder.Entity<InvitacionPersonal>()
                .HasOne(i => i.UsuarioSistema)
                .WithMany()
                .HasForeignKey(i => i.UsuarioSistemaId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<InvitacionPersonal>()
                .HasOne(i => i.EnviadoPorUsuario)
                .WithMany()
                .HasForeignKey(i => i.EnviadoPorUsuarioId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<InvitacionPersonal>()
                .HasOne(i => i.Empresa)
                .WithMany()
                .HasForeignKey(i => i.EmpresaId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<InvitacionPersonal>()
                .HasOne(i => i.Evento)
                .WithMany()
                .HasForeignKey(i => i.EventoId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<InvitacionPersonal>()
                .HasQueryFilter(i => EmpresaActualId == null || i.EmpresaId == EmpresaActualId);

            // Configuracion de PropietarioPlataforma y BitacoraPlataforma (nivel global, fuera de toda empresa)
            modelBuilder.Entity<PropietarioPlataforma>()
                .HasIndex(p => p.NombreUsuario)
                .IsUnique();

            modelBuilder.Entity<PropietarioPlataforma>()
                .HasIndex(p => p.ClerkUsuarioId)
                .IsUnique()
                .HasFilter("\"ClerkUsuarioId\" IS NOT NULL");

            modelBuilder.Entity<PropietarioPlataforma>()
                .HasIndex(p => p.CorreoElectronico);

            modelBuilder.Entity<BitacoraPlataforma>()
                .HasIndex(b => b.FechaRegistro);

            modelBuilder.Entity<BitacoraPlataforma>()
                .HasIndex(b => b.PropietarioId);

            modelBuilder.Entity<BitacoraPlataforma>()
                .HasIndex(b => new { b.UsuarioAfectadoId, b.FechaRegistro });

            modelBuilder.Entity<BitacoraPlataforma>()
                .HasOne(b => b.Propietario)
                .WithMany()
                .HasForeignKey(b => b.PropietarioId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<BitacoraPlataforma>()
                .HasOne(b => b.UsuarioAfectado)
                .WithMany()
                .HasForeignKey(b => b.UsuarioAfectadoId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<ConfiguracionPlataforma>()
                .HasKey(c => c.Id);
            modelBuilder.Entity<ConfiguracionPlataforma>()
                .Property(c => c.TelefonoWhatsapp)
                .HasMaxLength(25);
            modelBuilder.Entity<ConfiguracionPlataforma>()
                .Property(c => c.CorreoSoporte)
                .HasMaxLength(254);
            modelBuilder.Entity<ConfiguracionPlataforma>()
                .HasOne<PropietarioPlataforma>()
                .WithMany()
                .HasForeignKey(c => c.ActualizadoPorPropietarioId)
                .OnDelete(DeleteBehavior.Restrict);

            // Configuración de ActaDepuracionDatos
            modelBuilder.Entity<ActaDepuracionDatos>()
                .HasIndex(a => a.CodigoActa)
                .IsUnique();

            modelBuilder.Entity<ActaDepuracionDatos>()
                .HasIndex(a => new { a.EmpresaId, a.FechaEjecucionUtc });

            modelBuilder.Entity<ActaDepuracionDatos>()
                .HasIndex(a => new { a.Ambito, a.FechaEjecucionUtc });

            modelBuilder.Entity<ActaDepuracionDatos>()
                .Property(a => a.TotalTaquillaEliminadaSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<ActaDepuracionDatos>()
                .Property(a => a.TotalComisionesEliminadasSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<ActaDepuracionDatos>()
                .Property(a => a.TotalMovimientosNetoSoles)
                .HasPrecision(18, 2);

            modelBuilder.Entity<ActaDepuracionDatos>()
                .HasOne(a => a.Empresa)
                .WithMany()
                .HasForeignKey(a => a.EmpresaId)
                .OnDelete(DeleteBehavior.SetNull);

            // Configuración de AccesoRapidoDispositivo
            modelBuilder.Entity<AccesoRapidoDispositivo>()
                .HasIndex(a => new { a.DispositivoId, a.Revocado });

            modelBuilder.Entity<AccesoRapidoDispositivo>()
                .HasIndex(a => new { a.UsuarioSistemaId, a.Revocado });

            modelBuilder.Entity<AccesoRapidoDispositivo>()
                .HasIndex(a => new { a.PropietarioPlataformaId, a.Revocado });

            modelBuilder.Entity<AccesoRapidoDispositivo>()
                .HasIndex(a => a.TokenAccesoHash)
                .IsUnique();

            modelBuilder.Entity<AccesoRapidoDispositivo>()
                .HasOne(a => a.UsuarioSistema)
                .WithMany()
                .HasForeignKey(a => a.UsuarioSistemaId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<AccesoRapidoDispositivo>()
                .HasOne(a => a.PropietarioPlataforma)
                .WithMany()
                .HasForeignKey(a => a.PropietarioPlataformaId)
                .OnDelete(DeleteBehavior.Cascade);
        }

        public override int SaveChanges()
        {
            AplicarEmpresaActualEnCambios();
            return base.SaveChanges();
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            AplicarEmpresaActualEnCambios();
            return base.SaveChangesAsync(cancellationToken);
        }

        private void AplicarEmpresaActualEnCambios()
        {
            if (!EmpresaActualId.HasValue || EmpresaActualId.Value <= 0)
            {
                return;
            }

            var empresaId = EmpresaActualId.Value;
            foreach (var entrada in ChangeTracker.Entries<IEntidadPorEmpresa>())
            {
                if (entrada.State == EntityState.Added)
                {
                    entrada.Entity.EmpresaId = empresaId;
                }
                else if (entrada.State == EntityState.Modified)
                {
                    entrada.Property(nameof(IEntidadPorEmpresa.EmpresaId)).IsModified = false;
                }
            }
        }
    }
}
