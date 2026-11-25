using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace apigallera.Migrations
{
    /// <inheritdoc />
    public partial class CrearGestionGallera : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConcursosBelleza",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Fecha = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Ubicacion = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    Descripcion = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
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
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Ubicacion = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    Telefono = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Galleras", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Propietarios",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Documento = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Telefono = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Correo = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: true)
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
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CodigoRegistro = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Sexo = table.Column<int>(type: "integer", nullable: false),
                    Raza = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    FechaNacimiento = table.Column<DateOnly>(type: "date", nullable: true),
                    PesoKg = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    AlturaCm = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    LongitudCm = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    EnvergaduraCm = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    ColorPlumaje = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PropietarioId = table.Column<int>(type: "integer", nullable: true),
                    GalleraId = table.Column<int>(type: "integer", nullable: true),
                    PadreId = table.Column<int>(type: "integer", nullable: true),
                    MadreId = table.Column<int>(type: "integer", nullable: true)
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
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ConcursoBellezaId = table.Column<int>(type: "integer", nullable: false),
                    AnimalAId = table.Column<int>(type: "integer", nullable: false),
                    AnimalBId = table.Column<int>(type: "integer", nullable: false),
                    Ronda = table.Column<int>(type: "integer", nullable: false),
                    PuntuacionAnimalA = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    PuntuacionAnimalB = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    GanadorId = table.Column<int>(type: "integer", nullable: true)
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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Emparejamientos");

            migrationBuilder.DropTable(
                name: "Animales");

            migrationBuilder.DropTable(
                name: "ConcursosBelleza");

            migrationBuilder.DropTable(
                name: "Galleras");

            migrationBuilder.DropTable(
                name: "Propietarios");
        }
    }
}
