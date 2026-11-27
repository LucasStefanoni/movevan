namespace MoveVan.Api.Modules.SchoolTransport.Domain;

/// <summary>
/// RN-02/RN-03: passageiro é registro de dados (não tem login) e pertence a um único responsável.
/// </summary>
public class Passageiro
{
    private Passageiro() { }

    public Passageiro(long responsavelUsuarioId, string nomeCompleto, DateOnly dataNascimento, DateTime agoraUtc)
    {
        ResponsavelUsuarioId = responsavelUsuarioId;
        NomeCompleto = nomeCompleto.Trim();
        DataNascimento = dataNascimento;
        Ativo = true;
        DataCadastro = agoraUtc;
    }

    public long Id { get; private set; }
    public long ResponsavelUsuarioId { get; private set; }
    public string NomeCompleto { get; private set; } = null!;
    public DateOnly DataNascimento { get; private set; }
    public bool Ativo { get; private set; }
    public DateTime DataCadastro { get; private set; }
    public DateTime? DataAtualizacao { get; private set; }
    public Endereco? Endereco { get; private set; }

    public void Atualizar(string nomeCompleto, DateOnly dataNascimento, DateTime agoraUtc)
    {
        GarantirAtivo();
        NomeCompleto = nomeCompleto.Trim();
        DataNascimento = dataNascimento;
        DataAtualizacao = agoraUtc;
    }

    public void DefinirEndereco(DadosEndereco dados, DateTime agoraUtc)
    {
        GarantirAtivo();
        if (Endereco is null) Endereco = new Endereco(dados, agoraUtc);
        else Endereco.Atualizar(dados, agoraUtc);
        DataAtualizacao = agoraUtc;
    }

    public void Ativar(DateTime agoraUtc)
    {
        if (Ativo) throw new InvalidOperationException("Passageiro já está ativo.");
        Ativo = true;
        DataAtualizacao = agoraUtc;
    }

    public void Desativar(DateTime agoraUtc)
    {
        if (!Ativo) throw new InvalidOperationException("Passageiro já está inativo.");
        Ativo = false;
        DataAtualizacao = agoraUtc;
    }

    private void GarantirAtivo()
    {
        if (!Ativo) throw new InvalidOperationException("Passageiro inativo. Reative antes de alterar os dados.");
    }
}

/// <summary>Dados já validados e normalizados de um endereço/ponto de embarque.</summary>
public sealed record DadosEndereco(
    string Cep,
    string Logradouro,
    string Numero,
    string? Complemento,
    string Bairro,
    string Cidade,
    string Estado,
    string Pais,
    string? Condominio,
    string? Bloco,
    string? Unidade,
    string? Referencia,
    decimal Latitude,
    decimal Longitude);

/// <summary>
/// RF-06/RF-07: um endereço por passageiro. Latitude/longitude são o ponto exato de embarque
/// (ex.: portaria do condomínio) e serão o destino do ETA (RN-16).
/// </summary>
public class Endereco
{
    private Endereco() { }

    internal Endereco(DadosEndereco dados, DateTime agoraUtc) => Atualizar(dados, agoraUtc);

    public long Id { get; private set; }
    public long PassageiroId { get; private set; }
    public string Cep { get; private set; } = null!;
    public string Logradouro { get; private set; } = null!;
    public string Numero { get; private set; } = null!;
    public string? Complemento { get; private set; }
    public string Bairro { get; private set; } = null!;
    public string Cidade { get; private set; } = null!;
    public string Estado { get; private set; } = null!;
    public string Pais { get; private set; } = null!;
    public string? Condominio { get; private set; }
    public string? Bloco { get; private set; }
    public string? Unidade { get; private set; }
    public string? Referencia { get; private set; }
    public decimal Latitude { get; private set; }
    public decimal Longitude { get; private set; }
    public DateTime DataAtualizacao { get; private set; }

    internal void Atualizar(DadosEndereco d, DateTime agoraUtc)
    {
        Cep = d.Cep;
        Logradouro = d.Logradouro;
        Numero = d.Numero;
        Complemento = d.Complemento;
        Bairro = d.Bairro;
        Cidade = d.Cidade;
        Estado = d.Estado;
        Pais = d.Pais;
        Condominio = d.Condominio;
        Bloco = d.Bloco;
        Unidade = d.Unidade;
        Referencia = d.Referencia;
        Latitude = d.Latitude;
        Longitude = d.Longitude;
        DataAtualizacao = agoraUtc;
    }
}
