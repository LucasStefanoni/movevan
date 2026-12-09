using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.Api.Modules.SchoolTransport.Application;
using MoveVan.IntegrationTests.Infra;

namespace MoveVan.IntegrationTests;

[Collection(ApiCollection.Nome)]
public class CadastrosTests(ApiFactory api)
{
    private static object Endereco(string cep = "01310-100", decimal lat = -23.5613500m, decimal lon = -46.6563400m) => new
    {
        cep,
        logradouro = "Avenida Paulista",
        numero = "1000",
        bairro = "Bela Vista",
        cidade = "São Paulo",
        estado = "sp",
        condominio = "Edifício Central",
        bloco = "B",
        unidade = "52",
        referencia = "Portaria da Rua Pamplona",
        latitude = lat,
        longitude = lon
    };

    private static object NovoPassageiro(string nome = "Ana Souza", object? endereco = null) => new
    {
        nomeCompleto = nome,
        dataNascimento = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-8)),
        endereco
    };

    private static async Task<PassageiroDto> CriarAsync(HttpClient cliente, object corpo)
    {
        var resposta = await cliente.PostAsJsonAsync("/api/v1/passageiros", corpo, ApiFactory.Json);
        await ApiFactory.Garantir(resposta, HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<PassageiroDto>(ApiFactory.Json))!;
    }

    // ---------------------------------------------------------------- autorização por perfil

    [Fact]
    public async Task RN01_responsavel_pendente_nao_acessa_passageiros()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var cliente = api.ClienteAutenticado((await api.LoginAsync(conta.Email, conta.Senha)).AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync("/api/v1/passageiros")).StatusCode);
    }

    [Fact]
    public async Task Cada_perfil_so_acessa_os_proprios_recursos()
    {
        var motorista = await api.ClienteAprovadoAsync(TipoUsuario.MOTORISTA);
        var responsavel = await api.ClienteAprovadoAsync(TipoUsuario.RESPONSAVEL);
        var admin = await api.ClienteAdminAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await motorista.GetAsync("/api/v1/passageiros")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1/passageiros")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await responsavel.GetAsync("/api/v1/motorista/veiculo")).StatusCode);
    }

    // ---------------------------------------------------------------- passageiros (RF-05)

    [Fact]
    public async Task RF05_responsavel_cadastra_varios_passageiros_com_e_sem_endereco()
    {
        var cliente = await api.ClienteAprovadoAsync(TipoUsuario.RESPONSAVEL);

        var resposta = await cliente.PostAsJsonAsync("/api/v1/passageiros", NovoPassageiro("Ana Souza", Endereco()), ApiFactory.Json);
        await ApiFactory.Garantir(resposta, HttpStatusCode.Created);
        Assert.NotNull(resposta.Headers.Location);
        var ana = (await resposta.Content.ReadFromJsonAsync<PassageiroDto>(ApiFactory.Json))!;
        var bruno = await CriarAsync(cliente, NovoPassageiro("Bruno Souza"));

        Assert.Equal("01310100", ana.Endereco!.Cep);
        Assert.Equal("SP", ana.Endereco.Estado);
        Assert.Equal("BR", ana.Endereco.Pais);
        Assert.Equal(-23.5613500m, ana.Endereco.Latitude);
        Assert.Null(bruno.Endereco);

        var lista = await cliente.GetFromJsonAsync<List<PassageiroDto>>("/api/v1/passageiros", ApiFactory.Json);
        Assert.Equal(["Ana Souza", "Bruno Souza"], lista!.Select(p => p.NomeCompleto));
    }

    [Fact]
    public async Task Responsavel_nao_ve_nem_altera_passageiro_de_outro_responsavel()
    {
        var dono = await api.ClienteAprovadoAsync(TipoUsuario.RESPONSAVEL);
        var outro = await api.ClienteAprovadoAsync(TipoUsuario.RESPONSAVEL);
        var passageiro = await CriarAsync(dono, NovoPassageiro(endereco: Endereco()));
        var url = $"/api/v1/passageiros/{passageiro.Id}";

        Assert.Equal(HttpStatusCode.NotFound, (await outro.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outro.GetAsync(url + "/endereco")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await outro.PutAsJsonAsync(url, new { nomeCompleto = "Invasor", dataNascimento = "2018-01-01" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outro.PutAsJsonAsync(url + "/endereco", Endereco())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outro.PatchAsync(url + "/desativar", null)).StatusCode);
        Assert.Empty((await outro.GetFromJsonAsync<List<PassageiroDto>>("/api/v1/passageiros", ApiFactory.Json))!);

        // O dono continua vendo o dado original.
        var original = await dono.GetFromJsonAsync<PassageiroDto>(url, ApiFactory.Json);
        Assert.Equal("Ana Souza", original!.NomeCompleto);
        Assert.True(original.Ativo);
    }

    [Theory]
    [InlineData(1, "futura")]
    [InlineData(-18, "menor de 18")]
    [InlineData(-30, "menor de 18")]
    public async Task Data_de_nascimento_deve_ser_de_menor_e_nao_futura(int anos, string trechoErro)
    {
        var cliente = await api.ClienteAprovadoAsync(TipoUsuario.RESPONSAVEL);
        var resposta = await cliente.PostAsJsonAsync("/api/v1/passageiros", new
        {
            nomeCompleto = "Teste Idade",
            // Mesmo "hoje" do servidor (São Paulo); em UTC a data vira 3h antes e o teste falhava entre 21h e 0h.
            dataNascimento = ValidacoesSchoolTransport.HojeEmSaoPaulo(DateTime.UtcNow).AddYears(anos).AddDays(anos > 0 ? 1 : 0)
        }, ApiFactory.Json);

        await ApiFactory.Garantir(resposta, HttpStatusCode.BadRequest);
        Assert.Contains(trechoErro, await resposta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Passageiro_inativo_sai_da_lista_e_nao_aceita_alteracoes_ate_reativar()
    {
        var cliente = await api.ClienteAprovadoAsync(TipoUsuario.RESPONSAVEL);
        var passageiro = await CriarAsync(cliente, NovoPassageiro());
        var url = $"/api/v1/passageiros/{passageiro.Id}";

        await ApiFactory.Garantir(await cliente.PatchAsync(url + "/desativar", null), HttpStatusCode.OK);
        await ApiFactory.Garantir(await cliente.PatchAsync(url + "/desativar", null), HttpStatusCode.Conflict);

        Assert.Empty((await cliente.GetFromJsonAsync<List<PassageiroDto>>("/api/v1/passageiros", ApiFactory.Json))!);
        Assert.Single((await cliente.GetFromJsonAsync<List<PassageiroDto>>("/api/v1/passageiros?incluirInativos=true", ApiFactory.Json))!);

        await ApiFactory.Garantir(await cliente.PutAsJsonAsync(url,
            new { nomeCompleto = "Novo Nome", dataNascimento = passageiro.DataNascimento }, ApiFactory.Json), HttpStatusCode.Conflict);
        await ApiFactory.Garantir(await cliente.PostAsJsonAsync(url + "/endereco", Endereco()), HttpStatusCode.Conflict);

        await ApiFactory.Garantir(await cliente.PatchAsync(url + "/ativar", null), HttpStatusCode.OK);
        var atualizado = await cliente.PutAsJsonAsync(url,
            new { nomeCompleto = "Novo Nome", dataNascimento = passageiro.DataNascimento }, ApiFactory.Json);
        await ApiFactory.Garantir(atualizado, HttpStatusCode.OK);
        Assert.Equal("Novo Nome", (await atualizado.Content.ReadFromJsonAsync<PassageiroDto>(ApiFactory.Json))!.NomeCompleto);
    }

    // ---------------------------------------------------------------- endereço (RF-06 / RF-07)

    [Fact]
    public async Task RF06_um_endereco_por_passageiro_com_post_para_criar_e_put_para_alterar()
    {
        var cliente = await api.ClienteAprovadoAsync(TipoUsuario.RESPONSAVEL);
        var passageiro = await CriarAsync(cliente, NovoPassageiro());
        var url = $"/api/v1/passageiros/{passageiro.Id}/endereco";

        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PutAsJsonAsync(url, Endereco())).StatusCode);

        await ApiFactory.Garantir(await cliente.PostAsJsonAsync(url, Endereco()), HttpStatusCode.Created);
        await ApiFactory.Garantir(await cliente.PostAsJsonAsync(url, Endereco()), HttpStatusCode.Conflict);

        // RF-07: o responsável arrasta o marcador para a portaria; o ponto muda.
        var alterado = await cliente.PutAsJsonAsync(url, Endereco("04538-133", -23.5868000m, -46.6833000m));
        await ApiFactory.Garantir(alterado, HttpStatusCode.OK);
        var endereco = (await alterado.Content.ReadFromJsonAsync<EnderecoDto>(ApiFactory.Json))!;
        Assert.Equal("04538133", endereco.Cep);
        Assert.Equal(-23.5868000m, endereco.Latitude);
        Assert.Equal("Portaria da Rua Pamplona", endereco.Referencia);
    }

    [Fact]
    public async Task Endereco_invalido_retorna_erros_por_campo()
    {
        var cliente = await api.ClienteAprovadoAsync(TipoUsuario.RESPONSAVEL);
        var passageiro = await CriarAsync(cliente, NovoPassageiro());

        var resposta = await cliente.PostAsJsonAsync($"/api/v1/passageiros/{passageiro.Id}/endereco", new
        {
            cep = "123",
            logradouro = "",
            numero = "10",
            bairro = "Centro",
            cidade = "Cidade",
            estado = "XX",
            pais = "US",
            latitude = 0m,
            longitude = 0m
        });

        await ApiFactory.Garantir(resposta, HttpStatusCode.BadRequest);
        var erros = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
        foreach (var campo in new[] { "cep", "logradouro", "estado", "pais", "latitude" })
            Assert.True(erros.TryGetProperty(campo, out _), $"Erro esperado para {campo}");
    }

    [Fact]
    public async Task Ponto_de_embarque_e_obrigatorio()
    {
        var cliente = await api.ClienteAprovadoAsync(TipoUsuario.RESPONSAVEL);
        var resposta = await cliente.PostAsJsonAsync("/api/v1/passageiros", NovoPassageiro(endereco: new
        {
            cep = "01310100", logradouro = "Av. Paulista", numero = "S/N", bairro = "Bela Vista",
            cidade = "São Paulo", estado = "SP"
        }), ApiFactory.Json);

        await ApiFactory.Garantir(resposta, HttpStatusCode.BadRequest);
        var corpo = await resposta.Content.ReadAsStringAsync();
        Assert.Contains("endereco.latitude", corpo);
        Assert.Contains("endereco.longitude", corpo);
    }

    // ---------------------------------------------------------------- veículo (RF-08)

    [Fact]
    public async Task RF08_motorista_cadastra_e_edita_o_unico_veiculo()
    {
        var motorista = await api.ClienteAprovadoAsync(TipoUsuario.MOTORISTA);
        Assert.Equal(HttpStatusCode.NotFound, (await motorista.GetAsync("/api/v1/motorista/veiculo")).StatusCode);

        var placa = PlacaAleatoria();
        var criado = await motorista.PutAsJsonAsync("/api/v1/motorista/veiculo",
            new { modelo = "Sprinter 416", placa = placa.ToLowerInvariant().Insert(3, "-"), ano = 2022, cor = "Branca" });
        await ApiFactory.Garantir(criado, HttpStatusCode.Created);
        var veiculo = (await criado.Content.ReadFromJsonAsync<VeiculoDto>(ApiFactory.Json))!;
        Assert.Equal(placa, veiculo.Placa);

        var editado = await motorista.PutAsJsonAsync("/api/v1/motorista/veiculo",
            new { modelo = "Sprinter 416 CDI", placa, ano = 2022, cor = "Amarela" });
        await ApiFactory.Garantir(editado, HttpStatusCode.OK);
        var atual = (await editado.Content.ReadFromJsonAsync<VeiculoDto>(ApiFactory.Json))!;
        Assert.Equal(veiculo.Id, atual.Id);
        Assert.Equal("Amarela", atual.Cor);
        Assert.NotNull(atual.DataAtualizacao);
    }

    [Fact]
    public async Task Placa_nao_pode_se_repetir_entre_motoristas()
    {
        var placa = PlacaAleatoria();
        var primeiro = await api.ClienteAprovadoAsync(TipoUsuario.MOTORISTA);
        var segundo = await api.ClienteAprovadoAsync(TipoUsuario.MOTORISTA);
        var corpo = new { modelo = "Van", placa, ano = 2020, cor = "Prata" };

        await ApiFactory.Garantir(await primeiro.PutAsJsonAsync("/api/v1/motorista/veiculo", corpo), HttpStatusCode.Created);
        await ApiFactory.Garantir(await segundo.PutAsJsonAsync("/api/v1/motorista/veiculo", corpo), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Motorista_pendente_nao_cadastra_veiculo()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.MOTORISTA);
        var cliente = api.ClienteAutenticado((await api.LoginAsync(conta.Email, conta.Senha)).AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await cliente.PutAsJsonAsync("/api/v1/motorista/veiculo",
            new { modelo = "Van", placa = PlacaAleatoria(), ano = 2020, cor = "Prata" })).StatusCode);
    }

    [Fact]
    public async Task Veiculo_invalido_retorna_erros_por_campo()
    {
        var motorista = await api.ClienteAprovadoAsync(TipoUsuario.MOTORISTA);
        var resposta = await motorista.PutAsJsonAsync("/api/v1/motorista/veiculo",
            new { modelo = "", placa = "AB12345", ano = 1970, cor = "" });

        await ApiFactory.Garantir(resposta, HttpStatusCode.BadRequest);
        var erros = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
        foreach (var campo in new[] { "modelo", "placa", "ano", "cor" })
            Assert.True(erros.TryGetProperty(campo, out _), $"Erro esperado para {campo}");
    }

    private static string PlacaAleatoria()
    {
        const string letras = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        char L() => letras[Random.Shared.Next(letras.Length)];
        char D() => (char)('0' + Random.Shared.Next(10));
        return $"{L()}{L()}{L()}{D()}{L()}{D()}{D()}";
    }
}
