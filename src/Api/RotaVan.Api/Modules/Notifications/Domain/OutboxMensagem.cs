namespace RotaVan.Api.Modules.Notifications.Domain;

/// <summary>
/// Evento gravado na mesma transação da operação de negócio (adendo seção 22).
/// O processamento em segundo plano (FCM/SignalR, retry, idempotência) entra na Fase 6.
/// </summary>
public class OutboxMensagem
{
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
}
