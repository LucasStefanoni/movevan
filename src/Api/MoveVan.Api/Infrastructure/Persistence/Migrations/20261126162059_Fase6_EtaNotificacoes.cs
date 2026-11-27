using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoveVan.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase6_EtaNotificacoes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OutboxMensagem_Pendentes",
                schema: "dbo",
                table: "OutboxMensagem");

            migrationBuilder.AddColumn<int>(
                name: "MenorLimiarAlertado",
                schema: "dbo",
                table: "SessaoAcompanhamento",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DataFalha",
                schema: "dbo",
                table: "OutboxMensagem",
                type: "datetime2(0)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ProximaTentativaEm",
                schema: "dbo",
                table: "OutboxMensagem",
                type: "datetime2(0)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DispositivoUsuario",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    TokenFCM = table.Column<string>(type: "varchar(512)", nullable: false),
                    Plataforma = table.Column<string>(type: "varchar(10)", nullable: false),
                    DataRegistro = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    DataUltimaAtualizacao = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DispositivoUsuario", x => x.Id);
                    table.CheckConstraint("CK_Dispositivo_Plataforma", "Plataforma IN ('ANDROID','IOS')");
                    table.ForeignKey(
                        name: "FK_DispositivoUsuario_Usuario",
                        column: x => x.UsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Notificacao",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    SessaoAcompanhamentoId = table.Column<long>(type: "bigint", nullable: true),
                    SessaoCompartilhamentoId = table.Column<long>(type: "bigint", nullable: true),
                    Tipo = table.Column<string>(type: "varchar(40)", nullable: false),
                    Titulo = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Mensagem = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ChaveIdempotencia = table.Column<string>(type: "varchar(200)", nullable: false),
                    DataCriacao = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    DataEnvio = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    DataLeitura = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    StatusEnvio = table.Column<string>(type: "varchar(20)", nullable: false),
                    Tentativas = table.Column<int>(type: "int", nullable: false),
                    ProximaTentativaEm = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    Erro = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notificacao", x => x.Id);
                    table.CheckConstraint("CK_Notificacao_Status", "StatusEnvio IN ('PENDENTE','ENVIADA','FALHA','DESCARTADA')");
                    table.ForeignKey(
                        name: "FK_Notificacao_SessaoAcompanhamento",
                        column: x => x.SessaoAcompanhamentoId,
                        principalSchema: "dbo",
                        principalTable: "SessaoAcompanhamento",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Notificacao_SessaoCompartilhamento",
                        column: x => x.SessaoCompartilhamentoId,
                        principalSchema: "dbo",
                        principalTable: "SessaoCompartilhamento",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Notificacao_Usuario",
                        column: x => x.UsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_SessaoAcompanhamento_Limiar",
                schema: "dbo",
                table: "SessaoAcompanhamento",
                sql: "MenorLimiarAlertado IS NULL OR MenorLimiarAlertado > 0");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMensagem_Pendentes",
                schema: "dbo",
                table: "OutboxMensagem",
                column: "DataCriacao",
                filter: "[DataProcessamento] IS NULL AND [DataFalha] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DispositivoUsuario_Usuario_Ativo",
                schema: "dbo",
                table: "DispositivoUsuario",
                column: "UsuarioId",
                filter: "[Ativo] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_DispositivoUsuario_Token",
                schema: "dbo",
                table: "DispositivoUsuario",
                column: "TokenFCM",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notificacao_Pendentes",
                schema: "dbo",
                table: "Notificacao",
                column: "DataCriacao",
                filter: "[StatusEnvio] = 'PENDENTE'");

            migrationBuilder.CreateIndex(
                name: "IX_Notificacao_SessaoAcompanhamentoId",
                schema: "dbo",
                table: "Notificacao",
                column: "SessaoAcompanhamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_Notificacao_SessaoCompartilhamentoId",
                schema: "dbo",
                table: "Notificacao",
                column: "SessaoCompartilhamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_Notificacao_Usuario_Data",
                schema: "dbo",
                table: "Notificacao",
                columns: new[] { "UsuarioId", "DataCriacao" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "UX_Notificacao_ChaveIdempotencia",
                schema: "dbo",
                table: "Notificacao",
                column: "ChaveIdempotencia",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DispositivoUsuario",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Notificacao",
                schema: "dbo");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SessaoAcompanhamento_Limiar",
                schema: "dbo",
                table: "SessaoAcompanhamento");

            migrationBuilder.DropIndex(
                name: "IX_OutboxMensagem_Pendentes",
                schema: "dbo",
                table: "OutboxMensagem");

            migrationBuilder.DropColumn(
                name: "MenorLimiarAlertado",
                schema: "dbo",
                table: "SessaoAcompanhamento");

            migrationBuilder.DropColumn(
                name: "DataFalha",
                schema: "dbo",
                table: "OutboxMensagem");

            migrationBuilder.DropColumn(
                name: "ProximaTentativaEm",
                schema: "dbo",
                table: "OutboxMensagem");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMensagem_Pendentes",
                schema: "dbo",
                table: "OutboxMensagem",
                column: "DataCriacao",
                filter: "[DataProcessamento] IS NULL");
        }
    }
}
