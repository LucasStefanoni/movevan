using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoveVan.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase8_ChaveRotasMotorista : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ChaveRotasMotorista",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MotoristaId = table.Column<long>(type: "bigint", nullable: false),
                    ChaveCifrada = table.Column<string>(type: "varchar(200)", nullable: false),
                    Final = table.Column<string>(type: "varchar(4)", nullable: false),
                    DataCadastro = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    DataAtualizacao = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChaveRotasMotorista", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChaveRotasMotorista_Motorista",
                        column: x => x.MotoristaId,
                        principalSchema: "dbo",
                        principalTable: "Motorista",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "UQ_ChaveRotasMotorista_Motorista",
                schema: "dbo",
                table: "ChaveRotasMotorista",
                column: "MotoristaId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChaveRotasMotorista",
                schema: "dbo");
        }
    }
}
