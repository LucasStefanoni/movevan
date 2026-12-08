using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MoveVan.Api.Modules.Legal.Application;
using MoveVan.Api.Modules.Legal.Domain;
using MoveVan.Api.Modules.Notifications.Application;
using MoveVan.Api.Modules.SchoolTransport.Application;
using MoveVan.BuildingBlocks.Common;
using MoveVan.IntegrationTests.Infra;

namespace MoveVan.IntegrationTests;

/// <summary>LGPD art. 18: acesso/portabilidade (exportação) e solicitações do titular.</summary>
[Collection(ApiCollection.Nome)]
public class LgpdTests(ApiFactory api)
{
    private async Task ProcessarNotificacoesAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IProcessadorOutbox>().ProcessarAsync(1000, CancellationToken.None);
    }

    [Fact]
    public async Task Responsavel_exporta_os_proprios_dados_e_so_os_dele()
    {
        var (motorista, codigo, _) = await api.MotoristaAprovadoAsync();
        var (conta, responsavel) = await api.ResponsavelAprovadoAsync();
        var (_, outro) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel, "Helena Exportada");
        await ApiFactory.PassageiroComEnderecoAsync(outro, "Outra Criança");
        await responsavel.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId, codigoMotorista = codigo });

        var resposta = await responsavel.GetAsync("/api/v1/me/exportacao");
        await ApiFactory.Garantir(resposta, HttpStatusCode.OK);
        Assert.Contains("attachment", resposta.Content.Headers.ContentDisposition?.ToString() ?? resposta.Headers.ToString());

        var dados = (await resposta.Content.ReadFromJsonAsync<ExportacaoDadosDto>(ApiFactory.Json))!;
        Assert.Equal(conta.Email, dados.Perfil.Email);
        Assert.Equal(2, dados.AceitesLegais.Count);
        var passageiro = Assert.Single(dados.Passageiros);
        Assert.Equal("Helena Exportada", passageiro.NomeCompleto);
        Assert.NotNull(passageiro.Endereco);
        var vinculo = Assert.Single(dados.Vinculos);
        Assert.Null(vinculo.Motorista); // pendente: nome do motorista não é exposto (mesma regra do app)
        Assert.NotEmpty(dados.Sessoes);
        Assert.Contains("histórico de GPS", dados.Observacao);
        _ = motorista;

        var auditado = await api.ComBancoAsync(db => db.Auditorias.AnyAsync(a => a.Acao == "EXPORTACAO_DADOS_TITULAR" && a.UsuarioId == conta.Id));
        Assert.True(auditado);
    }

    [Fact]
    public async Task Motorista_exporta_veiculo_e_historico_de_gps()
    {
        var (_, _, motorista) = await api.MotoristaAprovadoAsync();
        await motorista.PutAsJsonAsync("/api/v1/motorista/veiculo",
            new { modelo = "Master", placa = $"EXP{Random.Shared.Next(1000, 9999)}", ano = 2021, cor = "Prata" });
        var sessao = await (await motorista.PostAsync("/api/v1/motorista/compartilhamentos/iniciar", null))
            .Content.ReadFromJsonAsync<Api.Modules.Location.Application.CompartilhamentoDto>(ApiFactory.Json);
        await motorista.PostAsJsonAsync($"/api/v1/motorista/compartilhamentos/{sessao!.Id}/localizacoes", new
        {
            pontos = new[] { new { latitude = -23.55m, longitude = -46.63m, precisaoMetros = 5m, dataCaptura = DateTimeOffset.UtcNow } }
        });

        var dados = (await motorista.GetFromJsonAsync<ExportacaoDadosDto>("/api/v1/me/exportacao", ApiFactory.Json))!;
        Assert.Equal("Master", dados.Veiculo!.Modelo);
        var compartilhamento = Assert.Single(dados.Compartilhamentos);
        Assert.Equal(-23.55m, Assert.Single(compartilhamento.Localizacoes).Latitude);
        Assert.Empty(dados.Passageiros);
    }

    [Fact]
    public async Task Cadastro_pendente_tambem_pode_exportar_e_solicitar()
    {
        var conta = await api.RegistrarAsync(Api.Modules.Identity.Domain.TipoUsuario.RESPONSAVEL);
        var cliente = api.ClienteAutenticado((await api.LoginAsync(conta.Email, conta.Senha)).AccessToken);

        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/v1/me/exportacao")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await cliente.PostAsJsonAsync("/api/v1/me/solicitacoes-titular",
            new { tipo = "EXCLUSAO", detalhes = "Desisti do cadastro." })).StatusCode);
    }

    [Fact]
    public async Task Solicitacao_do_titular_recusada_pelo_administrador_tem_resposta_e_mantem_a_conta()
    {
        var (conta, cliente) = await api.ResponsavelAprovadoAsync();
        var criada = await cliente.PostAsJsonAsync("/api/v1/me/solicitacoes-titular", new { tipo = "EXCLUSAO", detalhes = "Mudamos de cidade." });
        await ApiFactory.Garantir(criada, HttpStatusCode.Created);
        var solicitacao = (await criada.Content.ReadFromJsonAsync<SolicitacaoTitularDto>(ApiFactory.Json))!;
        Assert.Equal(StatusSolicitacaoTitular.ABERTA, solicitacao.Status);

        // Uma aberta por tipo; outro tipo pode.
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PostAsJsonAsync("/api/v1/me/solicitacoes-titular", new { tipo = "EXCLUSAO" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await cliente.PostAsJsonAsync("/api/v1/me/solicitacoes-titular", new { tipo = "INFORMACAO" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync("/api/v1/admin/solicitacoes-titular")).StatusCode);

        var admin = await api.ClienteAdminAsync();
        var fila = await admin.GetFromJsonAsync<PaginaResultado<SolicitacaoTitularAdminDto>>("/api/v1/admin/solicitacoes-titular?status=ABERTA&tamanhoPagina=100", ApiFactory.Json);
        Assert.Contains(fila!.Itens, s => s.Id == solicitacao.Id && s.Email == conta.Email);

        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/solicitacoes-titular/{solicitacao.Id}/concluir",
            new { atendida = true, resposta = "" }), HttpStatusCode.BadRequest);
        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/solicitacoes-titular/{solicitacao.Id}/concluir",
            new { atendida = false, resposta = "Não foi possível confirmar a titularidade do pedido." }), HttpStatusCode.OK);
        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/solicitacoes-titular/{solicitacao.Id}/concluir",
            new { atendida = false, resposta = "Segunda tentativa." }), HttpStatusCode.Conflict);

        var minhas = await cliente.GetFromJsonAsync<List<SolicitacaoTitularDto>>("/api/v1/me/solicitacoes-titular", ApiFactory.Json);
        var concluida = minhas!.Single(s => s.Id == solicitacao.Id);
        Assert.Equal(StatusSolicitacaoTitular.RECUSADA, concluida.Status);
        Assert.Equal("Não foi possível confirmar a titularidade do pedido.", concluida.Resposta);

        await ProcessarNotificacoesAsync();
        var notificada = await api.ComBancoAsync(db => db.Notificacoes.AnyAsync(n =>
            n.UsuarioId == conta.Id && n.ChaveIdempotencia == $"SolicitacaoTitularConcluida:{solicitacao.Id}:{conta.Id}"));
        Assert.True(notificada);
        var auditada = await api.ComBancoAsync(db => db.Auditorias.AnyAsync(a =>
            a.Acao == "SOLICITACAO_TITULAR_CONCLUIDA" && a.EntidadeId == solicitacao.Id.ToString()));
        Assert.True(auditada);
    }
}
