namespace MoveVan.Api.Modules.EtaRouting.Domain;

/// <summary>
/// Chave da Google Maps Platform (Routes API) do próprio motorista: o custo da previsão de chegada da van dele
/// fica na conta Google dele (docs/decisoes.md, 2026-12-08). Só a forma cifrada é gravada; a chave nunca volta
/// para nenhum cliente — a API expõe apenas os 4 últimos caracteres para identificação.
/// </summary>
public class ChaveRotasMotorista
{
    private ChaveRotasMotorista() { }

    public ChaveRotasMotorista(long motoristaId, string chaveCifrada, string final, DateTime agoraUtc)
    {
        MotoristaId = motoristaId;
        DataCadastro = agoraUtc;
        Definir(chaveCifrada, final);
    }

    public long Id { get; private set; }
    public long MotoristaId { get; private set; }
    public string ChaveCifrada { get; private set; } = null!;
    /// <summary>Últimos 4 caracteres da chave, para o motorista reconhecer qual está cadastrada.</summary>
    public string Final { get; private set; } = null!;
    public DateTime DataCadastro { get; private set; }
    public DateTime? DataAtualizacao { get; private set; }

    public void Substituir(string chaveCifrada, string final, DateTime agoraUtc)
    {
        Definir(chaveCifrada, final);
        DataAtualizacao = agoraUtc;
    }

    private void Definir(string chaveCifrada, string final)
    {
        if (string.IsNullOrWhiteSpace(chaveCifrada)) throw new ArgumentException("Chave cifrada obrigatória.", nameof(chaveCifrada));
        if (final is not { Length: 4 }) throw new ArgumentException("Final deve ter 4 caracteres.", nameof(final));
        ChaveCifrada = chaveCifrada;
        Final = final;
    }
}
