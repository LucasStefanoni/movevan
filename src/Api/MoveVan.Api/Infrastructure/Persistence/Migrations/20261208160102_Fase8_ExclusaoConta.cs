using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoveVan.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase8_ExclusaoConta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DataExclusao",
                schema: "dbo",
                table: "Usuario",
                type: "datetime2(0)",
                nullable: true);

            migrationBuilder.InsertData(
                schema: "dbo",
                table: "ParametroSistema",
                columns: new[] { "Chave", "AtualizadoPorUsuarioId", "DataAtualizacao", "Descricao", "Valor" },
                values: new object[] { "RETENCAO_CONTA_EXCLUIDA_DIAS", null, null, "Retenção dos registros mínimos (IPs de acesso e aceites) de conta excluída, em dias.", "1825" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "dbo",
                table: "ParametroSistema",
                keyColumn: "Chave",
                keyValue: "RETENCAO_CONTA_EXCLUIDA_DIAS");

            migrationBuilder.DropColumn(
                name: "DataExclusao",
                schema: "dbo",
                table: "Usuario");
        }
    }
}
