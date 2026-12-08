using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Administration.Application;
using MoveVan.Api.Modules.Location.Domain;
using MoveVan.Api.Modules.Notifications.Domain;
using MoveVan.Api.Modules.SchoolTransport.Domain;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.Api.Modules.EtaRouting.Application;

/// <summary>SignalR EtaUpdated, só para o responsável dono da sessão.</summary>
public sealed record EtaAtualizadoEvento(long AcompanhamentoId, long PassageiroId, int? EtaMinutos, DateTime CalculadoEm,
    bool Disponivel);

public interface IPublicadorEta
{
    Task EtaAtualizadoAsync(long responsavelUsuarioId, EtaAtualizadoEvento evento, CancellationToken ct);
}

public sealed record ResultadoCicloEta(int Calculadas, int Indisponiveis, int AlertasCriados);

public interface IEtaService
{
    /// <summary>
    /// Recalcula o ETA das sessões ACOMPANHANDO com GPS atualizado cujo último cálculo passou de ETA_RECALC_SECONDS.
    /// <paramref name="forcar"/> ignora o intervalo (testes e operação manual).
    /// </summary>
    Task<ResultadoCicloEta> RecalcularAsync(bool forcar, CancellationToken ct);
}

/// <summary>RF-13 / RF-14 / RN-16 / RN-24: ETA até o ponto de embarque do snapshot e alertas 10/5/2.</summary>
internal sealed class EtaService(
    AppDbContext db,
    IProvedorRotas provedor,
    ICifraChaveRotas cifra,
    IParametrosSistema parametros,
    IPublicadorEta publicador,
    IRelogio relogio,
    MoveVan.Api.Infrastructure.Observabilidade.MetricasMoveVan metricas,
    ILogger<EtaService> logger) : IEtaService
{
    private sealed record Sessao(long Id, long MotoristaId, long ResponsavelId, long PassageiroId, string Passageiro,
        decimal DestinoLatitude, decimal DestinoLongitude, StatusAcompanhamento Status, int? Eta, DateTime? EtaCalculadoEm,
        int? MenorLimiarAlertado);

    public async Task<ResultadoCicloEta> RecalcularAsync(bool forcar, CancellationToken ct)
    {
        var agora = relogio.AgoraUtc;
        var intervalo = TimeSpan.FromSeconds(await parametros.ObterInteiroAsync(CatalogoParametros.EtaRecalcSeconds, ct));
        var desatualizado = TimeSpan.FromSeconds(await parametros.ObterInteiroAsync(CatalogoParametros.GpsDesatualizadoSegundos, ct));
        var limiares = await parametros.ObterListaInteirosAsync(CatalogoParametros.EtaAlertThresholdsMinutes, ct);

        var sessoes = await (
                from s in db.SessoesAcompanhamento.AsNoTracking()
                join v in db.Vinculos on s.VinculoId equals v.Id
                join p in db.Passageiros on v.PassageiroId equals p.Id
                where s.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA || s.Status == StatusAcompanhamento.ACOMPANHANDO
                select new Sessao(s.Id, v.MotoristaId, p.ResponsavelUsuarioId, p.Id, p.NomeCompleto, s.DestinoLatitude,
                    s.DestinoLongitude, s.Status, s.EtaAtualMinutos, s.EtaCalculadoEm, s.MenorLimiarAlertado))
            .ToListAsync(ct);
        if (sessoes.Count == 0) return new ResultadoCicloEta(0, 0, 0);

        var motoristas = sessoes.Select(s => s.MotoristaId).Distinct().ToList();
        var posicoes = await db.SessoesCompartilhamento.AsNoTracking()
            .Where(c => motoristas.Contains(c.MotoristaId) && c.Status == StatusCompartilhamento.ATIVA && c.DataUltimaCaptura != null)
            .Select(c => new { c.MotoristaId, c.UltimaLatitude, c.UltimaLongitude, c.DataUltimaCaptura })
            .ToDictionaryAsync(c => c.MotoristaId, ct);
        // Chave própria de cada motorista (decisoes.md 2026-12-08): o custo do ETA da van fica na conta Google dele.
        var chaves = await db.ChavesRotasMotorista.AsNoTracking()
            .Where(c => motoristas.Contains(c.MotoristaId))
            .ToDictionaryAsync(c => c.MotoristaId, c => c.ChaveCifrada, ct);

        int calculadas = 0, indisponiveis = 0, alertas = 0;
        foreach (var grupo in sessoes.GroupBy(s => s.MotoristaId))
        {
            var temGps = posicoes.TryGetValue(grupo.Key, out var pos) && agora - pos!.DataUltimaCaptura!.Value <= desatualizado;

            if (!temGps)
            {
                // RN-19/RN-24: GPS parado ou desatualizado interrompe o ETA; nunca manter previsão antiga como válida.
                foreach (var s in grupo.Where(s => s.Eta is not null))
                {
                    await GravarEtaAsync(s.Id, null, agora, ct);
                    await Publicar(s, null, agora, ct);
                    indisponiveis++;
                }
                continue;
            }

            var devidas = grupo.Where(s => s.Status == StatusAcompanhamento.ACOMPANHANDO &&
                                           (forcar || s.EtaCalculadoEm is null || agora - s.EtaCalculadoEm >= intervalo))
                .ToList();
            if (devidas.Count == 0) continue;

            var origem = new Coordenada(pos!.UltimaLatitude!.Value, pos.UltimaLongitude!.Value);
            var chaveMotorista = chaves.TryGetValue(grupo.Key, out var cifrada) ? cifra.Decifrar(cifrada, grupo.Key) : null;
            var resultados = await provedor.CalcularAsync(origem,
                devidas.Select(s => new Coordenada(s.DestinoLatitude, s.DestinoLongitude)).ToList(), chaveMotorista, ct);

            for (var i = 0; i < devidas.Count; i++)
            {
                var s = devidas[i];
                var r = resultados.FirstOrDefault(x => x.Indice == i);
                int? eta = r is { Sucesso: true, DuracaoSegundos: { } seg } ? LimiaresChegada.EmMinutos(seg) : null;

                if (!await GravarEtaAsync(s.Id, eta, agora, ct)) continue; // sessão fechou no meio do ciclo
                if (eta is null) indisponiveis++; else calculadas++;
                metricas.CalculosEta.Add(1, new KeyValuePair<string, object?>("resultado", eta is null ? "indisponivel" : "ok"));

                if (eta is { } minutos && LimiaresChegada.Avaliar(minutos, limiares, s.MenorLimiarAlertado) is { } limiar &&
                    await CriarAlertaAsync(s, limiar, minutos, agora, ct))
                {
                    alertas++;
                    metricas.AlertasChegada.Add(1, new KeyValuePair<string, object?>("limiar", limiar));
                }

                await Publicar(s, eta, agora, ct);
            }
        }

        return new ResultadoCicloEta(calculadas, indisponiveis, alertas);
    }

    /// <summary>Update condicional: nunca escreve em sessão já encerrada.</summary>
    private async Task<bool> GravarEtaAsync(long sessaoId, int? eta, DateTime agora, CancellationToken ct) =>
        await db.SessoesAcompanhamento
            .Where(s => s.Id == sessaoId &&
                        (s.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA || s.Status == StatusAcompanhamento.ACOMPANHANDO))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.EtaAtualMinutos, eta).SetProperty(x => x.EtaCalculadoEm, agora), ct) == 1;

    /// <summary>
    /// Idempotência em duas camadas: o update condicional de MenorLimiarAlertado só passa uma vez por limiar, e a
    /// chave única "ETA:{sessão}:{limiar}" impede duplicata mesmo com dois workers.
    /// </summary>
    private async Task<bool> CriarAlertaAsync(Sessao s, int limiar, int eta, DateTime agora, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var reservado = await db.SessoesAcompanhamento
            .Where(x => x.Id == s.Id &&
                        (x.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA || x.Status == StatusAcompanhamento.ACOMPANHANDO) &&
                        (x.MenorLimiarAlertado == null || x.MenorLimiarAlertado > limiar))
            .ExecuteUpdateAsync(x => x.SetProperty(y => y.MenorLimiarAlertado, limiar), ct);
        if (reservado == 0) return false;

        db.Notificacoes.Add(new Notificacao(s.ResponsavelId, TiposNotificacao.AlertaChegada, "Motorista chegando",
            eta <= 1
                ? $"{s.Passageiro}: o motorista está chegando ao ponto de embarque."
                : $"{s.Passageiro}: o motorista deve chegar em aproximadamente {eta} minutos.",
            $"ETA:{s.Id}:{limiar}", agora, sessaoAcompanhamentoId: s.Id));
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            return false;
        }
    }

    private async Task Publicar(Sessao s, int? eta, DateTime agora, CancellationToken ct)
    {
        try
        {
            await publicador.EtaAtualizadoAsync(s.ResponsavelId,
                new EtaAtualizadoEvento(s.Id, s.PassageiroId, eta, agora, eta is not null), ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao publicar EtaUpdated da sessão {Id}.", s.Id);
        }
    }
}

