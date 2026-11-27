using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace MoveVan.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fase1_Identidade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "DocumentoLegal",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TipoDocumento = table.Column<string>(type: "varchar(30)", nullable: false),
                    Versao = table.Column<string>(type: "varchar(20)", nullable: false),
                    Conteudo = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DataPublicacao = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentoLegal", x => x.Id);
                    table.CheckConstraint("CK_DocumentoLegal_Tipo", "TipoDocumento IN ('TERMOS_USO','POLITICA_PRIVACIDADE')");
                });

            migrationBuilder.CreateTable(
                name: "OutboxMensagem",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tipo = table.Column<string>(type: "varchar(100)", nullable: false),
                    Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ChaveIdempotencia = table.Column<string>(type: "varchar(200)", nullable: false),
                    DataCriacao = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    DataProcessamento = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    Tentativas = table.Column<int>(type: "int", nullable: false),
                    UltimoErro = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxMensagem", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Usuario",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NomeCompleto = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    EmailNormalizado = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    CPF = table.Column<string>(type: "char(11)", nullable: false),
                    SenhaHash = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    TipoUsuario = table.Column<string>(type: "varchar(20)", nullable: false),
                    StatusCadastro = table.Column<string>(type: "varchar(20)", nullable: false),
                    DataCadastro = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    DataAprovacao = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    AprovadoPorUsuarioId = table.Column<long>(type: "bigint", nullable: true),
                    DataRejeicao = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    RejeitadoPorUsuarioId = table.Column<long>(type: "bigint", nullable: true),
                    MotivoReprovacao = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DataUltimaAlteracaoSenha = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Usuario", x => x.Id);
                    table.CheckConstraint("CK_Usuario_Aprovacao", "StatusCadastro <> 'APROVADO' OR DataAprovacao IS NOT NULL");
                    table.CheckConstraint("CK_Usuario_CPF", "LEN(CPF) = 11 AND CPF NOT LIKE '%[^0-9]%'");
                    table.CheckConstraint("CK_Usuario_Rejeicao", "StatusCadastro <> 'REJEITADO' OR (DataRejeicao IS NOT NULL AND MotivoReprovacao IS NOT NULL)");
                    table.CheckConstraint("CK_Usuario_Status", "StatusCadastro IN ('PENDENTE','APROVADO','REJEITADO','BLOQUEADO','DESATIVADO')");
                    table.CheckConstraint("CK_Usuario_Tipo", "TipoUsuario IN ('RESPONSAVEL','MOTORISTA','ADMINISTRADOR')");
                    table.ForeignKey(
                        name: "FK_Usuario_AprovadoPor",
                        column: x => x.AprovadoPorUsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Usuario_RejeitadoPor",
                        column: x => x.RejeitadoPorUsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "AceiteDocumento",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    DocumentoLegalId = table.Column<long>(type: "bigint", nullable: false),
                    DataHoraAceite = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    IpOrigem = table.Column<string>(type: "varchar(45)", nullable: true),
                    ConsentimentoExplicito = table.Column<bool>(type: "bit", nullable: false),
                    RevogadoEm = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AceiteDocumento", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AceiteDocumento_DocumentoLegal",
                        column: x => x.DocumentoLegalId,
                        principalSchema: "dbo",
                        principalTable: "DocumentoLegal",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AceiteDocumento_Usuario",
                        column: x => x.UsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Auditoria",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: true),
                    Acao = table.Column<string>(type: "varchar(60)", nullable: false),
                    Entidade = table.Column<string>(type: "varchar(60)", nullable: false),
                    EntidadeId = table.Column<string>(type: "varchar(64)", nullable: false),
                    DataHora = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    ValoresAnteriores = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ValoresNovos = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Motivo = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CorrelationId = table.Column<string>(type: "varchar(64)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Auditoria", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Auditoria_Usuario",
                        column: x => x.UsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Motorista",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    DataLiberacao = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Motorista", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Motorista_Usuario",
                        column: x => x.UsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ParametroSistema",
                schema: "dbo",
                columns: table => new
                {
                    Chave = table.Column<string>(type: "varchar(60)", nullable: false),
                    Valor = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Descricao = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    DataAtualizacao = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    AtualizadoPorUsuarioId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParametroSistema", x => x.Chave);
                    table.ForeignKey(
                        name: "FK_ParametroSistema_Usuario",
                        column: x => x.AtualizadoPorUsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "SessaoAutenticacao",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    RefreshTokenHash = table.Column<string>(type: "char(64)", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    ExpiraEm = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    RevogadoEm = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    MotivoRevogacao = table.Column<string>(type: "varchar(30)", nullable: true),
                    SubstituidoPorId = table.Column<long>(type: "bigint", nullable: true),
                    Dispositivo = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    IP = table.Column<string>(type: "varchar(45)", nullable: true),
                    UltimoUsoEm = table.Column<DateTime>(type: "datetime2(0)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessaoAutenticacao", x => x.Id);
                    table.CheckConstraint("CK_SessaoAutenticacao_Datas", "ExpiraEm > CriadoEm");
                    table.ForeignKey(
                        name: "FK_SessaoAutenticacao_SubstituidoPor",
                        column: x => x.SubstituidoPorId,
                        principalSchema: "dbo",
                        principalTable: "SessaoAutenticacao",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SessaoAutenticacao_Usuario",
                        column: x => x.UsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TokenRecuperacaoSenha",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    TokenHash = table.Column<string>(type: "char(64)", nullable: false),
                    DataCriacao = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    DataExpiracao = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    DataUtilizacao = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    DataInvalidacao = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TokenRecuperacaoSenha", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TokenRecuperacaoSenha_Usuario",
                        column: x => x.UsuarioId,
                        principalSchema: "dbo",
                        principalTable: "Usuario",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CodigoMotoristaHistorico",
                schema: "dbo",
                columns: table => new
                {
                    Codigo = table.Column<string>(type: "char(4)", nullable: false),
                    MotoristaId = table.Column<long>(type: "bigint", nullable: false),
                    ReservadoEm = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CodigoMotoristaHistorico", x => x.Codigo);
                    table.CheckConstraint("CK_CodigoMotorista_Formato", "LEN(Codigo) = 4 AND Codigo NOT LIKE '%[^0-9]%' AND Codigo <> '0000'");
                    table.ForeignKey(
                        name: "FK_CodigoMotorista_Motorista",
                        column: x => x.MotoristaId,
                        principalSchema: "dbo",
                        principalTable: "Motorista",
                        principalColumn: "Id");
                });

            migrationBuilder.InsertData(
                schema: "dbo",
                table: "ParametroSistema",
                columns: new[] { "Chave", "AtualizadoPorUsuarioId", "DataAtualizacao", "Descricao", "Valor" },
                values: new object[,]
                {
                    { "ACCESS_TOKEN_MINUTES", null, null, "Validade do access token JWT, em minutos.", "15" },
                    { "ETA_ALERT_THRESHOLDS_MINUTES", null, null, "Limiares de alerta de chegada, em minutos (lista).", "10,5,2" },
                    { "ETA_RECALC_SECONDS", null, null, "Intervalo de recálculo do ETA, em segundos.", "30" },
                    { "GPS_INTERVAL_SECONDS", null, null, "Intervalo de envio de GPS pelo app do motorista, em segundos.", "10" },
                    { "GPS_RETENTION_DAYS", null, null, "Retenção do histórico de GPS, em dias.", "7" },
                    { "MAX_PASSAGEIROS_POR_MOTORISTA", null, null, "Capacidade máxima de passageiros vinculados ativos por motorista.", "20" },
                    { "PASSWORD_RESET_MINUTES", null, null, "Validade do token de recuperação de senha, em minutos.", "15" },
                    { "REFRESH_TOKEN_DAYS", null, null, "Validade do refresh token, em dias.", "30" },
                    { "WAIT_CONFIRMATION_MINUTES", null, null, "Tempo de espera até perguntar se o responsável deseja continuar, em minutos.", "60" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_AceiteDocumento_DocumentoLegalId",
                schema: "dbo",
                table: "AceiteDocumento",
                column: "DocumentoLegalId");

            migrationBuilder.CreateIndex(
                name: "IX_AceiteDocumento_Usuario",
                schema: "dbo",
                table: "AceiteDocumento",
                columns: new[] { "UsuarioId", "DocumentoLegalId" });

            migrationBuilder.CreateIndex(
                name: "IX_Auditoria_DataHora",
                schema: "dbo",
                table: "Auditoria",
                column: "DataHora");

            migrationBuilder.CreateIndex(
                name: "IX_Auditoria_Entidade",
                schema: "dbo",
                table: "Auditoria",
                columns: new[] { "Entidade", "EntidadeId", "DataHora" });

            migrationBuilder.CreateIndex(
                name: "IX_Auditoria_UsuarioId",
                schema: "dbo",
                table: "Auditoria",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "UQ_CodigoMotorista_Motorista",
                schema: "dbo",
                table: "CodigoMotoristaHistorico",
                column: "MotoristaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_DocumentoLegal_Tipo_Ativo",
                schema: "dbo",
                table: "DocumentoLegal",
                column: "TipoDocumento",
                unique: true,
                filter: "[Ativo] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_DocumentoLegal_Tipo_Versao",
                schema: "dbo",
                table: "DocumentoLegal",
                columns: new[] { "TipoDocumento", "Versao" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_Motorista_Usuario",
                schema: "dbo",
                table: "Motorista",
                column: "UsuarioId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMensagem_Pendentes",
                schema: "dbo",
                table: "OutboxMensagem",
                column: "DataCriacao",
                filter: "[DataProcessamento] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_OutboxMensagem_ChaveIdempotencia",
                schema: "dbo",
                table: "OutboxMensagem",
                column: "ChaveIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParametroSistema_AtualizadoPorUsuarioId",
                schema: "dbo",
                table: "ParametroSistema",
                column: "AtualizadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_SessaoAutenticacao_SubstituidoPorId",
                schema: "dbo",
                table: "SessaoAutenticacao",
                column: "SubstituidoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_SessaoAutenticacao_Usuario_Ativas",
                schema: "dbo",
                table: "SessaoAutenticacao",
                column: "UsuarioId",
                filter: "[RevogadoEm] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_SessaoAutenticacao_TokenHash",
                schema: "dbo",
                table: "SessaoAutenticacao",
                column: "RefreshTokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TokenRecuperacaoSenha_Usuario",
                schema: "dbo",
                table: "TokenRecuperacaoSenha",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "UX_TokenRecuperacaoSenha_TokenHash",
                schema: "dbo",
                table: "TokenRecuperacaoSenha",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Usuario_AprovadoPorUsuarioId",
                schema: "dbo",
                table: "Usuario",
                column: "AprovadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Usuario_RejeitadoPorUsuarioId",
                schema: "dbo",
                table: "Usuario",
                column: "RejeitadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Usuario_Status_Tipo",
                schema: "dbo",
                table: "Usuario",
                columns: new[] { "StatusCadastro", "TipoUsuario" });

            migrationBuilder.CreateIndex(
                name: "UX_Usuario_CPF",
                schema: "dbo",
                table: "Usuario",
                column: "CPF",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Usuario_EmailNormalizado",
                schema: "dbo",
                table: "Usuario",
                column: "EmailNormalizado",
                unique: true);

            migrationBuilder.Sql(Sql.Fase1Sql.ProcedureGerarCodigoMotorista);
            migrationBuilder.Sql(Sql.Fase1Sql.TriggerAuditoriaImutavel);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Sql.Fase1Sql.Down);

            migrationBuilder.DropTable(
                name: "AceiteDocumento",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Auditoria",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "CodigoMotoristaHistorico",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "OutboxMensagem",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ParametroSistema",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "SessaoAutenticacao",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "TokenRecuperacaoSenha",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "DocumentoLegal",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Motorista",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Usuario",
                schema: "dbo");
        }
    }
}
