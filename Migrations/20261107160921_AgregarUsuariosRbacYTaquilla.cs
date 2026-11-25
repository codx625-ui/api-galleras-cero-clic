using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace apigallera.Migrations
{
    /// <inheritdoc />
    public partial class AgregarUsuariosRbacYTaquilla : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Emparejamientos");

            migrationBuilder.DropTable(
                name: "Mercancias");

            migrationBuilder.DropTable(
                name: "Animales");

            migrationBuilder.DropTable(
                name: "ConcursosBelleza");

            migrationBuilder.DropTable(
                name: "Galleras");

            migrationBuilder.DropTable(
                name: "Propietarios");

            migrationBuilder.CreateTable(
                name: "EventosGallera",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Nombre = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    Fecha = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    Ubicacion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    PuntosVictoria = table.Column<int>(type: "INTEGER", nullable: false),
                    PuntosEmpate = table.Column<int>(type: "INTEGER", nullable: false),
                    PuntosDerrota = table.Column<int>(type: "INTEGER", nullable: false),
                    TiempoLimiteSegundos = table.Column<int>(type: "INTEGER", nullable: false),
                    ToleranciaPesoGramos = table.Column<decimal>(type: "TEXT", precision: 8, scale: 2, nullable: false),
                    TarifaInscripcionSoles = table.Column<decimal>(type: "TEXT", precision: 12, scale: 2, nullable: false),
                    PrecioEntradaTaquillaSoles = table.Column<decimal>(type: "TEXT", precision: 12, scale: 2, nullable: false),
                    CantidadEntradasVendidas = table.Column<int>(type: "INTEGER", nullable: false),
                    Estado = table.Column<int>(type: "INTEGER", nullable: false),
                    FechaCierre = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    Observaciones = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventosGallera", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UsuariosSistema",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    NombreUsuario = table.Column<string>(type: "TEXT", nullable: false),
                    NombreCompleto = table.Column<string>(type: "TEXT", nullable: false),
                    ClaveHash = table.Column<string>(type: "TEXT", nullable: false),
                    ClaveSalt = table.Column<string>(type: "TEXT", nullable: false),
                    Rol = table.Column<int>(type: "INTEGER", nullable: false),
                    Activo = table.Column<bool>(type: "INTEGER", nullable: false),
                    FechaCreacion = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UltimoAcceso = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UsuariosSistema", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Galpones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EventoId = table.Column<int>(type: "INTEGER", nullable: false),
                    NombreGalpon = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    NombreDuenio = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    DocumentoIdentidad = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    Telefono = table.Column<string>(type: "TEXT", maxLength: 25, nullable: true),
                    Ciudad = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Pais = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    FotoUrl = table.Column<string>(type: "TEXT", nullable: true),
                    FechaRegistro = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Galpones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Galpones_EventosGallera_EventoId",
                        column: x => x.EventoId,
                        principalTable: "EventosGallera",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "VentasTaquilla",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EventoId = table.Column<int>(type: "INTEGER", nullable: false),
                    TipoEntrada = table.Column<string>(type: "TEXT", nullable: false),
                    CantidadBoletos = table.Column<int>(type: "INTEGER", nullable: false),
                    PrecioUnitarioSoles = table.Column<decimal>(type: "TEXT", precision: 12, scale: 2, nullable: false),
                    TotalSoles = table.Column<decimal>(type: "TEXT", precision: 12, scale: 2, nullable: false),
                    MetodoPago = table.Column<string>(type: "TEXT", nullable: false),
                    NumeroComprobante = table.Column<string>(type: "TEXT", nullable: true),
                    FechaVenta = table.Column<DateTime>(type: "TEXT", nullable: false),
                    NombreUsuarioTaquillero = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VentasTaquilla", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VentasTaquilla_EventosGallera_EventoId",
                        column: x => x.EventoId,
                        principalTable: "EventosGallera",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GallosCombate",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EventoId = table.Column<int>(type: "INTEGER", nullable: false),
                    GalponId = table.Column<int>(type: "INTEGER", nullable: false),
                    NumeroAnillo = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    PesoGramos = table.Column<decimal>(type: "TEXT", precision: 8, scale: 2, nullable: false),
                    ColorPluma = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    TipoArma = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    EstadoSanitario = table.Column<int>(type: "INTEGER", nullable: false),
                    MotivoObservacion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    CasillaJaula = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    FechaPesaje = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GallosCombate", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GallosCombate_EventosGallera_EventoId",
                        column: x => x.EventoId,
                        principalTable: "EventosGallera",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GallosCombate_Galpones_GalponId",
                        column: x => x.GalponId,
                        principalTable: "Galpones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PeleasCombate",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EventoId = table.Column<int>(type: "INTEGER", nullable: false),
                    NumeroPelea = table.Column<int>(type: "INTEGER", nullable: false),
                    GalloRojoId = table.Column<int>(type: "INTEGER", nullable: false),
                    GalloAzulId = table.Column<int>(type: "INTEGER", nullable: false),
                    DiferenciaPesoGramos = table.Column<decimal>(type: "TEXT", precision: 8, scale: 2, nullable: false),
                    EsPactoManual = table.Column<bool>(type: "INTEGER", nullable: false),
                    TipoPelea = table.Column<int>(type: "INTEGER", nullable: false),
                    MotivoPactoLibre = table.Column<string>(type: "TEXT", maxLength: 250, nullable: true),
                    MontoApuestaPactadaSoles = table.Column<decimal>(type: "TEXT", precision: 12, scale: 2, nullable: true),
                    Estado = table.Column<int>(type: "INTEGER", nullable: false),
                    Resultado = table.Column<int>(type: "INTEGER", nullable: false),
                    GalloGanadorId = table.Column<int>(type: "INTEGER", nullable: true),
                    GalponGanadoraId = table.Column<int>(type: "INTEGER", nullable: true),
                    DuracionSegundos = table.Column<int>(type: "INTEGER", nullable: false),
                    MotivoFin = table.Column<int>(type: "INTEGER", nullable: false),
                    NotasJuez = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    FechaInicio = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    FechaFinalizacion = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PeleasCombate", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PeleasCombate_EventosGallera_EventoId",
                        column: x => x.EventoId,
                        principalTable: "EventosGallera",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PeleasCombate_GallosCombate_GalloAzulId",
                        column: x => x.GalloAzulId,
                        principalTable: "GallosCombate",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PeleasCombate_GallosCombate_GalloRojoId",
                        column: x => x.GalloRojoId,
                        principalTable: "GallosCombate",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GallosCombate_EventoId",
                table: "GallosCombate",
                column: "EventoId");

            migrationBuilder.CreateIndex(
                name: "IX_GallosCombate_GalponId",
                table: "GallosCombate",
                column: "GalponId");

            migrationBuilder.CreateIndex(
                name: "IX_PeleasCombate_EventoId",
                table: "PeleasCombate",
                column: "EventoId");

            migrationBuilder.CreateIndex(
                name: "IX_PeleasCombate_GalloAzulId",
                table: "PeleasCombate",
                column: "GalloAzulId");

            migrationBuilder.CreateIndex(
                name: "IX_PeleasCombate_GalloRojoId",
                table: "PeleasCombate",
                column: "GalloRojoId");

            migrationBuilder.CreateIndex(
                name: "IX_Galpones_EventoId",
                table: "Galpones",
                column: "EventoId");

            migrationBuilder.CreateIndex(
                name: "IX_UsuariosSistema_NombreUsuario",
                table: "UsuariosSistema",
                column: "NombreUsuario",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VentasTaquilla_EventoId",
                table: "VentasTaquilla",
                column: "EventoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PeleasCombate");

            migrationBuilder.DropTable(
                name: "UsuariosSistema");

            migrationBuilder.DropTable(
                name: "VentasTaquilla");

            migrationBuilder.DropTable(
                name: "GallosCombate");

            migrationBuilder.DropTable(
                name: "Galpones");

            migrationBuilder.DropTable(
                name: "EventosGallera");

            migrationBuilder.CreateTable(
                name: "ConcursosBelleza",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Descripcion = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Ubicacion = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConcursosBelleza", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Galleras",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Telefono = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Ubicacion = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Galleras", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Mercancias",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Cantidad = table.Column<int>(type: "integer", nullable: false),
                    Nombre = table.Column<string>(type: "text", nullable: false),
                    Precio = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Mercancias", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Propietarios",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Correo = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: true),
                    Documento = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Telefono = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Propietarios", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Animales",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    GalleraId = table.Column<int>(type: "integer", nullable: true),
                    MadreId = table.Column<int>(type: "integer", nullable: true),
                    PadreId = table.Column<int>(type: "integer", nullable: true),
                    PropietarioId = table.Column<int>(type: "integer", nullable: true),
                    AlturaCm = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    CodigoRegistro = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ColorPlumaje = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    EnvergaduraCm = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    FechaNacimiento = table.Column<DateOnly>(type: "date", nullable: true),
                    LongitudCm = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    Nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PesoKg = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    Raza = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Sexo = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Animales", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Animales_Animales_MadreId",
                        column: x => x.MadreId,
                        principalTable: "Animales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Animales_Animales_PadreId",
                        column: x => x.PadreId,
                        principalTable: "Animales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Animales_Galleras_GalleraId",
                        column: x => x.GalleraId,
                        principalTable: "Galleras",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Animales_Propietarios_PropietarioId",
                        column: x => x.PropietarioId,
                        principalTable: "Propietarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Emparejamientos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AnimalAId = table.Column<int>(type: "integer", nullable: false),
                    AnimalBId = table.Column<int>(type: "integer", nullable: false),
                    ConcursoBellezaId = table.Column<int>(type: "integer", nullable: false),
                    GanadorId = table.Column<int>(type: "integer", nullable: true),
                    PuntuacionAnimalA = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    PuntuacionAnimalB = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    Ronda = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Emparejamientos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Emparejamientos_Animales_AnimalAId",
                        column: x => x.AnimalAId,
                        principalTable: "Animales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Emparejamientos_Animales_AnimalBId",
                        column: x => x.AnimalBId,
                        principalTable: "Animales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Emparejamientos_Animales_GanadorId",
                        column: x => x.GanadorId,
                        principalTable: "Animales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Emparejamientos_ConcursosBelleza_ConcursoBellezaId",
                        column: x => x.ConcursoBellezaId,
                        principalTable: "ConcursosBelleza",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Animales_CodigoRegistro",
                table: "Animales",
                column: "CodigoRegistro",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Animales_GalleraId",
                table: "Animales",
                column: "GalleraId");

            migrationBuilder.CreateIndex(
                name: "IX_Animales_MadreId",
                table: "Animales",
                column: "MadreId");

            migrationBuilder.CreateIndex(
                name: "IX_Animales_PadreId",
                table: "Animales",
                column: "PadreId");

            migrationBuilder.CreateIndex(
                name: "IX_Animales_PropietarioId",
                table: "Animales",
                column: "PropietarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Emparejamientos_AnimalAId",
                table: "Emparejamientos",
                column: "AnimalAId");

            migrationBuilder.CreateIndex(
                name: "IX_Emparejamientos_AnimalBId",
                table: "Emparejamientos",
                column: "AnimalBId");

            migrationBuilder.CreateIndex(
                name: "IX_Emparejamientos_ConcursoBellezaId",
                table: "Emparejamientos",
                column: "ConcursoBellezaId");

            migrationBuilder.CreateIndex(
                name: "IX_Emparejamientos_GanadorId",
                table: "Emparejamientos",
                column: "GanadorId");
        }
    }
}
