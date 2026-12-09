namespace MoveVan.Api.Modules.Administration.Domain;

/// <summary>Registro de auditoria. Imutável: o banco bloqueia UPDATE e DELETE por trigger.</summary>
public class Auditoria
{
    private Auditoria() { }

    public Auditoria(long? usuarioId, string acao, string entidade, string entidadeId, DateTime agoraUtc,
        string? valoresAnteriores, string? valoresNovos, string? motivo, string? correlationId)
    {
        UsuarioId = usuarioId;
        Acao = acao;
        Entidade = entidade;
        EntidadeId = entidadeId;
        DataHora = agoraUtc;
        ValoresAnteriores = valoresAnteriores;
        ValoresNovos = valoresNovos;
        Motivo = motivo;
        CorrelationId = correlationId;
    }

    public long Id { get; private set; }
    public long? UsuarioId { get; private set; }
    public string Acao { get; private set; } = null!;
    public string Entidade { get; private set; } = null!;
    public string EntidadeId { get; private set; } = null!;
    public DateTime DataHora { get; private set; }
    public string? ValoresAnteriores { get; private set; }
    public string? ValoresNovos { get; private set; }
    public string? Motivo { get; private set; }
    public string? CorrelationId { get; private set; }
}

public static class AcoesAuditoria
{
    public const string UsuarioAprovado = "USUARIO_APROVADO";
    public const string UsuarioRejeitado = "USUARIO_REJEITADO";
    public const string CadastroReenviado = "CADASTRO_REENVIADO";
    public const string UsuarioBloqueado = "USUARIO_BLOQUEADO";
    public const string UsuarioDesativado = "USUARIO_DESATIVADO";
    public const string UsuarioReativado = "USUARIO_REATIVADO";
    public const string VinculoAprovado = "VINCULO_APROVADO";
    public const string TrocaMotoristaAprovada = "TROCA_MOTORISTA_APROVADA";
    public const string VinculoRejeitado = "VINCULO_REJEITADO";
    public const string VinculoEncerrado = "VINCULO_ENCERRADO";
    public const string VinculoCanceladoPorDesativacao = "VINCULO_CANCELADO_DESATIVACAO";
    public const string ExportacaoDados = "EXPORTACAO_DADOS_TITULAR";
    public const string SolicitacaoTitularCriada = "SOLICITACAO_TITULAR_CRIADA";
    public const string SolicitacaoTitularConcluida = "SOLICITACAO_TITULAR_CONCLUIDA";
    public const string AdministradorProvisionado = "ADMINISTRADOR_PROVISIONADO";
    public const string ParametroAlterado = "PARAMETRO_ALTERADO";
    public const string ReusoRefreshToken = "REUSO_REFRESH_TOKEN_DETECTADO";
    public const string SenhaRedefinida = "SENHA_REDEFINIDA";
    public const string DocumentoLegalPublicado = "DOCUMENTO_LEGAL_PUBLICADO";
    public const string ContaExcluidaTitular = "CONTA_EXCLUIDA_TITULAR";
    public const string ChaveRotasDefinidaAdmin = "CHAVE_ROTAS_DEFINIDA_ADMIN";
    public const string ChaveRotasRemovidaAdmin = "CHAVE_ROTAS_REMOVIDA_ADMIN";
}

/// <summary>Parâmetro operacional configurável (adendo seção 24 / Apêndice A).</summary>
public class ParametroSistema
{
    private ParametroSistema() { }

    public ParametroSistema(string chave, string valor, string descricao)
    {
        Chave = chave;
        Valor = valor;
        Descricao = descricao;
    }

    public string Chave { get; private set; } = null!;
    public string Valor { get; private set; } = null!;
    public string Descricao { get; private set; } = null!;
    public DateTime? DataAtualizacao { get; private set; }
    public long? AtualizadoPorUsuarioId { get; private set; }

    public void Alterar(string valor, long administradorId, DateTime agoraUtc)
    {
        Valor = valor;
        AtualizadoPorUsuarioId = administradorId;
        DataAtualizacao = agoraUtc;
    }
}
