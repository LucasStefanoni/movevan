using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoveVan.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase3_Vinculos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VinculoMotoristaPassageiro",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MotoristaId = table.Column<long>(type: "bigint", nullable: false),
                    PassageiroId = table.Column<long>(type: "bigint", nullable: false),
                    SolicitadoPorUsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", nullable: false),
                    DataSolicitacao = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    DataAprovacao = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    AprovadoPorUsuarioId = table.Column<long>(type: "bigint", nullable: true),
                    VinculoSubstituidoId = table.Column<long>(type: "bigint", nullable: true),
                    DataRejeicao = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    RejeitadoPorUsuarioId = table.Column<long>(type: "bigint", nullable: true),
                    MotivoRejeicao = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DataCancelamento = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    DataEncerramento = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    EncerradoPorUsuarioId = table.Column<long>(type: "bigint", nullable: true),
                    MotivoEncerramento = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VinculoMotoristaPassageiro", x => x.Id);
                    table.CheckConstraint("CK_Vinculo_Aprovacao", "Status NOT IN ('APROVADO','ENCERRADO') OR (DataAprovacao IS NOT NULL AND AprovadoPorUsuarioId IS NOT NULL)");
                    table.CheckConstraint("CK_Vinculo_Cancelamento", "Status <> 'CANCELADO' OR DataCancelamento IS NOT NULL");
                    table.CheckConstraint("CK_Vinculo_Encerramento", "Status <> 'ENCERRADO' OR (DataEncerramento IS NOT NULL AND MotivoEncerramento IS NOT NULL)");
                    table.CheckConstraint("CK_Vinculo_Rejeicao", "Status <> 'REJEITADO' OR (DataRejeicao IS NOT NULL AND RejeitadoPorUsuarioId IS NOT NULL AND MotivoRejeicao IS NOT NULL)");
                    table.CheckConstraint("CK_Vinculo_Status", "Status IN ('PENDENTE','APROVADO','REJEITADO','CANCELADO','ENCERRADO')");
                    table.ForeignKey(
                        name: "FK_Vinculo_AprovadoPor",
                        column: x => x.AprovadoPorUsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Vinculo_EncerradoPor",
                        column: x => x.EncerradoPorUsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Vinculo_Motorista",
                        column: x => x.MotoristaId,
                        principalSchema: "dbo",
                        principalTable: "Motorista",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Vinculo_Passageiro",
                        column: x => x.PassageiroId,
                        principalSchema: "dbo",
                        principalTable: "Passageiro",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Vinculo_RejeitadoPor",
                        column: x => x.RejeitadoPorUsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Vinculo_SolicitadoPor",
                        column: x => x.SolicitadoPorUsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Vinculo_Substituido",
                        column: x => x.VinculoSubstituidoId,
                        principalSchema: "dbo",
                        principalTable: "VinculoMotoristaPassageiro",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Vinculo_Motorista_Status",
                schema: "dbo",
                table: "VinculoMotoristaPassageiro",
                columns: new[] { "MotoristaId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Vinculo_Status_Data",
                schema: "dbo",
                table: "VinculoMotoristaPassageiro",
                columns: new[] { "Status", "DataSolicitacao" });

            migrationBuilder.CreateIndex(
                name: "IX_VinculoMotoristaPassageiro_AprovadoPorUsuarioId",
                schema: "dbo",
                table: "VinculoMotoristaPassageiro",
                column: "AprovadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_VinculoMotoristaPassageiro_EncerradoPorUsuarioId",
                schema: "dbo",
                table: "VinculoMotoristaPassageiro",
                column: "EncerradoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_VinculoMotoristaPassageiro_RejeitadoPorUsuarioId",
                schema: "dbo",
                table: "VinculoMotoristaPassageiro",
                column: "RejeitadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_VinculoMotoristaPassageiro_SolicitadoPorUsuarioId",
                schema: "dbo",
                table: "VinculoMotoristaPassageiro",
                column: "SolicitadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_VinculoMotoristaPassageiro_VinculoSubstituidoId",
                schema: "dbo",
                table: "VinculoMotoristaPassageiro",
                column: "VinculoSubstituidoId");

            migrationBuilder.CreateIndex(
                name: "UX_Vinculo_Passageiro_Aprovado",
                schema: "dbo",
                table: "VinculoMotoristaPassageiro",
                column: "PassageiroId",
                unique: true,
                filter: "[Status] = 'APROVADO'");

            migrationBuilder.CreateIndex(
                name: "UX_Vinculo_Passageiro_Pendente",
                schema: "dbo",
                table: "VinculoMotoristaPassageiro",
                column: "PassageiroId",
                unique: true,
                filter: "[Status] = 'PENDENTE'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VinculoMotoristaPassageiro",
                schema: "dbo");
        }
    }
}
