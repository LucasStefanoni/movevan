using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Modules.Administration.Application;
using MoveVan.Api.Modules.Identity.Application;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.IntegrationTests.Infra;

namespace MoveVan.IntegrationTests;

[Collection(ApiCollection.Nome)]
public class SituacaoContaTests(ApiFactory api)
{
    [Fact]
    public async Task Cadastro_sem_celular_valido_e_rejeitado()
    {
        var resposta = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new
        {
            tipoUsuario = "RESPONSAVEL",
            nomeCompleto = "Sem telefone",
            email = $"x{Guid.NewGuid():N}@movevan.test",
            cpf = GeradorCpf.Novo(),
            telefone = "1133334444",
            senha = "Senha12345",
            documentosAceitos = await api.DocumentosVigentesAsync()
        }, ApiFactory.Json);

        await ApiFactory.Garantir(resposta, HttpStatusCode.BadRequest);
        Assert.Contains("telefone", await resposta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Telefone_aparece_normalizado_no_perfil_e_para_o_administrador()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var cliente = api.ClienteAutenticado((await api.LoginAsync(conta.Email, conta.Senha)).AccessToken);
        Assert.Equal("11987654321", (await cliente.GetFromJsonAsync<PerfilDto>("/api/v1/me", ApiFactory.Json))!.Telefone);

        var atualizado = await (await cliente.PatchAsJsonAsync("/api/v1/me", new { telefone = "(21) 99999-0000" }))
            .Content.ReadFromJsonAsync<PerfilDto>(ApiFactory.Json);
        Assert.Equal("21999990000", atualizado!.Telefone);

        var admin = await api.ClienteAdminAsync();
        var detalhe = await admin.GetFromJsonAsync<CadastroDetalheDto>($"/api/v1/admin/usuarios/{conta.Id}", ApiFactory.Json);
        Assert.Equal("21999990000", detalhe!.Telefone);
    }

