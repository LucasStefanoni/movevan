using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.Api.Modules.Legal.Application;
using MoveVan.Api.Modules.Location.Application;
using MoveVan.Api.Modules.Location.Domain;
using MoveVan.Api.Modules.Notifications.Application;
using MoveVan.Api.Modules.SchoolTransport.Application;
using MoveVan.Api.Modules.SchoolTransport.Domain;
using MoveVan.BuildingBlocks.Common;
using MoveVan.IntegrationTests.Infra;

namespace MoveVan.IntegrationTests;

/// <summary>LGPD art. 18 VI: exclusão da conta ao atender a solicitação de EXCLUSAO, e fim da retenção legal.</summary>
[Collection(ApiCollection.Nome)]
public class ExclusaoContaTests(ApiFactory api)
{
    private async Task ProcessarNotificacoesAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IProcessadorOutbox>().ProcessarAsync(1000, CancellationToken.None);
    }

    private async Task<long> VincularAsync(HttpClient responsavel, long passageiroId, string codigo)
    {
        var solicitado = await responsavel.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId, codigoMotorista = codigo });
        await ApiFactory.Garantir(solicitado, HttpStatusCode.Created);
        var id = (await solicitado.Content.ReadFromJsonAsync<VinculoDto>(ApiFactory.Json))!.Id;
        var admin = await api.ClienteAdminAsync();
        await ApiFactory.Garantir(await admin.PostAsync($"/api/v1/admin/vinculos/{id}/aprovar", null), HttpStatusCode.OK);
        return id;
    }

    private async Task AtenderExclusaoAsync(HttpClient titular)
    {
        var criada = await titular.PostAsJsonAsync("/api/v1/me/solicitacoes-titular", new { tipo = "EXCLUSAO", detalhes = "Quero sair." });
        await ApiFactory.Garantir(criada, HttpStatusCode.Created);
        var id = (await criada.Content.ReadFromJsonAsync<SolicitacaoTitularDto>(ApiFactory.Json))!.Id;
        var admin = await api.ClienteAdminAsync();
        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/solicitacoes-titular/{id}/concluir",
            new { atendida = true, resposta = "Conta excluída conforme solicitado." }), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Exclusao_do_responsavel_anonimiza_conta_e_passageiros_e_encerra_vinculos()
    {
        var (motorista, codigo, _) = await api.MotoristaAprovadoAsync();
        var (conta, responsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel, "Lia Excluída");
        var vinculoId = await VincularAsync(responsavel, passageiroId, codigo);
        var cpfOriginal = await api.ComBancoAsync(db => db.Usuarios.Where(u => u.Id == conta.Id).Select(u => u.Cpf).SingleAsync());

        await AtenderExclusaoAsync(responsavel);

        // A conta não autentica mais e o token em uso deixa de valer.
        Assert.Equal(HttpStatusCode.Unauthorized, (await responsavel.GetAsync("/api/v1/me/solicitacoes-titular")).StatusCode);
        var login = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { email = conta.Email, senha = conta.Senha });
        Assert.NotEqual(HttpStatusCode.OK, login.StatusCode);

        var usuario = await api.ComBancoAsync(db => db.Usuarios.AsNoTracking().SingleAsync(u => u.Id == conta.Id));
        Assert.Equal(Usuario.NomeContaExcluida, usuario.NomeCompleto);
        Assert.EndsWith("@movevan.invalid", usuario.Email);
        Assert.False(Cpf.EhValido(usuario.Cpf));
        Assert.Equal(StatusCadastro.DESATIVADO, usuario.StatusCadastro);
        Assert.NotNull(usuario.DataExclusao);

        var passageiro = await api.ComBancoAsync(db => db.Passageiros.AsNoTracking().SingleAsync(p => p.Id == passageiroId));
        Assert.Equal(ExclusaoContaService.NomePassageiroRemovido, passageiro.NomeCompleto);
        Assert.False(passageiro.Ativo);
        Assert.False(await api.ComBancoAsync(db => db.Enderecos.AnyAsync(e => e.PassageiroId == passageiroId)));
        var vinculo = await api.ComBancoAsync(db => db.Vinculos.AsNoTracking().SingleAsync(v => v.Id == vinculoId));
        Assert.Equal(StatusVinculo.ENCERRADO, vinculo.Status);
        Assert.False(await api.ComBancoAsync(db => db.SessoesAutenticacao.AnyAsync(s => s.UsuarioId == conta.Id && s.RevogadoEm == null)));
        Assert.False(await api.ComBancoAsync(db => db.SolicitacoesTitular.AnyAsync(s => s.UsuarioId == conta.Id && s.Detalhes != null)));

        // Registros exigidos por lei permanecem, ligados à conta anônima.
        Assert.True(await api.ComBancoAsync(db => db.AceitesDocumento.AnyAsync(a => a.UsuarioId == conta.Id)));
        Assert.True(await api.ComBancoAsync(db => db.Auditorias.AnyAsync(a =>
            a.Acao == "CONTA_EXCLUIDA_TITULAR" && a.EntidadeId == conta.Id.ToString())));

        // O motorista é avisado; a conta excluída não recebe mais notificações.
        await ProcessarNotificacoesAsync();
        Assert.True(await api.ComBancoAsync(db => db.Notificacoes.AnyAsync(n =>
            n.UsuarioId == motorista.Id && n.ChaveIdempotencia.StartsWith($"VinculoEncerrado:{vinculoId}:"))));
        Assert.False(await api.ComBancoAsync(db => db.Notificacoes.AnyAsync(n => n.UsuarioId == conta.Id)));

        // A conta não volta, e e-mail e CPF ficam livres para um novo cadastro.
        var admin = await api.ClienteAdminAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/reativar",
            new { motivo = "Tentativa de reativar." })).StatusCode);
        var novo = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new
        {
            tipoUsuario = "RESPONSAVEL", nomeCompleto = "Nova Conta", email = conta.Email, cpf = cpfOriginal,
            telefone = "(11) 98765-4321", senha = "Senha12345", documentosAceitos = await api.DocumentosVigentesAsync()
        }, ApiFactory.Json);
        await ApiFactory.Garantir(novo, HttpStatusCode.Created);
    }

    [Fact]
    public async Task Exclusao_do_motorista_encerra_gps_remove_veiculo_chave_rotas_e_historico_e_preserva_o_codigo()
    {
        var (conta, codigo, motorista) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel, "Davi Transportado");
        var vinculoId = await VincularAsync(responsavel, passageiroId, codigo);
        await ApiFactory.Garantir(await motorista.PutAsJsonAsync("/api/v1/motorista/veiculo",
            new { modelo = "Sprinter", placa = $"EXC{Random.Shared.Next(1000, 9999)}", ano = 2020, cor = "Branca" }), HttpStatusCode.Created);
        await ApiFactory.Garantir(await motorista.PutAsJsonAsync("/api/v1/motorista/chave-rotas",
            new { chave = "AIzaSyA1234567890abcdefghijklmnopqrstuv" }), HttpStatusCode.OK);
        var sessao = (await (await motorista.PostAsync("/api/v1/motorista/compartilhamentos/iniciar", null))
            .Content.ReadFromJsonAsync<CompartilhamentoDto>(ApiFactory.Json))!;
        await motorista.PostAsJsonAsync($"/api/v1/motorista/compartilhamentos/{sessao.Id}/localizacoes", new
        {
            pontos = new[] { new { latitude = -23.55m, longitude = -46.63m, precisaoMetros = 5m, dataCaptura = DateTimeOffset.UtcNow } }
        });

        await AtenderExclusaoAsync(motorista);

        var motoristaId = await api.ComBancoAsync(db => db.Motoristas.Where(m => m.UsuarioId == conta.Id).Select(m => m.Id).SingleAsync());
        Assert.False(await api.ComBancoAsync(db => db.Veiculos.AnyAsync(v => v.MotoristaId == motoristaId)));
        Assert.False(await api.ComBancoAsync(db => db.ChavesRotasMotorista.AnyAsync(c => c.MotoristaId == motoristaId)));
        Assert.False(await api.ComBancoAsync(db => db.Localizacoes.AnyAsync(l => l.SessaoCompartilhamentoId == sessao.Id)));
        var compartilhamento = await api.ComBancoAsync(db => db.SessoesCompartilhamento.AsNoTracking().SingleAsync(s => s.Id == sessao.Id));
        Assert.Equal(StatusCompartilhamento.ENCERRADA, compartilhamento.Status);
        Assert.Null(compartilhamento.UltimaLatitude);
        Assert.Equal(StatusVinculo.ENCERRADO,
            await api.ComBancoAsync(db => db.Vinculos.Where(v => v.Id == vinculoId).Select(v => v.Status).SingleAsync()));
        // O código nunca é reutilizado: o histórico continua reservado.
        Assert.True(await api.ComBancoAsync(db => db.CodigosMotorista.AnyAsync(c => c.Codigo == codigo && c.MotoristaId == motoristaId)));
        // O passageiro do responsável não é afetado.
        Assert.Equal("Davi Transportado",
            await api.ComBancoAsync(db => db.Passageiros.Where(p => p.Id == passageiroId).Select(p => p.NomeCompleto).SingleAsync()));
    }

    [Fact]
    public async Task Solicitacao_de_exclusao_recusada_nao_altera_a_conta()
    {
        var (conta, cliente) = await api.ResponsavelAprovadoAsync();
        var criada = await cliente.PostAsJsonAsync("/api/v1/me/solicitacoes-titular", new { tipo = "EXCLUSAO" });
        var id = (await criada.Content.ReadFromJsonAsync<SolicitacaoTitularDto>(ApiFactory.Json))!.Id;
        var admin = await api.ClienteAdminAsync();
        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/solicitacoes-titular/{id}/concluir",
            new { atendida = false, resposta = "Não foi possível confirmar a titularidade." }), HttpStatusCode.OK);

        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/v1/me/solicitacoes-titular")).StatusCode);
        Assert.Null(await api.ComBancoAsync(db => db.Usuarios.Where(u => u.Id == conta.Id).Select(u => u.DataExclusao).SingleAsync()));
    }

    [Fact]
    public async Task Fim_da_retencao_apaga_ips_so_das_contas_excluidas_ha_mais_de_5_anos()
    {
        var (antiga, clienteAntigo) = await api.ResponsavelAprovadoAsync();
        var (recente, clienteRecente) = await api.ResponsavelAprovadoAsync();
        await AtenderExclusaoAsync(clienteAntigo);
        await AtenderExclusaoAsync(clienteRecente);
        await api.ComBancoAsync(db => db.Usuarios.Where(u => u.Id == antiga.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.DataExclusao, DateTime.UtcNow.AddDays(-1826))));
        await api.ComBancoAsync(db => db.SessoesAutenticacao.Where(s => s.UsuarioId == antiga.Id || s.UsuarioId == recente.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Ip, "203.0.113.9")));
        await api.ComBancoAsync(db => db.AceitesDocumento.Where(a => a.UsuarioId == antiga.Id || a.UsuarioId == recente.Id)
            .ExecuteUpdateAsync(a => a.SetProperty(x => x.IpOrigem, "203.0.113.9")));

        await using (var scope = api.Services.CreateAsyncScope())
        {
            var r = await scope.ServiceProvider.GetRequiredService<IRetencaoContasExcluidasService>().ExecutarAsync(CancellationToken.None);
            Assert.True(r.Contas >= 1);
        }

        Assert.False(await api.ComBancoAsync(db => db.SessoesAutenticacao.AnyAsync(s => s.UsuarioId == antiga.Id && s.Ip != null)));
        Assert.False(await api.ComBancoAsync(db => db.AceitesDocumento.AnyAsync(a => a.UsuarioId == antiga.Id && a.IpOrigem != null)));
        Assert.True(await api.ComBancoAsync(db => db.AceitesDocumento.AnyAsync(a => a.UsuarioId == antiga.Id)));
        Assert.True(await api.ComBancoAsync(db => db.SessoesAutenticacao.AnyAsync(s => s.UsuarioId == recente.Id && s.Ip != null)));
        Assert.True(await api.ComBancoAsync(db => db.AceitesDocumento.AnyAsync(a => a.UsuarioId == recente.Id && a.IpOrigem != null)));
    }
}
