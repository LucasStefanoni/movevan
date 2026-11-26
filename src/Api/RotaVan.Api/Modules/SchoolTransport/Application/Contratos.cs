namespace RotaVan.Api.Modules.SchoolTransport.Application;

public sealed record EnderecoRequest(
    string? Cep,
    string? Logradouro,
    string? Numero,
    string? Complemento,
    string? Bairro,
    string? Cidade,
    string? Estado,
    string? Pais,
    string? Condominio,
    string? Bloco,
    string? Unidade,
    string? Referencia,
    decimal? Latitude,
    decimal? Longitude);

public sealed record EnderecoDto(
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
    decimal Longitude,
    DateTime DataAtualizacao);

/// <summary>O endereço é opcional na criação; pode ser cadastrado depois em POST /passageiros/{id}/endereco.</summary>
public sealed record CriarPassageiroRequest(string? NomeCompleto, DateOnly? DataNascimento, EnderecoRequest? Endereco);

public sealed record AtualizarPassageiroRequest(string? NomeCompleto, DateOnly? DataNascimento);

public sealed record PassageiroDto(
    long Id,
    string NomeCompleto,
    DateOnly DataNascimento,
    bool Ativo,
    DateTime DataCadastro,
    DateTime? DataAtualizacao,
    EnderecoDto? Endereco);

public sealed record SalvarVeiculoRequest(string? Modelo, string? Placa, short? Ano, string? Cor);

public sealed record VeiculoDto(long Id, string Modelo, string Placa, short Ano, string Cor, DateTime DataCadastro,
    DateTime? DataAtualizacao);
