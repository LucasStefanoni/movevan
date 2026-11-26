using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RotaVan.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase2_Cadastros : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "PassageiroId",
                schema: "dbo",
                table: "AceiteDocumento",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Passageiro",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResponsavelUsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    NomeCompleto = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    DataNascimento = table.Column<DateOnly>(type: "date", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    DataCadastro = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    DataAtualizacao = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Passageiro", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Passageiro_Responsavel",
                        column: x => x.ResponsavelUsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Veiculo",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MotoristaId = table.Column<long>(type: "bigint", nullable: false),
                    Modelo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Placa = table.Column<string>(type: "varchar(7)", nullable: false),
                    Ano = table.Column<short>(type: "smallint", nullable: false),
                    Cor = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    DataCadastro = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    DataAtualizacao = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Veiculo", x => x.Id);
                    table.CheckConstraint("CK_Veiculo_Ano", "Ano BETWEEN 1980 AND 2100");
                    table.CheckConstraint("CK_Veiculo_Placa", "LEN(Placa) = 7 AND Placa LIKE '[A-Z][A-Z][A-Z][0-9][A-Z0-9][0-9][0-9]'");
                    table.ForeignKey(
                        name: "FK_Veiculo_Motorista",
                        column: x => x.MotoristaId,
                        principalSchema: "dbo",
                        principalTable: "Motorista",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Endereco",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PassageiroId = table.Column<long>(type: "bigint", nullable: false),
                    CEP = table.Column<string>(type: "char(8)", nullable: false),
                    Logradouro = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Numero = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Complemento = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Bairro = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Cidade = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Estado = table.Column<string>(type: "char(2)", nullable: false),
                    Pais = table.Column<string>(type: "char(2)", nullable: false),
                    Condominio = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Bloco = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Unidade = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Referencia = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Latitude = table.Column<decimal>(type: "decimal(10,7)", precision: 10, scale: 7, nullable: false),
                    Longitude = table.Column<decimal>(type: "decimal(10,7)", precision: 10, scale: 7, nullable: false),
                    DataAtualizacao = table.Column<DateTime>(type: "datetime2(0)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Endereco", x => x.Id);
                    table.CheckConstraint("CK_Endereco_CEP", "LEN(CEP) = 8 AND CEP NOT LIKE '%[^0-9]%'");
                    table.CheckConstraint("CK_Endereco_Coordenada_Definida", "NOT (Latitude = 0 AND Longitude = 0)");
                    table.CheckConstraint("CK_Endereco_Latitude", "Latitude BETWEEN -90 AND 90");
                    table.CheckConstraint("CK_Endereco_Longitude", "Longitude BETWEEN -180 AND 180");
                    table.ForeignKey(
                        name: "FK_Endereco_Passageiro",
                        column: x => x.PassageiroId,
                        principalSchema: "dbo",
                        principalTable: "Passageiro",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AceiteDocumento_PassageiroId",
                schema: "dbo",
                table: "AceiteDocumento",
                column: "PassageiroId");

            migrationBuilder.CreateIndex(
                name: "UQ_Endereco_Passageiro",
                schema: "dbo",
                table: "Endereco",
                column: "PassageiroId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Passageiro_Responsavel",
                schema: "dbo",
                table: "Passageiro",
                columns: new[] { "ResponsavelUsuarioId", "Ativo" });

            migrationBuilder.CreateIndex(
                name: "UQ_Veiculo_Motorista",
                schema: "dbo",
                table: "Veiculo",
                column: "MotoristaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Veiculo_Placa",
                schema: "dbo",
                table: "Veiculo",
                column: "Placa",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AceiteDocumento_Passageiro",
                schema: "dbo",
                table: "AceiteDocumento",
                column: "PassageiroId",
                principalSchema: "dbo",
                principalTable: "Passageiro",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AceiteDocumento_Passageiro",
                schema: "dbo",
                table: "AceiteDocumento");

            migrationBuilder.DropTable(
                name: "Endereco",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Veiculo",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Passageiro",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_AceiteDocumento_PassageiroId",
                schema: "dbo",
                table: "AceiteDocumento");

            migrationBuilder.DropColumn(
                name: "PassageiroId",
                schema: "dbo",
                table: "AceiteDocumento");
        }
    }
}
