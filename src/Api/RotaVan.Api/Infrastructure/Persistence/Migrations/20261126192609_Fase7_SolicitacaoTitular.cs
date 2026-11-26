using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RotaVan.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase7_SolicitacaoTitular : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SolicitacaoTitular",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    Tipo = table.Column<string>(type: "varchar(30)", nullable: false),
                    Detalhes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "varchar(20)", nullable: false),
                    DataSolicitacao = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    DataConclusao = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    ConcluidaPorUsuarioId = table.Column<long>(type: "bigint", nullable: true),
                    Resposta = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SolicitacaoTitular", x => x.Id);
                    table.CheckConstraint("CK_SolicitacaoTitular_Conclusao", "Status = 'ABERTA' OR (DataConclusao IS NOT NULL AND ConcluidaPorUsuarioId IS NOT NULL AND Resposta IS NOT NULL)");
                    table.CheckConstraint("CK_SolicitacaoTitular_Status", "Status IN ('ABERTA','ATENDIDA','RECUSADA')");
                    table.CheckConstraint("CK_SolicitacaoTitular_Tipo", "Tipo IN ('EXCLUSAO','CORRECAO','REVOGACAO_CONSENTIMENTO','INFORMACAO')");
                    table.ForeignKey(
                        name: "FK_SolicitacaoTitular_ConcluidaPor",
                        column: x => x.ConcluidaPorUsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SolicitacaoTitular_Usuario",
                        column: x => x.UsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_SolicitacaoTitular_ConcluidaPorUsuarioId",
                schema: "dbo",
                table: "SolicitacaoTitular",
                column: "ConcluidaPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_SolicitacaoTitular_Status_Data",
                schema: "dbo",
                table: "SolicitacaoTitular",
                columns: new[] { "Status", "DataSolicitacao" });

            migrationBuilder.CreateIndex(
                name: "UX_SolicitacaoTitular_Aberta",
                schema: "dbo",
                table: "SolicitacaoTitular",
                columns: new[] { "UsuarioId", "Tipo" },
                unique: true,
                filter: "[Status] = 'ABERTA'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SolicitacaoTitular",
                schema: "dbo");
        }
    }
}