public interface IEsperaProlongadaService
{
    Task<int> VerificarAsync(CancellationToken ct);
}

/// <summary>
/// RN-21: após WAIT_CONFIRMATION_MINUTES de espera, pergunta uma vez se o responsável quer continuar.
/// Sem resposta, a sessão continua aberta. Responder "continuar" reinicia o prazo.
/// </summary>
internal sealed class EsperaProlongadaService(AppDbContext db, IParametrosSistema parametros, IRelogio relogio)
    : IEsperaProlongadaService
{
    public async Task<int> VerificarAsync(CancellationToken ct)
    {
        var agora = relogio.AgoraUtc;
        var minutos = await parametros.ObterInteiroAsync(CatalogoParametros.WaitConfirmationMinutes, ct);
        var limite = agora.AddMinutes(-minutos);

        var candidatas = await (
                from s in db.SessoesAcompanhamento.AsNoTracking()
                join v in db.Vinculos on s.VinculoId equals v.Id
                join p in db.Passageiros on v.PassageiroId equals p.Id
                where (s.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA || s.Status == StatusAcompanhamento.ACOMPANHANDO)
                      && s.DataConfirmacaoEsperaSolicitada == null && s.DataReferenciaEspera <= limite
                select new { s.Id, s.DataReferenciaEspera, p.ResponsavelUsuarioId, p.NomeCompleto })
            .ToListAsync(ct);

        var criadas = 0;
        foreach (var c in candidatas)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var reservado = await db.SessoesAcompanhamento
                .Where(s => s.Id == c.Id && s.DataConfirmacaoEsperaSolicitada == null &&
                            s.DataReferenciaEspera == c.DataReferenciaEspera &&
                            (s.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA || s.Status == StatusAcompanhamento.ACOMPANHANDO))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.DataConfirmacaoEsperaSolicitada, agora), ct);
            if (reservado == 0) continue;

            db.Notificacoes.Add(new Notificacao(c.ResponsavelUsuarioId, TiposNotificacao.EsperaProlongada,
                "Ainda aguardando o motorista?",
                $"Você está aguardando o motorista de {c.NomeCompleto} há mais de {minutos} minutos. Deseja continuar aguardando?",
                $"ESPERA:{c.Id}:{c.DataReferenciaEspera:yyyyMMddHHmmss}", agora, sessaoAcompanhamentoId: c.Id));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            criadas++;
        }
        return criadas;
    }
}