    [Fact]
    public async Task Cadastro_rejeitado_corrige_dados_e_volta_para_a_fila()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.MOTORISTA);
        var admin = await api.ClienteAdminAsync();
        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/rejeitar",
            new { motivo = "CPF não confere com o nome." }), HttpStatusCode.OK);

        var cliente = api.ClienteAutenticado((await api.LoginAsync(conta.Email, conta.Senha)).AccessToken);
        var novoCpf = GeradorCpf.Novo();
        var resposta = await cliente.PostAsJsonAsync("/api/v1/me/reenviar-cadastro",
            new { nomeCompleto = "Nome Corrigido", cpf = novoCpf, telefone = "11912345678" });
        await ApiFactory.Garantir(resposta, HttpStatusCode.OK);

        var perfil = (await resposta.Content.ReadFromJsonAsync<PerfilDto>(ApiFactory.Json))!;
        Assert.Equal(StatusCadastro.PENDENTE, perfil.StatusCadastro);
        Assert.Equal(novoCpf, perfil.Cpf);
        Assert.Null(perfil.MotivoReprovacao);

        // Reenviar de novo sem nova rejeição não é permitido.
        await ApiFactory.Garantir(await cliente.PostAsJsonAsync("/api/v1/me/reenviar-cadastro",
            new { nomeCompleto = "Outro", cpf = novoCpf, telefone = "11912345678" }), HttpStatusCode.Conflict);

        // Volta para a fila e pode ser aprovado; a rejeição anterior continua na auditoria.
        await ApiFactory.Garantir(await admin.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null),
            HttpStatusCode.OK);
        var acoes = await api.ComBancoAsync(db => db.Auditorias
            .Where(a => a.EntidadeId == conta.Id.ToString()).OrderBy(a => a.Id).Select(a => a.Acao).ToListAsync());
        Assert.Equal(["USUARIO_REJEITADO", "CADASTRO_REENVIADO", "USUARIO_APROVADO"], acoes);
    }

    [Fact]
    public async Task Reenvio_com_cpf_de_outra_conta_retorna_409()
    {
        var outra = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var cpfOutra = await api.ComBancoAsync(db => db.Usuarios.Where(u => u.Id == outra.Id).Select(u => u.Cpf).SingleAsync());

        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var admin = await api.ClienteAdminAsync();
        await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/rejeitar", new { motivo = "Dados incorretos" });

        var cliente = api.ClienteAutenticado((await api.LoginAsync(conta.Email, conta.Senha)).AccessToken);
        await ApiFactory.Garantir(await cliente.PostAsJsonAsync("/api/v1/me/reenviar-cadastro",
            new { nomeCompleto = "Nome", cpf = cpfOutra, telefone = "11912345678" }), HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("bloquear", StatusCadastro.BLOQUEADO)]
    [InlineData("desativar", StatusCadastro.DESATIVADO)]
    public async Task Suspensao_derruba_sessoes_impede_login_e_reativacao_restaura(string acao, StatusCadastro esperado)
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var admin = await api.ClienteAdminAsync();
        await admin.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null);
        var login = await api.LoginAsync(conta.Email, conta.Senha);

        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/{acao}",
            new { motivo = "" }), HttpStatusCode.BadRequest);

        var resposta = await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/{acao}",
            new { motivo = "Denúncia em análise." });
        await ApiFactory.Garantir(resposta, HttpStatusCode.OK);
        Assert.Equal(esperado, (await resposta.Content.ReadFromJsonAsync<DecisaoCadastroResponse>(ApiFactory.Json))!.StatusCadastro);

        // Sai na hora: access e refresh deixam de valer, e não consegue logar.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await api.ClienteAutenticado(login.AccessToken).GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await api.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = login.RefreshToken })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await api.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { email = conta.Email, senha = conta.Senha })).StatusCode);

        // Repetir a mesma suspensão é conflito.
        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/{acao}",
            new { motivo = "De novo, por engano." }), HttpStatusCode.Conflict);

        var reativada = await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/reativar",
            new { motivo = "Análise concluída." });
        await ApiFactory.Garantir(reativada, HttpStatusCode.OK);
        Assert.Equal(StatusCadastro.APROVADO,
            (await reativada.Content.ReadFromJsonAsync<DecisaoCadastroResponse>(ApiFactory.Json))!.StatusCadastro);
        await api.LoginAsync(conta.Email, conta.Senha);

        var acoes = await api.ComBancoAsync(db => db.Auditorias
            .Where(a => a.EntidadeId == conta.Id.ToString()).Select(a => a.Acao).ToListAsync());
        Assert.Contains("USUARIO_REATIVADO", acoes);
        Assert.Contains(esperado == StatusCadastro.BLOQUEADO ? "USUARIO_BLOQUEADO" : "USUARIO_DESATIVADO", acoes);
    }

    [Fact]
    public async Task Suspensao_invalida_codigos_de_recuperacao_pendentes()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        await api.CreateClient().PostAsJsonAsync("/api/v1/auth/password/forgot", new { email = conta.Email });
        var token = api.Emails.UltimoTokenRecuperacao(conta.Email);

        var admin = await api.ClienteAdminAsync();
        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/bloquear",
            new { motivo = "Conta comprometida." }), HttpStatusCode.OK);
        await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/reativar", new { motivo = "Liberada." });

        await ApiFactory.Garantir(await api.CreateClient().PostAsJsonAsync("/api/v1/auth/password/reset",
            new { token, novaSenha = "NovaSenha123" }), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Listagem_de_usuarios_filtra_busca_e_ordena()
    {
        var nome = $"Busca {Guid.NewGuid():N}"[..20];
        var conta = await api.RegistrarAsync(TipoUsuario.MOTORISTA);
        var admin = await api.ClienteAdminAsync();
        await admin.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null);
        var cliente = api.ClienteAutenticado((await api.LoginAsync(conta.Email, conta.Senha)).AccessToken);
        await cliente.PatchAsJsonAsync("/api/v1/me", new { nomeCompleto = nome });

        async Task<MoveVan.BuildingBlocks.Common.PaginaResultado<CadastroResumoDto>> Listar(string query) =>
            (await admin.GetFromJsonAsync<MoveVan.BuildingBlocks.Common.PaginaResultado<CadastroResumoDto>>(
                $"/api/v1/admin/usuarios?{query}", ApiFactory.Json))!;

        Assert.Single((await Listar($"busca={Uri.EscapeDataString(nome)}")).Itens, u => u.Id == conta.Id);
        Assert.Single((await Listar($"busca={Uri.EscapeDataString(conta.Email.ToUpperInvariant())}")).Itens);
        Assert.Empty((await Listar($"busca={Uri.EscapeDataString(nome)}&status=PENDENTE")).Itens);
        Assert.Empty((await Listar($"busca={Uri.EscapeDataString(nome)}&tipoUsuario=RESPONSAVEL")).Itens);

        var porNome = await Listar("ordem=NOME&tamanhoPagina=100");
        Assert.DoesNotContain(porNome.Itens, u => u.TipoUsuario == TipoUsuario.ADMINISTRADOR);

        var recentes = await Listar("tamanhoPagina=100");
        Assert.True(recentes.Itens.Zip(recentes.Itens.Skip(1)).All(p => p.First.DataCadastro >= p.Second.DataCadastro));
    }

    [Fact]
    public async Task Administrador_nao_pode_ser_suspenso_pela_api()
    {
        var adminId = await api.ComBancoAsync(db =>
            db.Usuarios.Where(u => u.TipoUsuario == TipoUsuario.ADMINISTRADOR).Select(u => u.Id).FirstAsync());
        var admin = await api.ClienteAdminAsync();

        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{adminId}/bloquear",
            new { motivo = "Tentativa indevida." }), HttpStatusCode.NotFound);
    }
}
