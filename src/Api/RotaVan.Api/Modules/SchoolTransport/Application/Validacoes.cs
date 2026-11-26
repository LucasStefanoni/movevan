using RotaVan.Api.Modules.SchoolTransport.Domain;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.Api.Modules.SchoolTransport.Application;

/// <summary>Validação e normalização das entradas do módulo. Erros por campo viram ProblemDetails 400.</summary>
public static class ValidacoesSchoolTransport
{
    public const int IdadeMaximaExclusiva = 18;

    /// <summary>"Hoje" no fuso de operação do produto, para regras de idade.</summary>
    public static DateOnly HojeEmSaoPaulo(DateTime agoraUtc)
    {
        TimeZoneInfo fuso;
        try { fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"); }
        catch (TimeZoneNotFoundException) { fuso = TimeZoneInfo.FindSystemTimeZoneById("E. South America Standard Time"); }
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(agoraUtc, fuso));
    }

    public static void ValidarPassageiro(string? nome, DateOnly? nascimento, DateTime agoraUtc,
        Dictionary<string, string[]> erros, string prefixo = "")
    {
        var nomeLimpo = nome?.Trim() ?? "";
        if (nomeLimpo.Length is < 3 or > 150)
            erros[prefixo + "nomeCompleto"] = ["Nome deve ter entre 3 e 150 caracteres."];

        var hoje = HojeEmSaoPaulo(agoraUtc);
        if (nascimento is null)
            erros[prefixo + "dataNascimento"] = ["Data de nascimento obrigatória."];
        else if (nascimento > hoje)
            erros[prefixo + "dataNascimento"] = ["Data de nascimento não pode ser futura."];
        else if (nascimento <= hoje.AddYears(-IdadeMaximaExclusiva))
            erros[prefixo + "dataNascimento"] = ["O passageiro deve ser menor de 18 anos."];
    }

    /// <summary>Retorna os dados normalizados, ou null quando há erros (registrados em <paramref name="erros"/>).</summary>
    public static DadosEndereco? ValidarEndereco(EnderecoRequest? r, Dictionary<string, string[]> erros,
        string prefixo = "endereco.")
    {
        if (r is null)
        {
            erros[prefixo.TrimEnd('.')] = ["Endereço obrigatório."];
            return null;
        }

        var inicio = erros.Count;
        string? Obrigatorio(string? valor, string campo, int max)
        {
            var v = valor?.Trim();
            if (string.IsNullOrEmpty(v)) { erros[prefixo + campo] = ["Campo obrigatório."]; return null; }
            if (v.Length > max) { erros[prefixo + campo] = [$"Máximo de {max} caracteres."]; return null; }
            return v;
        }
        string? Opcional(string? valor, string campo, int max)
        {
            var v = valor?.Trim();
            if (string.IsNullOrEmpty(v)) return null;
            if (v.Length > max) erros[prefixo + campo] = [$"Máximo de {max} caracteres."];
            return v;
        }

        var cep = Cep.Normalizar(r.Cep);
        if (cep is null) erros[prefixo + "cep"] = ["CEP inválido. Informe 8 dígitos."];
        var uf = UnidadeFederativa.Normalizar(r.Estado);
        if (uf is null) erros[prefixo + "estado"] = ["UF inválida."];

        // MVP atende apenas o Brasil (CPF, CEP e UF são brasileiros).
        var pais = string.IsNullOrWhiteSpace(r.Pais) ? "BR" : r.Pais.Trim().ToUpperInvariant();
        if (pais != "BR") erros[prefixo + "pais"] = ["No MVP somente endereços no Brasil (BR) são aceitos."];

        var logradouro = Obrigatorio(r.Logradouro, "logradouro", 200);
        var numero = Obrigatorio(r.Numero, "numero", 20);
        var bairro = Obrigatorio(r.Bairro, "bairro", 100);
        var cidade = Obrigatorio(r.Cidade, "cidade", 100);
        var complemento = Opcional(r.Complemento, "complemento", 100);
        var condominio = Opcional(r.Condominio, "condominio", 100);
        var bloco = Opcional(r.Bloco, "bloco", 50);
        var unidade = Opcional(r.Unidade, "unidade", 50);
        var referencia = Opcional(r.Referencia, "referencia", 300);

        // O ponto de embarque vem do marcador no mapa; sem ele não há destino para o ETA (RN-16).
        if (r.Latitude is not { } lat || lat is < -90 or > 90)
            erros[prefixo + "latitude"] = ["Latitude obrigatória, entre -90 e 90. Marque o ponto de embarque no mapa."];
        if (r.Longitude is not { } lon || lon is < -180 or > 180)
            erros[prefixo + "longitude"] = ["Longitude obrigatória, entre -180 e 180. Marque o ponto de embarque no mapa."];
        if (r.Latitude == 0 && r.Longitude == 0)
            erros[prefixo + "latitude"] = ["Ponto de embarque não definido (0,0). Marque o local no mapa."];

        if (erros.Count > inicio) return null;

        return new DadosEndereco(cep!, logradouro!, numero!, complemento, bairro!, cidade!, uf!, pais, condominio,
            bloco, unidade, referencia, Math.Round(r.Latitude!.Value, 7), Math.Round(r.Longitude!.Value, 7));
    }

    public static (string Modelo, string Placa, short Ano, string Cor)? ValidarVeiculo(SalvarVeiculoRequest r,
        DateTime agoraUtc, Dictionary<string, string[]> erros)
    {
        var modelo = r.Modelo?.Trim() ?? "";
        if (modelo.Length is < 2 or > 100) erros["modelo"] = ["Modelo deve ter entre 2 e 100 caracteres."];

        var placa = Placa.Normalizar(r.Placa);
        if (placa is null) erros["placa"] = ["Placa inválida. Use o padrão ABC1234 ou Mercosul ABC1D23."];

        var anoMaximo = agoraUtc.Year + 1; // modelo do ano seguinte já é vendido
        if (r.Ano is not { } ano || ano < 1980 || ano > anoMaximo)
            erros["ano"] = [$"Ano deve estar entre 1980 e {anoMaximo}."];

        var cor = r.Cor?.Trim() ?? "";
        if (cor.Length is < 3 or > 30) erros["cor"] = ["Cor deve ter entre 3 e 30 caracteres."];

        return erros.Count > 0 ? null : (modelo, placa!, r.Ano!.Value, cor);
    }

    internal static EnderecoDto? ParaDto(Endereco? e) => e is null
        ? null
        : new EnderecoDto(e.Cep, e.Logradouro, e.Numero, e.Complemento, e.Bairro, e.Cidade, e.Estado, e.Pais,
            e.Condominio, e.Bloco, e.Unidade, e.Referencia, e.Latitude, e.Longitude, e.DataAtualizacao);

    internal static PassageiroDto ParaDto(Passageiro p) =>
        new(p.Id, p.NomeCompleto, p.DataNascimento, p.Ativo, p.DataCadastro, p.DataAtualizacao, ParaDto(p.Endereco));
}
