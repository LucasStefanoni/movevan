using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RotaVan.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase4_Localizacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SessaoCompartilhamento",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MotoristaId = table.Column<long>(type: "bigint", nullable: false),
                    DataInicio = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    DataFim = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    Status = table.Column<string>(type: "varchar(20)", nullable: false),
                    MotivoEncerramento = table.Column<string>(type: "varchar(20)", nullable: true),
                    UltimaLatitude = table.Column<decimal>(type: "decimal(10,7)", precision: 10, scale: 7, nullable: true),
                    UltimaLongitude = table.Column<decimal>(type: "decimal(10,7)", precision: 10, scale: 7, nullable: true),
                    UltimaPrecisaoMetros = table.Column<decimal>(type: "decimal(8,2)", precision: 8, scale: 2, nullable: true),
                    DataUltimaCaptura = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    DataUltimoRecebimento = table.Column<DateTime>(type: "datetime2(3)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessaoCompartilhamento", x => x.Id);
                    table.CheckConstraint("CK_SessaoCompartilhamento_Datas", "(Status = 'ATIVA' AND DataFim IS NULL) OR (Status = 'ENCERRADA' AND DataFim IS NOT NULL)");
                    table.CheckConstraint("CK_SessaoCompartilhamento_Motivo", "MotivoEncerramento IS NULL OR MotivoEncerramento IN ('MOTORISTA','CONTA_SUSPENSA')");
                    table.CheckConstraint("CK_SessaoCompartilhamento_Status", "Status IN ('ATIVA','ENCERRADA')");
                    table.ForeignKey(
                        name: "FK_SessaoCompartilhamento_Motorista",
                        column: x => x.MotoristaId,
                        principalSchema: "dbo",
                        principalTable: "Motorista",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LocalizacaoMotorista",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SessaoCompartilhamentoId = table.Column<long>(type: "bigint", nullable: false),
                    Latitude = table.Column<decimal>(type: "decimal(10,7)", precision: 10, scale: 7, nullable: false),
                    Longitude = table.Column<decimal>(type: "decimal(10,7)", precision: 10, scale: 7, nullable: false),
                    PrecisaoMetros = table.Column<decimal>(type: "decimal(8,2)", precision: 8, scale: 2, nullable: true),
                    DataCaptura = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    DataRegistro = table.Column<DateTime>(type: "datetime2(3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LocalizacaoMotorista", x => x.Id);
                    table.CheckConstraint("CK_Localizacao_Latitude", "Latitude BETWEEN -90 AND 90");
                    table.CheckConstraint("CK_Localizacao_Longitude", "Longitude BETWEEN -180 AND 180");
                    table.CheckConstraint("CK_Localizacao_Precisao", "PrecisaoMetros IS NULL OR PrecisaoMetros >= 0");
                    table.ForeignKey(
                        name: "FK_LocalizacaoMotorista_Sessao",
                        column: x => x.SessaoCompartilhamentoId,
                        principalSchema: "dbo",
                        principalTable: "SessaoCompartilhamento",
                        principalColumn: "Id");
                });

            migrationBuilder.InsertData(
                schema: "dbo",
                table: "ParametroSistema",
                columns: new[] { "Chave", "AtualizadoPorUsuarioId", "DataAtualizacao", "Descricao", "Valor" },
                values: new object[,]
                {
                    { "GPS_MAX_ACCURACY_METERS", null, null, "Precisão máxima aceita para um ponto GPS, em metros.", "100" },
                    { "GPS_MAX_SPEED_KMH", null, null, "Velocidade acima da qual um ponto é considerado impossível, em km/h.", "150" },
                    { "GPS_STALE_SECONDS", null, null, "Tempo sem posição nova para considerar a localização desatualizada, em segundos.", "60" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_LocalizacaoMotorista_DataRegistro",
                schema: "dbo",
                table: "LocalizacaoMotorista",
                column: "DataRegistro");

            migrationBuilder.CreateIndex(
                name: "IX_LocalizacaoMotorista_Sessao_Data",
                schema: "dbo",
                table: "LocalizacaoMotorista",
                columns: new[] { "SessaoCompartilhamentoId", "DataCaptura" },
                descending: new[] { false, true })
                .Annotation("SqlServer:Include", new[] { "Latitude", "Longitude", "PrecisaoMetros" });

            migrationBuilder.CreateIndex(
                name: "IX_SessaoCompartilhamento_Motorista_Inicio",
                schema: "dbo",
                table: "SessaoCompartilhamento",
                columns: new[] { "MotoristaId", "DataInicio" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_SessaoCompartilhamento_UltimoRecebimento",
                schema: "dbo",
                table: "SessaoCompartilhamento",
                column: "DataUltimoRecebimento",
                filter: "[UltimaLatitude] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_SessaoCompartilhamento_Motorista_Ativa",
                schema: "dbo",
                table: "SessaoCompartilhamento",
                column: "MotoristaId",
                unique: true,
                filter: "[Status] = 'ATIVA'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LocalizacaoMotorista",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "SessaoCompartilhamento",
                schema: "dbo");

            migrationBuilder.DeleteData(
                schema: "dbo",
                table: "ParametroSistema",
                keyColumn: "Chave",
                keyValue: "GPS_MAX_ACCURACY_METERS");

            migrationBuilder.DeleteData(
                schema: "dbo",
                table: "ParametroSistema",
                keyColumn: "Chave",
                keyValue: "GPS_MAX_SPEED_KMH");

            migrationBuilder.DeleteData(
                schema: "dbo",
                table: "ParametroSistema",
                keyColumn: "Chave",
                keyValue: "GPS_STALE_SECONDS");
        }
    }
}
