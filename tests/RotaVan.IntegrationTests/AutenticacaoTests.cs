using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RotaVan.Api.Modules.Identity.Application;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.IntegrationTests.Infra;

namespace RotaVan.IntegrationTests;

[Collection(ApiCollection.Nome)]
public class AutenticacaoTests(ApiFactory api)
{
    [Fact]
    public async Task RF01_RF02_cadastro_nasce_pendente_e_me_mostra_status()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var tokens = await api.LoginAsync(conta.Email, conta.Senha);

        Assert.Equal(StatusCadastro.PENDENTE, tokens.StatusCadastro);
        var perfil = await api.ClienteAutenticado(tokens.AccessToken).GetFromJsonAsync<PerfilDto>("/api/v1/me", ApiFactory.Json);
        Assert.Equal(conta.Id, perfil!.Id);
        Assert.Equal(StatusCadastro.PENDENTE, perfil.StatusCadastro);
        Assert.Null(perfil.CodigoMotorista);

        var aceites = await api.ComBancoAsync(db => db.AceitesDocumento.CountAsync(a => a.UsuarioId == conta.Id));
        Assert.Equal(2, aceites);
    }

    [Fact]
    public async Task Cadastro_de_motorista_cria_registro_de_motorista_sem_codigo()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.MOTORISTA);
        var motorista = await api.ComBancoAsync(db => db.Motoristas.SingleAsync(m => m.UsuarioId == conta.Id));
        Assert.Null(motorista.DataLiberacao);
    }

    [Fact]
    public async Task Cadastro_publico_de_administrador_e_proibido()
    {
        var resposta = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new
        {
            tipoUsuario = "ADMINISTRADOR",
            nomeCompleto = "Invasor",
            email = $"x{Guid.NewGuid():N}@rotavan.test",
            cpf = GeradorCpf.Novo(),
            telefone = "11987654321",
            senha = "Senha12345",
            documentosAceitos = await api.DocumentosVigentesAsync()
        }, ApiFactory.Json);

        await ApiFactory.Garantir(resposta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Cadastro_duplicado_por_email_ou_cpf_retorna_409()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var resposta = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new
        {
            tipoUsuario = "RESPONSAVEL",
            nomeCompleto = "Outra pessoa",
            email = conta.Email.ToUpperInvariant(),
            cpf = GeradorCpf.Novo(),
            telefone = "11987654321",
            senha = "Senha12345",
            documentosAceitos = await api.DocumentosVigentesAsync()
        }, ApiFactory.Json);

        await ApiFactory.Garantir(resposta, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Cadastro_sem_aceitar_documentos_vigentes_e_rejeitado()
    {
        var resposta = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new
        {
            tipoUsuario = "RESPONSAVEL",
            nomeCompleto = "Sem aceite",
            email = $"x{Guid.NewGuid():N}@rotavan.test",
            cpf = GeradorCpf.Novo(),
            telefone = "11987654321",
            senha = "Senha12345",
            documentosAceitos = Array.Empty<long>()
        }, ApiFactory.Json);

        await ApiFactory.Garantir(resposta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Dados_invalidos_retornam_ProblemDetails_com_erros_por_campo_e_correlationId()
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Add("X-Correlation-Id", "teste-123");
        var resposta = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            tipoUsuario = "RESPONSAVEL",
            nomeCompleto = "A",
            email = "invalido",
            cpf = "123",
            senha = "curta"
        }, ApiFactory.Json);

        await ApiFactory.Garantir(resposta, HttpStatusCode.BadRequest);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
        Assert.Equal("teste-123", resposta.Headers.GetValues("X-Correlation-Id").Single());

        var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync()).RootElement;
        var erros = corpo.GetProperty("errors");
        foreach (var campo in new[] { "nomeCompleto", "email", "cpf", "senha" })
            Assert.True(erros.TryGetProperty(campo, out _), $"Erro esperado para {campo}");
        Assert.Equal("teste-123", corpo.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Login_com_senha_errada_ou_email_inexistente_retorna_401_generico()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var client = api.CreateClient();

        var senhaErrada = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = conta.Email, senha = "Errada123" });
        var inexistente = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "ninguem@rotavan.test", senha = "Errada123" });

        Assert.Equal(HttpStatusCode.Unauthorized, senhaErrada.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, inexistente.StatusCode);
    }

    [Fact]
    public async Task Requisicao_sem_token_retorna_401()
    {
        var resposta = await api.CreateClient().GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Refresh_rotaciona_e_reuso_do_token_antigo_revoga_todas_as_sessoes()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var login = await api.LoginAsync(conta.Email, conta.Senha);
        var client = api.CreateClient();

        var rotacao = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = login.RefreshToken });
        await ApiFactory.Garantir(rotacao, HttpStatusCode.OK);
        var novos = (await rotacao.Content.ReadFromJsonAsync<TokensResponse>(ApiFactory.Json))!;
        Assert.NotEqual(login.RefreshToken, novos.RefreshToken);

        // O access token da sessão rotacionada deixa de valer; o novo funciona.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await api.ClienteAutenticado(login.AccessToken).GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await api.ClienteAutenticado(novos.AccessToken).GetAsync("/api/v1/me")).StatusCode);

        // Reapresentar o refresh antigo = possível roubo: tudo é revogado.
        var reuso = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = login.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, reuso.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = novos.RefreshToken })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await api.ClienteAutenticado(novos.AccessToken).GetAsync("/api/v1/me")).StatusCode);

        var auditado = await api.ComBancoAsync(db =>
            db.Auditorias.AnyAsync(a => a.UsuarioId == conta.Id && a.Acao == "REUSO_REFRESH_TOKEN_DETECTADO"));
        Assert.True(auditado);
    }

    [Fact]
    public async Task Refresh_simultaneo_com_o_mesmo_token_so_gera_uma_sessao_valida()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var login = await api.LoginAsync(conta.Email, conta.Senha);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            api.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = login.RefreshToken })));

        var sucessos = respostas.Count(r => r.StatusCode == HttpStatusCode.OK);
        Assert.True(sucessos <= 1, $"Mais de uma rotação aceita: {sucessos}");
        Assert.All(respostas, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized }));
    }

    [Fact]
    public async Task Logout_invalida_o_access_token_imediatamente()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var login = await api.LoginAsync(conta.Email, conta.Senha);
        var client = api.ClienteAutenticado(login.AccessToken);

        await ApiFactory.Garantir(await client.PostAsync("/api/v1/auth/logout", null), HttpStatusCode.NoContent);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await api.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = login.RefreshToken })).StatusCode);
    }

    [Fact]
    public async Task RF17_recuperacao_de_senha_com_token_de_uso_unico()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var loginAntigo = await api.LoginAsync(conta.Email, conta.Senha);
        var client = api.CreateClient();

        // Primeiro token é invalidado quando um segundo é emitido.
        await ApiFactory.Garantir(await client.PostAsJsonAsync("/api/v1/auth/password/forgot", new { email = conta.Email }),
            HttpStatusCode.Accepted);
        var primeiro = api.Emails.UltimoTokenRecuperacao(conta.Email);
        await client.PostAsJsonAsync("/api/v1/auth/password/forgot", new { email = conta.Email });
        var segundo = api.Emails.UltimoTokenRecuperacao(conta.Email);
        Assert.NotEqual(primeiro, segundo);

        await ApiFactory.Garantir(await client.PostAsJsonAsync("/api/v1/auth/password/reset",
            new { token = primeiro, novaSenha = "NovaSenha123" }), HttpStatusCode.BadRequest);

        await ApiFactory.Garantir(await client.PostAsJsonAsync("/api/v1/auth/password/reset",
            new { token = segundo, novaSenha = "NovaSenha123" }), HttpStatusCode.NoContent);

        // Uso único.
        await ApiFactory.Garantir(await client.PostAsJsonAsync("/api/v1/auth/password/reset",
            new { token = segundo, novaSenha = "OutraSenha123" }), HttpStatusCode.BadRequest);

        // Sessões anteriores revogadas; nova senha funciona; antiga não.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await api.ClienteAutenticado(loginAntigo.AccessToken).GetAsync("/api/v1/me")).StatusCode);
        await api.LoginAsync(conta.Email, "NovaSenha123");
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/auth/login", new { email = conta.Email, senha = conta.Senha })).StatusCode);
    }

    [Fact]
    public async Task Recuperacao_para_email_inexistente_responde_igual_e_nao_envia_nada()
    {
        var email = $"ninguem.{Guid.NewGuid():N}@rotavan.test";
        var resposta = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/password/forgot", new { email });

        Assert.Equal(HttpStatusCode.Accepted, resposta.StatusCode);
        Assert.Empty(api.Emails.Para(email));
    }

    [Fact]
    public async Task Me_permite_atualizar_somente_o_nome()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var client = api.ClienteAutenticado((await api.LoginAsync(conta.Email, conta.Senha)).AccessToken);

        var resposta = await client.PatchAsJsonAsync("/api/v1/me", new { nomeCompleto = "Nome Atualizado" });
        await ApiFactory.Garantir(resposta, HttpStatusCode.OK);
        var perfil = await resposta.Content.ReadFromJsonAsync<PerfilDto>(ApiFactory.Json);
        Assert.Equal("Nome Atualizado", perfil!.NomeCompleto);
        Assert.Equal(conta.Email, perfil.Email);
    }
}
