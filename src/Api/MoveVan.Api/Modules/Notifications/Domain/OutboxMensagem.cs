namespace MoveVan.Api.Modules.Notifications.Domain;

/// <summary>
/// Evento gravado na mesma transação da operação de negócio (adendo seção 22). O processador em segundo plano
/// o transforma em notificações por usuário, com retry, registro de falha e idempotência.
/// </summary>
public class OutboxMensagem
{
    public const int MaximoTentativas = 5;

    private OutboxMensagem() { }

    public OutboxMensagem(string tipo, string payload, string chaveIdempotencia, DateTime agoraUtc)
    {
        Id = Guid.NewGuid();
        Tipo = tipo;
        Payload = payload;
        ChaveIdempotencia = chaveIdempotencia;
        DataCriacao = agoraUtc;
    }

    public Guid Id { get; private set; }
    public string Tipo { get; private set; } = null!;
    public string Payload { get; private set; } = null!;
    public string ChaveIdempotencia { get; private set; } = null!;
    public DateTime DataCriacao { get; private set; }
    public DateTime? DataProcessamento { get; private set; }
    public int Tentativas { get; private set; }
    public string? UltimoErro { get; private set; }
    public DateTime? ProximaTentativaEm { get; private set; }
    /// <summary>Esgotou as tentativas: fica para análise (monitoramento), não é mais reprocessado sozinho.</summary>
    public DateTime? DataFalha { get; private set; }

    public void MarcarProcessada(DateTime agoraUtc) => DataProcessamento = agoraUtc;

    public void RegistrarFalha(string erro, DateTime agoraUtc)
    {
        Tentativas++;
        UltimoErro = erro.Length > 2000 ? erro[..2000] : erro;
        if (Tentativas >= MaximoTentativas) DataFalha = agoraUtc;
        else ProximaTentativaEm = agoraUtc.Add(Backoff(Tentativas));
    }

    /// <summary>Espera exponencial: 5 s, 10 s, 20 s, 40 s...</summary>
    public static TimeSpan Backoff(int tentativas) => TimeSpan.FromSeconds(5 * Math.Pow(2, tentativas - 1));
}

public static class TiposEvento
{
    public const string CadastroAprovado = "CadastroAprovado";
    public const string CadastroRejeitado = "CadastroRejeitado";
    public const string ContaSuspensa = "ContaSuspensa";
    public const string ContaReativada = "ContaReativada";
    public const string VinculoSolicitado = "VinculoSolicitado";
    public const string VinculoAprovado = "VinculoAprovado";
    public const string VinculoRejeitado = "VinculoRejeitado";
    public const string VinculoEncerrado = "VinculoEncerrado";
    public const string CompartilhamentoIniciado = "CompartilhamentoIniciado";
    public const string CompartilhamentoEncerrado = "CompartilhamentoEncerrado";
    public const string AcompanhamentoEncerrado = "AcompanhamentoEncerrado";
    public const string SolicitacaoTitularCriada = "SolicitacaoTitularCriada";
    public const string SolicitacaoTitularConcluida = "SolicitacaoTitularConcluida";
}

/// <summary>
/// Spec 5.6: PENDENTE, ENVIADA, FALHA. DESCARTADA foi acrescentado para alertas cuja sessão foi encerrada antes da
/// entrega (RN-14: sessão encerrada não recebe novos alertas) — ficam no histórico, mas não geram push.
/// </summary>
public enum StatusEnvioNotificacao
{
    PENDENTE,
    ENVIADA,
    FALHA,
    DESCARTADA
}

public static class TiposNotificacao
{
    public const string Cadastro = "CADASTRO";
    public const string Conta = "CONTA";
    public const string Vinculo = "VINCULO";
    public const string Compartilhamento = "COMPARTILHAMENTO";
    public const string Acompanhamento = "ACOMPANHAMENTO";
    public const string AlertaChegada = "ALERTA_CHEGADA";
    public const string EsperaProlongada = "ESPERA_PROLONGADA";
    public const string SolicitacaoTitular = "SOLICITACAO_TITULAR";

    /// <summary>Tipos que deixam de valer quando a sessão de acompanhamento termina.</summary>
    public static bool DependeDeSessaoAberta(string tipo) => tipo is AlertaChegada or EsperaProlongada;
}

