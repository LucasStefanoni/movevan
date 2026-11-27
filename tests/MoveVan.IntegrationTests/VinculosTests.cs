using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Modules.SchoolTransport.Application;
using MoveVan.Api.Modules.SchoolTransport.Domain;
using MoveVan.IntegrationTests.Infra;

namespace MoveVan.IntegrationTests;

[Collection(ApiCollection.Nome)]
public class VinculosTests(ApiFactory api)
{
    private static async Task<VinculoDto> SolicitarAsync(HttpClient responsavel, long passageiroId, string codigo)
    {
        var resposta = await responsavel.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId, codigoMotorista = codigo });
        await ApiFactory.Garantir(resposta, HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<VinculoDto>(ApiFactory.Json))!;
    }

    private static Task<HttpResponseMessage> AprovarAsync(HttpClient admin, long vinculoId) =>
        admin.PostAsync($"/api/v1/admin/vinculos/{vinculoId}/aprovar", null);

    private Task<StatusVinculo> StatusAsync(long vinculoId) =>
        api.ComBancoAsync(db => db.Vinculos.Where(v => v.Id == vinculoId).Select(v => v.Status).SingleAsync());

    private async Task DefinirCapacidadeAsync(HttpClient admin, int valor) =>
        await ApiFactory.Garantir(await admin.PutAsJsonAsync("/api/v1/admin/parametros",
            new[] { new { chave = "MAX_PASSAGEIROS_POR_MOTORISTA", valor = valor.ToString(), motivo = "Teste" } }),
            HttpStatusCode.OK);

    // ---------------------------------------------------------------- fluxo principal (spec 5.2)

    [Fact]
    public async Task RF09_RF10_fluxo_completo_de_solicitacao_e_aprovacao()
    {
        var (_, codigo, motorista) = await api.MotoristaAprovadoAsync();
        await motorista.PutAsJsonAsync("/api/v1/motorista/veiculo",
            new { modelo = "Sprinter", placa = $"VAN{Random.Shared.Next(1000, 9999)}", ano = 2022, cor = "Branca" });
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel);

        var solicitado = await SolicitarAsync(responsavel, passageiroId, codigo);
        Assert.Equal(StatusVinculo.PENDENTE, solicitado.Status);
        Assert.Equal(codigo, solicitado.CodigoMotorista);
        Assert.Null(solicitado.Motorista); // privacidade: nada do motorista antes da aprovação

        var admin = await api.ClienteAdminAsync();
        var pendentes = await admin.GetFromJsonAsync<MoveVan.BuildingBlocks.Common.PaginaResultado<VinculoResumoAdminDto>>(
            $"/api/v1/admin/vinculos?status=PENDENTE&codigoMotorista={codigo}", ApiFactory.Json);
        Assert.Contains(pendentes!.Itens, v => v.Id == solicitado.Id && !v.EhTroca);

        var detalhe = await admin.GetFromJsonAsync<VinculoDetalheAdminDto>($"/api/v1/admin/vinculos/{solicitado.Id}", ApiFactory.Json);
        Assert.NotNull(detalhe!.Passageiro.Endereco);
        Assert.Equal(0, detalhe.Motorista.VinculosAtivos);
        Assert.Equal(20, detalhe.Motorista.Capacidade);

        await ApiFactory.Garantir(await AprovarAsync(admin, solicitado.Id), HttpStatusCode.OK);

        var aprovado = await responsavel.GetFromJsonAsync<VinculoDto>($"/api/v1/vinculos/{solicitado.Id}", ApiFactory.Json);
        Assert.Equal(StatusVinculo.APROVADO, aprovado!.Status);
        Assert.NotNull(aprovado.Motorista);
        Assert.Equal("Branca", aprovado.Motorista.Veiculo!.Cor);
        Assert.Equal("11987654321", aprovado.Motorista.Telefone);

        var auditado = await api.ComBancoAsync(db => db.Auditorias.AnyAsync(a =>
            a.Entidade == "VinculoMotoristaPassageiro" && a.EntidadeId == solicitado.Id.ToString() && a.Acao == "VINCULO_APROVADO"));
        Assert.True(auditado);
    }

    [Fact]
    public async Task Solicitacao_valida_codigo_passageiro_e_endereco()
    {
        var (_, codigo, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var (_, outroResponsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel);

        async Task<HttpStatusCode> Tentar(HttpClient cliente, long pid, string cod) =>
            (await cliente.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId = pid, codigoMotorista = cod })).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await Tentar(responsavel, passageiroId, "12a4"));
        Assert.Equal(HttpStatusCode.BadRequest, await Tentar(responsavel, passageiroId, "0000"));
        // Passageiro de outro responsável: 404, nunca confiar no ID enviado.
        Assert.Equal(HttpStatusCode.NotFound, await Tentar(outroResponsavel, passageiroId, codigo));

        var semEndereco = await responsavel.PostAsJsonAsync("/api/v1/passageiros",
            new { nomeCompleto = "Sem Endereco", dataNascimento = "2018-05-05" });
        var semEnderecoId = (await semEndereco.Content.ReadFromJsonAsync<PassageiroDto>(ApiFactory.Json))!.Id;
        Assert.Equal(HttpStatusCode.Conflict, await Tentar(responsavel, semEnderecoId, codigo));

        await SolicitarAsync(responsavel, passageiroId, codigo);
        Assert.Equal(HttpStatusCode.Conflict, await Tentar(responsavel, passageiroId, codigo)); // já há pendente
    }

    [Fact]
    public async Task Codigo_inexistente_e_motorista_bloqueado_tem_a_mesma_resposta()
    {
        var (conta, codigo, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel);
        var admin = await api.ClienteAdminAsync();
        await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/bloquear", new { motivo = "Teste de bloqueio" });

        var inexistente = await api.ComBancoAsync(async db =>
        {
            var usados = await db.CodigosMotorista.Select(c => c.Codigo).ToListAsync();
            return Enumerable.Range(1, 9999).Select(n => n.ToString("D4")).First(c => !usados.Contains(c));
        });

        var r1 = await responsavel.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId, codigoMotorista = codigo });
        var r2 = await responsavel.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId, codigoMotorista = inexistente });

        Assert.Equal(HttpStatusCode.NotFound, r1.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, r2.StatusCode);
        Assert.Equal(
            System.Text.Json.JsonDocument.Parse(await r1.Content.ReadAsStringAsync()).RootElement.GetProperty("detail").GetString(),
            System.Text.Json.JsonDocument.Parse(await r2.Content.ReadAsStringAsync()).RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Responsavel_cancela_a_propria_solicitacao_pendente()
    {
        var (_, codigo, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var (_, outro) = await api.ResponsavelAprovadoAsync();
        var vinculo = await SolicitarAsync(responsavel, await ApiFactory.PassageiroComEnderecoAsync(responsavel), codigo);

        Assert.Equal(HttpStatusCode.NotFound, (await outro.PatchAsync($"/api/v1/vinculos/{vinculo.Id}/cancelar", null)).StatusCode);

        var cancelado = await responsavel.PatchAsync($"/api/v1/vinculos/{vinculo.Id}/cancelar", null);
        await ApiFactory.Garantir(cancelado, HttpStatusCode.OK);
        Assert.Equal(StatusVinculo.CANCELADO, (await cancelado.Content.ReadFromJsonAsync<VinculoDto>(ApiFactory.Json))!.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await responsavel.PatchAsync($"/api/v1/vinculos/{vinculo.Id}/cancelar", null)).StatusCode);

        var admin = await api.ClienteAdminAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await AprovarAsync(admin, vinculo.Id)).StatusCode);
    }

    [Fact]
    public async Task Rejeicao_exige_motivo_e_nao_altera_vinculo_atual()
    {
        var (_, codigoA, _) = await api.MotoristaAprovadoAsync();
        var (_, codigoB, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel);
        var admin = await api.ClienteAdminAsync();

        var atual = await SolicitarAsync(responsavel, passageiroId, codigoA);
        await AprovarAsync(admin, atual.Id);
        var troca = await SolicitarAsync(responsavel, passageiroId, codigoB);

        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/vinculos/{troca.Id}/rejeitar", new { motivo = "" }),
            HttpStatusCode.BadRequest);
        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/vinculos/{troca.Id}/rejeitar",
            new { motivo = "Motorista não atende a região." }), HttpStatusCode.OK);

        Assert.Equal(StatusVinculo.REJEITADO, await StatusAsync(troca.Id));
        Assert.Equal(StatusVinculo.APROVADO, await StatusAsync(atual.Id));
        var visto = await responsavel.GetFromJsonAsync<VinculoDto>($"/api/v1/vinculos/{troca.Id}", ApiFactory.Json);
        Assert.Equal("Motorista não atende a região.", visto!.MotivoRejeicao);
    }

    // ---------------------------------------------------------------- troca e encerramento (spec 5.3)

    [Fact]
    public async Task RN07_troca_de_motorista_encerra_o_anterior_na_mesma_transacao()
    {
        var (_, codigoA, _) = await api.MotoristaAprovadoAsync();
        var (_, codigoB, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel);
        var admin = await api.ClienteAdminAsync();

        var atual = await SolicitarAsync(responsavel, passageiroId, codigoA);
        await AprovarAsync(admin, atual.Id);

        Assert.Equal(HttpStatusCode.Conflict, (await responsavel.PostAsJsonAsync("/api/v1/vinculos",
            new { passageiroId, codigoMotorista = codigoA })).StatusCode); // mesmo motorista

        var troca = await SolicitarAsync(responsavel, passageiroId, codigoB);
        var detalhe = await admin.GetFromJsonAsync<VinculoDetalheAdminDto>($"/api/v1/admin/vinculos/{troca.Id}", ApiFactory.Json);
        Assert.True(detalhe!.EhTroca);
        Assert.Equal(atual.Id, detalhe.VinculoAtualDoPassageiro!.Id);

        var aprovado = await AprovarAsync(admin, troca.Id);
        await ApiFactory.Garantir(aprovado, HttpStatusCode.OK);
        Assert.Equal(atual.Id, (await aprovado.Content.ReadFromJsonAsync<VinculoDetalheAdminDto>(ApiFactory.Json))!.VinculoSubstituidoId);

        Assert.Equal(StatusVinculo.ENCERRADO, await StatusAsync(atual.Id));
        Assert.Equal(StatusVinculo.APROVADO, await StatusAsync(troca.Id));

        var historico = await responsavel.GetFromJsonAsync<List<VinculoDto>>($"/api/v1/vinculos/passageiro/{passageiroId}", ApiFactory.Json);
        Assert.Equal(2, historico!.Count); // RN-07: histórico preservado
        var acoes = await api.ComBancoAsync(db => db.Auditorias
            .Where(a => a.EntidadeId == atual.Id.ToString() || a.EntidadeId == troca.Id.ToString())
            .Where(a => a.Entidade == "VinculoMotoristaPassageiro").Select(a => a.Acao).ToListAsync());
        Assert.Contains("TROCA_MOTORISTA_APROVADA", acoes);
        Assert.Contains("VINCULO_ENCERRADO", acoes);
    }

    [Fact]
    public async Task Encerramento_administrativo_exige_motivo_e_libera_nova_solicitacao()
    {
        var (_, codigo, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel);
        var admin = await api.ClienteAdminAsync();
        var vinculo = await SolicitarAsync(responsavel, passageiroId, codigo);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/v1/admin/vinculos/{vinculo.Id}/encerrar",
            new { motivo = "Ainda pendente" })).StatusCode);
        await AprovarAsync(admin, vinculo.Id);

        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/vinculos/{vinculo.Id}/encerrar", new { motivo = "x" }),
            HttpStatusCode.BadRequest);
        await ApiFactory.Garantir(await admin.PostAsJsonAsync($"/api/v1/admin/vinculos/{vinculo.Id}/encerrar",
            new { motivo = "Família mudou de bairro." }), HttpStatusCode.OK);

        var visto = await responsavel.GetFromJsonAsync<VinculoDto>($"/api/v1/vinculos/{vinculo.Id}", ApiFactory.Json);
        Assert.Equal(StatusVinculo.ENCERRADO, visto!.Status);
        Assert.Null(visto.Motorista); // sem vínculo ativo, sem dados do motorista
        await SolicitarAsync(responsavel, passageiroId, codigo);
    }

    [Fact]
    public async Task Desativar_passageiro_cancela_pendente_e_encerra_ativo_liberando_vaga()
    {
        var (_, codigoA, _) = await api.MotoristaAprovadoAsync();
        var (_, codigoB, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel);
        var admin = await api.ClienteAdminAsync();

        var ativo = await SolicitarAsync(responsavel, passageiroId, codigoA);
        await AprovarAsync(admin, ativo.Id);
        var pendente = await SolicitarAsync(responsavel, passageiroId, codigoB);

        await ApiFactory.Garantir(await responsavel.PatchAsync($"/api/v1/passageiros/{passageiroId}/desativar", null), HttpStatusCode.OK);

        Assert.Equal(StatusVinculo.ENCERRADO, await StatusAsync(ativo.Id));
        Assert.Equal(StatusVinculo.CANCELADO, await StatusAsync(pendente.Id));
        var detalhe = await admin.GetFromJsonAsync<VinculoDetalheAdminDto>($"/api/v1/admin/vinculos/{ativo.Id}", ApiFactory.Json);
        Assert.Equal(0, detalhe!.Motorista.VinculosAtivos);

        Assert.Equal(HttpStatusCode.Conflict, (await responsavel.PostAsJsonAsync("/api/v1/vinculos",
            new { passageiroId, codigoMotorista = codigoA })).StatusCode); // inativo
    }

    [Fact]
    public async Task Aprovacao_revalida_a_situacao_do_responsavel()
    {
        var (_, codigo, _) = await api.MotoristaAprovadoAsync();
        var (conta, responsavel) = await api.ResponsavelAprovadoAsync();
        var vinculo = await SolicitarAsync(responsavel, await ApiFactory.PassageiroComEnderecoAsync(responsavel), codigo);
        var admin = await api.ClienteAdminAsync();

        await admin.PostAsJsonAsync($"/api/v1/admin/usuarios/{conta.Id}/bloquear", new { motivo = "Suspeita de fraude" });

        await ApiFactory.Garantir(await AprovarAsync(admin, vinculo.Id), HttpStatusCode.Conflict);
        Assert.Equal(StatusVinculo.PENDENTE, await StatusAsync(vinculo.Id));
    }

    [Fact]
    public async Task Rotas_de_vinculo_respeitam_os_perfis()
    {
        var (_, _, motorista) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await motorista.GetAsync("/api/v1/vinculos")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await responsavel.GetAsync("/api/v1/admin/vinculos")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await responsavel.PostAsync("/api/v1/admin/vinculos/1/aprovar", null)).StatusCode);
    }

    // ---------------------------------------------------------------- capacidade e concorrência (adendo 25.3)

    [Fact]
    public async Task RN05_capacidade_bloqueia_novas_solicitacoes_e_aprovacoes()
    {
        var admin = await api.ClienteAdminAsync();
        var (_, codigo, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var p1 = await ApiFactory.PassageiroComEnderecoAsync(responsavel, "Primeiro");
        var p2 = await ApiFactory.PassageiroComEnderecoAsync(responsavel, "Segundo");
        var p3 = await ApiFactory.PassageiroComEnderecoAsync(responsavel, "Terceiro");

        await DefinirCapacidadeAsync(admin, 1);
        try
        {
            var v1 = await SolicitarAsync(responsavel, p1, codigo);
            var v2 = await SolicitarAsync(responsavel, p2, codigo); // ainda há vaga: nenhum aprovado
            await ApiFactory.Garantir(await AprovarAsync(admin, v1.Id), HttpStatusCode.OK);

            await ApiFactory.Garantir(await AprovarAsync(admin, v2.Id), HttpStatusCode.Conflict);
            Assert.Equal(HttpStatusCode.Conflict, (await responsavel.PostAsJsonAsync("/api/v1/vinculos",
                new { passageiroId = p3, codigoMotorista = codigo })).StatusCode);
        }
        finally
        {
            await DefinirCapacidadeAsync(admin, 20);
        }
    }

    [Fact]
    public async Task Concorrencia_dois_administradores_disputando_a_ultima_vaga()
    {
        var admin1 = await api.ClienteAdminAsync();
        var admin2 = await api.ClienteAdminAsync();
        var (_, codigo, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavelA) = await api.ResponsavelAprovadoAsync();
        var (_, responsavelB) = await api.ResponsavelAprovadoAsync();
        var vA = await SolicitarAsync(responsavelA, await ApiFactory.PassageiroComEnderecoAsync(responsavelA), codigo);
        var vB = await SolicitarAsync(responsavelB, await ApiFactory.PassageiroComEnderecoAsync(responsavelB), codigo);

        await DefinirCapacidadeAsync(admin1, 1);
        try
        {
            var respostas = await Task.WhenAll(AprovarAsync(admin1, vA.Id), AprovarAsync(admin2, vB.Id));

            Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
            var aprovados = await api.ComBancoAsync(db => db.Vinculos.CountAsync(v =>
                (v.Id == vA.Id || v.Id == vB.Id) && v.Status == StatusVinculo.APROVADO));
            Assert.Equal(1, aprovados);
        }
        finally
        {
            await DefinirCapacidadeAsync(admin1, 20);
        }
    }

    [Fact]
    public async Task Concorrencia_duas_solicitacoes_simultaneas_para_o_mesmo_passageiro()
    {
        var (_, codigoA, _) = await api.MotoristaAprovadoAsync();
        var (_, codigoB, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel);

        var respostas = await Task.WhenAll(
            responsavel.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId, codigoMotorista = codigoA }),
            responsavel.PostAsJsonAsync("/api/v1/vinculos", new { passageiroId, codigoMotorista = codigoB }));

        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Concorrencia_cancelamento_durante_aprovacao_tem_um_unico_vencedor()
    {
        var (_, codigo, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var admin = await api.ClienteAdminAsync();

        for (var i = 0; i < 5; i++)
        {
            var vinculo = await SolicitarAsync(responsavel, await ApiFactory.PassageiroComEnderecoAsync(responsavel, $"Corrida {i}"), codigo);
            var respostas = await Task.WhenAll(
                AprovarAsync(admin, vinculo.Id),
                responsavel.PatchAsync($"/api/v1/vinculos/{vinculo.Id}/cancelar", null));

            Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
            var status = await StatusAsync(vinculo.Id);
            Assert.Equal(respostas[0].StatusCode == HttpStatusCode.OK ? StatusVinculo.APROVADO : StatusVinculo.CANCELADO, status);
        }
    }

    [Fact]
    public async Task Concorrencia_desativacao_e_aprovacao_nunca_deixam_vinculo_ativo_em_passageiro_inativo()
    {
        var (_, codigo, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var admin = await api.ClienteAdminAsync();

        for (var i = 0; i < 5; i++)
        {
            var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel, $"Incompativel {i}");
            var vinculo = await SolicitarAsync(responsavel, passageiroId, codigo);

            await Task.WhenAll(
                AprovarAsync(admin, vinculo.Id),
                responsavel.PatchAsync($"/api/v1/passageiros/{passageiroId}/desativar", null));

            var (ativo, aprovados) = await api.ComBancoAsync(async db => (
                await db.Passageiros.Where(p => p.Id == passageiroId).Select(p => p.Ativo).SingleAsync(),
                await db.Vinculos.CountAsync(v => v.PassageiroId == passageiroId && v.Status == StatusVinculo.APROVADO)));
            Assert.False(ativo);
            Assert.Equal(0, aprovados);
        }
    }

    [Fact]
    public async Task Falha_no_meio_da_troca_desfaz_tudo()
    {
        var (_, codigoA, _) = await api.MotoristaAprovadoAsync();
        var (_, codigoB, _) = await api.MotoristaAprovadoAsync();
        var (_, responsavel) = await api.ResponsavelAprovadoAsync();
        var passageiroId = await ApiFactory.PassageiroComEnderecoAsync(responsavel);
        var admin = await api.ClienteAdminAsync();

        var atual = await SolicitarAsync(responsavel, passageiroId, codigoA);
        await AprovarAsync(admin, atual.Id);
        var troca = await SolicitarAsync(responsavel, passageiroId, codigoB);

        // Provoca falha DEPOIS do encerramento do vínculo anterior: a chave de idempotência do evento
        // de aprovação já existe na outbox, então o último SaveChanges viola o índice único.
        await using (var conexao = new SqlConnection(api.ConnectionString))
        {
            await conexao.OpenAsync();
            await using var cmd = new SqlCommand(
                "INSERT INTO dbo.OutboxMensagem (Id, Tipo, Payload, ChaveIdempotencia, DataCriacao, Tentativas) " +
                "VALUES (NEWID(), 'Teste', '{}', @chave, SYSUTCDATETIME(), 0)", conexao);
            cmd.Parameters.AddWithValue("@chave", $"VinculoAprovado:{troca.Id}");
            await cmd.ExecuteNonQueryAsync();
        }

        var resposta = await AprovarAsync(admin, troca.Id);
        Assert.Equal(HttpStatusCode.InternalServerError, resposta.StatusCode);

        Assert.Equal(StatusVinculo.APROVADO, await StatusAsync(atual.Id));
        Assert.Equal(StatusVinculo.PENDENTE, await StatusAsync(troca.Id));
        var auditoriasDaTroca = await api.ComBancoAsync(db => db.Auditorias.CountAsync(a =>
            a.Entidade == "VinculoMotoristaPassageiro" &&
            (a.EntidadeId == atual.Id.ToString() || a.EntidadeId == troca.Id.ToString()) &&
            a.Acao != "VINCULO_APROVADO"));
        Assert.Equal(0, auditoriasDaTroca);
    }
}
