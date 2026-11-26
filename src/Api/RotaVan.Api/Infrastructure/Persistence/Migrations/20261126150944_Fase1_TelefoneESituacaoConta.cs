using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RotaVan.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase1_TelefoneESituacaoConta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Telefone",
                schema: "dbo",
                table: "Usuario",
                type: "varchar(11)",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Usuario_Telefone",
                schema: "dbo",
                table: "Usuario",
                sql: "(TipoUsuario = 'ADMINISTRADOR' AND Telefone IS NULL) OR (Telefone IS NOT NULL AND LEN(Telefone) = 11 AND Telefone NOT LIKE '%[^0-9]%')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Usuario_Telefone",
                schema: "dbo",
                table: "Usuario");

            migrationBuilder.DropColumn(
                name: "Telefone",
                schema: "dbo",
                table: "Usuario");
        }
    }
}
