namespace RotaVan.Api.Modules.SchoolTransport.Domain;

/// <summary>RF-08/RN-08: um veículo por motorista no MVP. Campos aprovados: modelo, placa, ano e cor.</summary>
public class Veiculo
{
    private Veiculo() { }

    public Veiculo(long motoristaId, string modelo, string placa, short ano, string cor, DateTime agoraUtc)
    {
        MotoristaId = motoristaId;
        DataCadastro = agoraUtc;
        Preencher(modelo, placa, ano, cor);
    }

    public long Id { get; private set; }
    public long MotoristaId { get; private set; }
    public string Modelo { get; private set; } = null!;
    /// <summary>Normalizada: 7 caracteres, maiúsculas, sem hífen (padrão antigo ou Mercosul).</summary>
    public string Placa { get; private set; } = null!;
    public short Ano { get; private set; }
    public string Cor { get; private set; } = null!;
    public DateTime DataCadastro { get; private set; }
    public DateTime? DataAtualizacao { get; private set; }

    public void Atualizar(string modelo, string placa, short ano, string cor, DateTime agoraUtc)
    {
        Preencher(modelo, placa, ano, cor);
        DataAtualizacao = agoraUtc;
    }

    private void Preencher(string modelo, string placa, short ano, string cor)
    {
        Modelo = modelo.Trim();
        Placa = placa;
        Ano = ano;
        Cor = cor.Trim();
    }
}
