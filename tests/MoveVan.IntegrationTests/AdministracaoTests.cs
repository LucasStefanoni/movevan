using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Modules.Administration.Application;
using MoveVan.Api.Modules.Identity.Application;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.BuildingBlocks.Common;
using MoveVan.IntegrationTests.Infra;

namespace MoveVan.IntegrationTests;

[Collection(ApiCollection.Nome)]
public class AdministracaoTests(ApiFactory api)
{
    [Fact]
    public async Task Rotas_administrativas_exigem_perfil_ADMINISTRADOR()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var client = api.ClienteAutenticado((await api.LoginAsync(conta.Email, conta.Senha)).AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/cadastros-pendentes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/parametros")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/auditoria")).StatusCode);
    }

    [Fact]
    public async Task Fila_de_pendentes_lista_cadastros_e_filtra_por_tipo()
    {
        var motorista = await api.RegistrarAsync(TipoUsuario.MOTORISTA);
        var admin = await api.ClienteAdminAsync();

        var pagina = await admin.GetFromJsonAsync<PaginaResultado<CadastroResumoDto>>(
            "/api/v1/admin/cadastros-pendentes?tipoUsuario=MOTORISTA&tamanhoPagina=100", ApiFactory.Json);

        Assert.Contains(pagina!.Itens, c => c.Id == motorista.Id);
        Assert.All(pagina.Itens, c => Assert.Equal(TipoUsuario.MOTORISTA, c.TipoUsuario));
        Assert.All(pagina.Itens, c => Assert.Equal(StatusCadastro.PENDENTE, c.StatusCadastro));
    }

    [Fact]
    public async Task RF04_aprovar_motorista_gera_codigo_audita_e_grava_outbox_na_mesma_transacao()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.MOTORISTA);
        var admin = await api.ClienteAdminAsync();

        var resposta = await admin.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null);
        await ApiFactory.Garantir(resposta, HttpStatusCode.OK);
        var decisao = (await resposta.Content.ReadFromJsonAsync<DecisaoCadastroResponse>(ApiFactory.Json))!;

        Assert.Equal(StatusCadastro.APROVADO, decisao.StatusCadastro);
        Assert.Matches("^[0-9]{4}$", decisao.CodigoMotorista);
        Assert.NotEqual("0000", decisao.CodigoMotorista);

        // O motorista vê o próprio código no perfil.
        var perfil = await api.ClienteAutenticado((await api.LoginAsync(conta.Email, conta.Senha)).AccessToken)
            .GetFromJsonAsync<PerfilDto>("/api/v1/me", ApiFactory.Json);
        Assert.Equal(decisao.CodigoMotorista, perfil!.CodigoMotorista);
        Assert.Equal(StatusCadastro.APROVADO, perfil.StatusCadastro);

        var (auditoria, outbox, liberado) = await api.ComBancoAsync(async db => (
            await db.Auditorias.CountAsync(a => a.EntidadeId == conta.Id.ToString() && a.Acao == "USUARIO_APROVADO"),
            await db.Outbox.CountAsync(o => o.ChaveIdempotencia == $"CadastroAprovado:{conta.Id}"),
            await db.Motoristas.Where(m => m.UsuarioId == conta.Id).Select(m => m.DataLiberacao).SingleAsync()));

        Assert.Equal(1, auditoria);
        Assert.Equal(1, outbox);
        Assert.NotNull(liberado);
    }

    [Fact]
    public async Task Aprovar_responsavel_nao_gera_codigo()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var admin = await api.ClienteAdminAsync();

        var decisao = await (await admin.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null))
            .Content.ReadFromJsonAsync<DecisaoCadastroResponse>(ApiFactory.Json);

        Assert.Equal(StatusCadastro.APROVADO, decisao!.StatusCadastro);
        Assert.Null(decisao.CodigoMotorista);
    }

    [Fact]
    public async Task RF03_rejeicao_exige_motivo_e_fica_registrada()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var admin = await api.ClienteAdminAsync();

        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/rejeitar",
            new { motivo = "" }), HttpStatusCode.BadRequest);

        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/rejeitar",
            new { motivo = "CPF não confere com o nome informado." }), HttpStatusCode.OK);

        var detalhe = await admin.GetFromJsonAsync<CadastroDetalheDto>($"/api/v1/admin/usuarios/{conta.Id}", ApiFactory.Json);
        Assert.Equal(StatusCadastro.REJEITADO, detalhe!.StatusCadastro);
        Assert.Equal("CPF não confere com o nome informado.", detalhe.MotivoReprovacao);
        Assert.NotNull(detalhe.RejeitadoPorUsuarioId);

        var auditoria = await api.ComBancoAsync(db => db.Auditorias.SingleAsync(a =>
            a.EntidadeId == conta.Id.ToString() && a.Acao == "USUARIO_REJEITADO"));
        Assert.Equal("CPF não confere com o nome informado.", auditoria.Motivo);
        Assert.Contains("PENDENTE", auditoria.ValoresAnteriores);
        Assert.Contains("REJEITADO", auditoria.ValoresNovos);
    }

    [Fact]
    public async Task Cadastro_ja_decidido_nao_pode_ser_decidido_novamente()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.RESPONSAVEL);
        var admin = await api.ClienteAdminAsync();
        await admin.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null);

        await ApiFactory.Garantir(await admin.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null),
            HttpStatusCode.Conflict);
        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/rejeitar",
            new { motivo = "Tentativa tardia" }), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Usuario_inexistente_retorna_404()
    {
        var admin = await api.ClienteAdminAsync();
        await ApiFactory.Garantir(await admin.PostAsync("/api/v1/admin/usuarios/999999999/aprovar", null),
            HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Concorrencia_dois_administradores_aprovando_o_mesmo_motorista_so_um_vence()
    {
        var conta = await api.RegistrarAsync(TipoUsuario.MOTORISTA);
        var admin1 = await api.ClienteAdminAsync();
        var admin2 = await api.ClienteAdminAsync();

        var respostas = await Task.WhenAll(
            admin1.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null),
            admin2.PostAsync($"/api/v1/admin/usuarios/{conta.Id}/aprovar", null));

        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        var codigos = await api.ComBancoAsync(db =>
            (from m in db.Motoristas
             join c in db.CodigosMotorista on m.Id equals c.MotoristaId
             where m.UsuarioId == conta.Id
             select c.Codigo).CountAsync());
        Assert.Equal(1, codigos);
    }

    [Fact]
    public async Task RN09_aprovacoes_concorrentes_de_varios_motoristas_geram_codigos_unicos()
    {
        var contas = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => api.RegistrarAsync(TipoUsuario.MOTORISTA)));
        var admin = await api.ClienteAdminAsync();

        var respostas = await Task.WhenAll(contas.Select(c => admin.PostAsync($"/api/v1/admin/usuarios/{c.Id}/aprovar", null)));
        foreach (var r in respostas) await ApiFactory.Garantir(r, HttpStatusCode.OK);

        var codigos = await Task.WhenAll(respostas.Select(async r =>
            (await r.Content.ReadFromJsonAsync<DecisaoCadastroResponse>(ApiFactory.Json))!.CodigoMotorista));
        Assert.Equal(codigos.Length, codigos.Distinct().Count());
    }

    [Fact]
    public async Task Procedure_de_codigo_recusa_execucao_fora_de_transacao()
    {
        await using var conexao = new SqlConnection(api.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new SqlCommand(
            "DECLARE @c CHAR(4); EXEC dbo.usp_GerarCodigoMotorista @MotoristaId = 1, @Codigo = @c OUTPUT;", conexao);

        var erro = await Assert.ThrowsAsync<SqlException>(() => comando.ExecuteNonQueryAsync());
        Assert.Equal(51000, erro.Number);
    }

    [Fact]
    public async Task Auditoria_nao_pode_ser_alterada_nem_excluida()
    {
        await using var conexao = new SqlConnection(api.ConnectionString);
        await conexao.OpenAsync();

        foreach (var sql in new[] { "DELETE FROM dbo.Auditoria;", "UPDATE dbo.Auditoria SET Motivo = 'x';" })
        {
            await using var comando = new SqlCommand(sql, conexao);
            var erro = await Assert.ThrowsAsync<SqlException>(() => comando.ExecuteNonQueryAsync());
            Assert.Equal(51100, erro.Number);
        }
    }

    [Fact]
    public async Task RF18_parametros_respeitam_limites_e_alteracao_e_auditada()
    {
        var admin = await api.ClienteAdminAsync();

        var parametros = await admin.GetFromJsonAsync<List<ParametroDto>>("/api/v1/admin/parametros", ApiFactory.Json);
        Assert.Equal(12, parametros!.Count);

        await ApiFactory.Garantir(await admin.PutAsJsonAsync("/api/v1/admin/parametros",
            new[] { new { chave = "MAX_PASSAGEIROS_POR_MOTORISTA", valor = "0" } }), HttpStatusCode.BadRequest);
        await ApiFactory.Garantir(await admin.PutAsJsonAsync("/api/v1/admin/parametros",
            new[] { new { chave = "CHAVE_INEXISTENTE", valor = "1" } }), HttpStatusCode.BadRequest);

        var resposta = await admin.PutAsJsonAsync("/api/v1/admin/parametros",
            new[] { new { chave = "ETA_ALERT_THRESHOLDS_MINUTES", valor = "2,5,10", motivo = "Teste" } });
        await ApiFactory.Garantir(resposta, HttpStatusCode.OK);
        var atualizados = await resposta.Content.ReadFromJsonAsync<List<ParametroDto>>(ApiFactory.Json);
        Assert.Equal("10,5,2", atualizados!.Single(p => p.Chave == "ETA_ALERT_THRESHOLDS_MINUTES").Valor);

        var resposta2 = await admin.PutAsJsonAsync("/api/v1/admin/parametros",
            new[] { new { chave = "ETA_ALERT_THRESHOLDS_MINUTES", valor = "10,6,2", motivo = "Teste 2" } });
        await ApiFactory.Garantir(resposta2, HttpStatusCode.OK);

        var auditoria = await admin.GetFromJsonAsync<PaginaResultado<AuditoriaDto>>(
            "/api/v1/admin/auditoria?acao=PARAMETRO_ALTERADO&entidadeId=ETA_ALERT_THRESHOLDS_MINUTES", ApiFactory.Json);
        var ultimo = auditoria!.Itens.First();
        Assert.Contains("10,5,2", ultimo.ValoresAnteriores);
        Assert.Contains("10,6,2", ultimo.ValoresNovos);
        Assert.Equal("Teste 2", ultimo.Motivo);

        // Restaura o valor padrão para não afetar outros testes.
        await admin.PutAsJsonAsync("/api/v1/admin/parametros",
            new[] { new { chave = "ETA_ALERT_THRESHOLDS_MINUTES", valor = "10,5,2", motivo = "Restaurar" } });
    }
}