/// <summary>RF-15 / RN-23: notificação privada por usuário, persistida (histórico) e entregue por push/SignalR.</summary>
public class Notificacao
{
    public const int MaximoTentativas = 5;

    private Notificacao() { }

    public Notificacao(long usuarioId, string tipo, string titulo, string mensagem, string chaveIdempotencia,
        DateTime agoraUtc, long? sessaoAcompanhamentoId = null, long? sessaoCompartilhamentoId = null)
    {
        UsuarioId = usuarioId;
        Tipo = tipo;
        Titulo = titulo;
        Mensagem = mensagem;
        ChaveIdempotencia = chaveIdempotencia;
        DataCriacao = agoraUtc;
        SessaoAcompanhamentoId = sessaoAcompanhamentoId;
        SessaoCompartilhamentoId = sessaoCompartilhamentoId;
        StatusEnvio = StatusEnvioNotificacao.PENDENTE;
    }

    public long Id { get; private set; }
    public long UsuarioId { get; private set; }
    public long? SessaoAcompanhamentoId { get; private set; }
    public long? SessaoCompartilhamentoId { get; private set; }
    public string Tipo { get; private set; } = null!;
    public string Titulo { get; private set; } = null!;
    public string Mensagem { get; private set; } = null!;
    public string ChaveIdempotencia { get; private set; } = null!;
    public DateTime DataCriacao { get; private set; }
    public DateTime? DataEnvio { get; private set; }
    public DateTime? DataLeitura { get; private set; }
    public StatusEnvioNotificacao StatusEnvio { get; private set; }
    public int Tentativas { get; private set; }
    public DateTime? ProximaTentativaEm { get; private set; }
    public string? Erro { get; private set; }

    public void MarcarEnviada(DateTime agoraUtc)
    {
        StatusEnvio = StatusEnvioNotificacao.ENVIADA;
        DataEnvio = agoraUtc;
        Erro = null;
    }

    public void Descartar(string motivo)
    {
        StatusEnvio = StatusEnvioNotificacao.DESCARTADA;
        Erro = motivo;
    }

    public void RegistrarFalha(string erro, DateTime agoraUtc)
    {
        Tentativas++;
        Erro = erro.Length > 1000 ? erro[..1000] : erro;
        if (Tentativas >= MaximoTentativas) StatusEnvio = StatusEnvioNotificacao.FALHA;
        else ProximaTentativaEm = agoraUtc.Add(OutboxMensagem.Backoff(Tentativas));
    }

    public void MarcarLida(DateTime agoraUtc) => DataLeitura ??= agoraUtc;
}

public enum PlataformaDispositivo
{
    ANDROID,
    IOS
}

/// <summary>Token FCM de um aparelho. Um token pertence a um único usuário por vez.</summary>
public class DispositivoUsuario
{
    private DispositivoUsuario() { }

    public DispositivoUsuario(long usuarioId, string tokenFcm, PlataformaDispositivo plataforma, DateTime agoraUtc)
    {
        UsuarioId = usuarioId;
        TokenFcm = tokenFcm;
        Plataforma = plataforma;
        DataRegistro = agoraUtc;
        DataUltimaAtualizacao = agoraUtc;
        Ativo = true;
    }

    public long Id { get; private set; }
    public long UsuarioId { get; private set; }
    public string TokenFcm { get; private set; } = null!;
    public PlataformaDispositivo Plataforma { get; private set; }
    public DateTime DataRegistro { get; private set; }
    public DateTime DataUltimaAtualizacao { get; private set; }
    public bool Ativo { get; private set; }

    /// <summary>Mesmo aparelho logado por outra conta: o token passa para o novo usuário.</summary>
    public void Reatribuir(long usuarioId, PlataformaDispositivo plataforma, DateTime agoraUtc)
    {
        UsuarioId = usuarioId;
        Plataforma = plataforma;
        Ativo = true;
        DataUltimaAtualizacao = agoraUtc;
    }

    public void Desativar(DateTime agoraUtc)
    {
        Ativo = false;
        DataUltimaAtualizacao = agoraUtc;
    }
}
