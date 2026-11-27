using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoveVan.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase5_Acompanhamento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SessaoAcompanhamento",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VinculoId = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "varchar(30)", nullable: false),
                    DataInicio = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    DataFim = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    MotivoEncerramento = table.Column<string>(type: "varchar(40)", nullable: true),
                    DestinoLatitude = table.Column<decimal>(type: "decimal(10,7)", precision: 10, scale: 7, nullable: false),
                    DestinoLongitude = table.Column<decimal>(type: "decimal(10,7)", precision: 10, scale: 7, nullable: false),
                    DestinoEnderecoSnapshot = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: false),
                    DataUltimaLocalizacao = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    EtaAtualMinutos = table.Column<int>(type: "int", nullable: true),
                    EtaCalculadoEm = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    DataReferenciaEspera = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    DataConfirmacaoEsperaSolicitada = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessaoAcompanhamento", x => x.Id);
                    table.CheckConstraint("CK_SessaoAcompanhamento_Destino", "DestinoLatitude BETWEEN -90 AND 90 AND DestinoLongitude BETWEEN -180 AND 180");
                    table.CheckConstraint("CK_SessaoAcompanhamento_Eta", "EtaAtualMinutos IS NULL OR EtaAtualMinutos >= 0");
                    table.CheckConstraint("CK_SessaoAcompanhamento_Fim", "(Status IN ('AGUARDANDO_MOTORISTA','ACOMPANHANDO') AND DataFim IS NULL AND MotivoEncerramento IS NULL) OR (Status IN ('ENCERRADO','CANCELADO') AND DataFim IS NOT NULL AND MotivoEncerramento IS NOT NULL)");
                    table.CheckConstraint("CK_SessaoAcompanhamento_Status", "Status IN ('AGUARDANDO_MOTORISTA','ACOMPANHANDO','ENCERRADO','CANCELADO')");
                    table.ForeignKey(
                        name: "FK_SessaoAcompanhamento_Vinculo",
                        column: x => x.VinculoId,
                        principalSchema: "dbo",
                        principalTable: "VinculoMotoristaPassageiro",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_SessaoAcompanhamento_Abertas",
                schema: "dbo",
                table: "SessaoAcompanhamento",
                column: "DataReferenciaEspera",
                filter: "[Status] IN ('AGUARDANDO_MOTORISTA','ACOMPANHANDO')");

            migrationBuilder.CreateIndex(
                name: "IX_SessaoAcompanhamento_Vinculo_Inicio",
                schema: "dbo",
                table: "SessaoAcompanhamento",
                columns: new[] { "VinculoId", "DataInicio" });

            migrationBuilder.CreateIndex(
                name: "UX_SessaoAcompanhamento_Vinculo_Aberta",
                schema: "dbo",
                table: "SessaoAcompanhamento",
                column: "VinculoId",
                unique: true,
                filter: "[Status] IN ('AGUARDANDO_MOTORISTA','ACOMPANHANDO')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SessaoAcompanhamento",
                schema: "dbo");
        }
    }
}
