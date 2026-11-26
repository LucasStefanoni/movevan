using Microsoft.EntityFrameworkCore;
using RotaVan.Api.Infrastructure.Persistence;
using RotaVan.Api.Modules.Administration.Application;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.Api.Modules.Location.Domain;
using RotaVan.Api.Modules.Notifications.Application;
using RotaVan.Api.Modules.Notifications.Domain;
using RotaVan.Api.Modules.SchoolTransport.Application;
using RotaVan.Api.Modules.SchoolTransport.Domain;
using RotaVan.BuildingBlocks.Authentication;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.Api.Modules.Location.Application;

/// <summary>
/// Regra ÚNICA de quem pode ver a localização de um motorista (spec 10: "restringir localização a vínculos
/// ativos e sessões autorizadas"): responsável aprovado, com vínculo APROVADO para passageiro ativo e
/// sessão de acompanhamento ABERTA para esse passageiro.
/// </summary>
public interface IAutorizacaoLocalizacao
{
    /// <summary>Responsáveis autorizados → passageiros deles atendidos pelo motorista.</summary>
    Task<IReadOnlyDictionary<long, IReadOnlyList<long>>> DestinatariosAsync(long motoristaId, CancellationToken ct);

    /// <summary>Motorista cuja posição o responsável pode ver para o passageiro, ou null.</summary>
    Task<long?> MotoristaVisivelAsync(long responsavelUsuarioId, long passageiroId, CancellationToken ct);
}

internal sealed class AutorizacaoLocalizacao(AppDbContext db) : IAutorizacaoLocalizacao
{
    private sealed class Autorizado
    {
        public long ResponsavelId { get; init; }
        public long PassageiroId { get; init; }
        public long MotoristaId { get; init; }
    }

    private IQueryable<Autorizado> Autorizados() =>
        from v in db.Vinculos.AsNoTracking()
        join p in db.Passageiros on v.PassageiroId equals p.Id
        join u in db.Usuarios on p.ResponsavelUsuarioId equals u.Id
        where v.Status == StatusVinculo.APROVADO && p.Ativo && u.StatusCadastro == StatusCadastro.APROVADO
              && db.SessoesAcompanhamento.Any(s => s.VinculoId == v.Id &&
                    (s.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA || s.Status == StatusAcompanhamento.ACOMPANHANDO))
        select new Autorizado { ResponsavelId = u.Id, PassageiroId = p.Id, MotoristaId = v.MotoristaId };

    public async Task<IReadOnlyDictionary<long, IReadOnlyList<long>>> DestinatariosAsync(long motoristaId,
        CancellationToken ct)
    {
        var linhas = await Autorizados().Where(a => a.MotoristaId == motoristaId).ToListAsync(ct);
        return linhas.GroupBy(l => l.ResponsavelId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<long>)g.Select(x => x.PassageiroId).Order().ToList());
    }

    public async Task<long?> MotoristaVisivelAsync(long responsavelUsuarioId, long passageiroId, CancellationToken ct) =>
        await Autorizados()
            .Where(a => a.ResponsavelId == responsavelUsuarioId && a.PassageiroId == passageiroId)
            .Select(a => (long?)a.MotoristaId)
            .SingleOrDefaultAsync(ct);
}

/// <summary>Entrega em tempo real (SignalR). Falhas de entrega não desfazem a operação já gravada.</summary>
public interface IPublicadorRastreamento
{
    Task PosicaoAtualizadaAsync(long motoristaId, PontoGps ponto, CancellationToken ct);
    Task CompartilhamentoIniciadoAsync(long motoristaId, DateTime data, CancellationToken ct);
    Task CompartilhamentoEncerradoAsync(long motoristaId, DateTime data, CancellationToken ct);
    /// <summary>TrackingStatusChanged: mudança de estado de uma sessão, enviada só ao responsável dono dela.</summary>
    Task AcompanhamentoAlteradoAsync(long responsavelUsuarioId, AcompanhamentoEvento evento, CancellationToken ct);
}

public interface ICompartilhamentoService
{
    Task<(CompartilhamentoDto Sessao, bool Criada)> IniciarAsync(CancellationToken ct);
    Task<CompartilhamentoDto> ObterAtualAsync(CancellationToken ct);
    Task<EnvioLocalizacoesResponse> EnviarAsync(long sessaoId, EnviarLocalizacoesRequest request, CancellationToken ct);
    Task<CompartilhamentoDto> EncerrarAsync(long sessaoId, CancellationToken ct);
}

/// <summary>Usado pela Administração ao bloquear/desativar um motorista (dentro da transação dela).</summary>
public interface IEncerramentoCompartilhamento
{
    Task<bool> EncerrarPorSuspensaoAsync(long usuarioId, CancellationToken ct);
}

/// <summary>RF-11, RN-10, spec 5.4: sessão de compartilhamento do motorista autenticado.</summary>
internal sealed class CompartilhamentoService(
    AppDbContext db,
    IUsuarioAtual usuario,
    IParametrosSistema parametros,
    IPublicadorRastreamento publicador,
    IOutbox outbox,
    IRelogio relogio,
    RotaVan.Api.Infrastructure.Observabilidade.MetricasRotaVan metricas,
    ILogger<CompartilhamentoService> logger) : ICompartilhamentoService, IEncerramentoCompartilhamento
{
    /// <summary>
    /// Idempotente: se já houver sessão ativa (ex.: app reiniciado), devolve a mesma — retomada do
    /// compartilhamento (adendo 25.4). Iniciar não abre acompanhamentos (RN-12).
    /// </summary>
    public async Task<(CompartilhamentoDto Sessao, bool Criada)> IniciarAsync(CancellationToken ct)
    {
        var motoristaId = await MotoristaIdAsync(ct);
        var agora = relogio.AgoraUtc;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await TravaAplicacao.MotoristaAsync(db, motoristaId, ct);

        var ativa = await db.SessoesCompartilhamento
            .SingleOrDefaultAsync(s => s.MotoristaId == motoristaId && s.Status == StatusCompartilhamento.ATIVA, ct);
        if (ativa is not null)
        {
            await tx.CommitAsync(ct);
            return (await ParaDtoAsync(ativa, ct), false);
        }

        var sessao = new SessaoCompartilhamento(motoristaId, agora);
        db.SessoesCompartilhamento.Add(sessao);
        await db.SaveChangesAsync(ct);
        outbox.Adicionar(TiposEvento.CompartilhamentoIniciado, new { SessaoId = sessao.Id, MotoristaId = motoristaId },
            $"{TiposEvento.CompartilhamentoIniciado}:{sessao.Id}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await Publicar(() => publicador.CompartilhamentoIniciadoAsync(motoristaId, agora, ct));
        return (await ParaDtoAsync(sessao, ct), true);
    }

    public async Task<CompartilhamentoDto> ObterAtualAsync(CancellationToken ct)
    {
        var motoristaId = await MotoristaIdAsync(ct);
        var sessao = await db.SessoesCompartilhamento.AsNoTracking()
                         .SingleOrDefaultAsync(s => s.MotoristaId == motoristaId && s.Status == StatusCompartilhamento.ATIVA, ct)
                     ?? throw new NaoEncontradoException("Nenhum compartilhamento ativo.");
        return await ParaDtoAsync(sessao, ct);
    }

    public async Task<EnvioLocalizacoesResponse> EnviarAsync(long sessaoId, EnviarLocalizacoesRequest request,
        CancellationToken ct)
    {
        var pontos = ValidarFormato(request);
        var motoristaId = await MotoristaIdAsync(ct);
        var agora = relogio.AgoraUtc;
        var limites = new LimitesGps(
            await parametros.ObterInteiroAsync(CatalogoParametros.GpsPrecisaoMaximaMetros, ct),
            await parametros.ObterInteiroAsync(CatalogoParametros.GpsVelocidadeMaximaKmh, ct));

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Serializa envios do mesmo motorista para a checagem de ordem temporal não sofrer corrida.
        await TravaAplicacao.MotoristaAsync(db, motoristaId, ct);

        var sessao = await CarregarDoMotoristaAsync(sessaoId, motoristaId, ct);
        if (!sessao.EstaAtiva) throw new ConflitoException("Compartilhamento encerrado. Inicie um novo compartilhamento.");

        var ultimo = sessao.DataUltimaCaptura is { } captura
            ? new PontoGps(-1, sessao.UltimaLatitude!.Value, sessao.UltimaLongitude!.Value, sessao.UltimaPrecisaoMetros, captura)
            : null;
        var avaliacoes = FiltroGps.Avaliar(pontos, ultimo, sessao.DataInicio, agora, limites);
        var aceitos = avaliacoes.Where(a => a.Aceito).Select(a => a.Ponto).OrderBy(p => p.CapturaUtc).ToList();

        foreach (var p in aceitos)
            db.Localizacoes.Add(new LocalizacaoMotorista(sessao.Id, p.Latitude, p.Longitude, p.PrecisaoMetros, p.CapturaUtc, agora));

        var maisRecente = aceitos.LastOrDefault();
        IReadOnlyList<SessaoQueComecouAAcompanhar> ativadas = [];
        if (maisRecente is not null)
        {
            sessao.RegistrarUltimaPosicao(maisRecente.Latitude, maisRecente.Longitude, maisRecente.PrecisaoMetros,
                maisRecente.CapturaUtc, agora);
            var limiteFresco = TimeSpan.FromSeconds(
                await parametros.ObterInteiroAsync(CatalogoParametros.GpsDesatualizadoSegundos, ct));
            if (agora - maisRecente.CapturaUtc <= limiteFresco)
                ativadas = await AtualizarAcompanhamentosAsync(motoristaId, maisRecente.CapturaUtc, ct);
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        if (maisRecente is not null)
            await Publicar(() => publicador.PosicaoAtualizadaAsync(motoristaId, maisRecente, ct));
        foreach (var a in ativadas)
            await Publicar(() => publicador.AcompanhamentoAlteradoAsync(a.ResponsavelId,
                new AcompanhamentoEvento(a.SessaoId, a.PassageiroId, StatusAcompanhamento.ACOMPANHANDO, null), ct));

        foreach (var a in avaliacoes)
            metricas.PontosGps.Add(1, new KeyValuePair<string, object?>("resultado", a.Descarte?.ToString() ?? "ACEITO"));

        return new EnvioLocalizacoesResponse(aceitos.Count,
            avaliacoes.Where(a => !a.Aceito).Select(a => new PontoDescartadoDto(a.Ponto.Indice, a.Descarte!.Value)).ToList());
    }

    /// <summary>
    /// Para somente o GPS do motorista (não encerra acompanhamentos, RN-13/RN-20). A última posição fica
    /// disponível como desatualizada (RN-19).
    /// </summary>
    public async Task<CompartilhamentoDto> EncerrarAsync(long sessaoId, CancellationToken ct)
    {
        var motoristaId = await MotoristaIdAsync(ct);
        var agora = relogio.AgoraUtc;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await TravaAplicacao.MotoristaAsync(db, motoristaId, ct);
        var sessao = await CarregarDoMotoristaAsync(sessaoId, motoristaId, ct);
        try
        {
            sessao.Encerrar(MotivoEncerramentoCompartilhamento.MOTORISTA, agora);
        }
        catch (InvalidOperationException ex)
        {
            throw new ConflitoException(ex.Message);
        }
        AdicionarEventoEncerramento(sessao);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await Publicar(() => publicador.CompartilhamentoEncerradoAsync(motoristaId, agora, ct));
        return await ParaDtoAsync(sessao, ct);
    }

    public async Task<bool> EncerrarPorSuspensaoAsync(long usuarioId, CancellationToken ct)
    {
        var sessao = await (
                from s in db.SessoesCompartilhamento
                join m in db.Motoristas on s.MotoristaId equals m.Id
                where m.UsuarioId == usuarioId && s.Status == StatusCompartilhamento.ATIVA
                select s)
            .SingleOrDefaultAsync(ct);
        if (sessao is null) return false;

        sessao.Encerrar(MotivoEncerramentoCompartilhamento.CONTA_SUSPENSA, relogio.AgoraUtc);
        AdicionarEventoEncerramento(sessao);
        return true;
    }

    private sealed record SessaoQueComecouAAcompanhar(long SessaoId, long PassageiroId, long ResponsavelId);

    /// <summary>
    /// Spec 5.5 item 5: com GPS válido, sessões AGUARDANDO_MOTORISTA passam a ACOMPANHANDO; todas as abertas
    /// registram a captura. Update condicional: nunca reabre sessão já finalizada pelo responsável.
    /// </summary>
    private async Task<IReadOnlyList<SessaoQueComecouAAcompanhar>> AtualizarAcompanhamentosAsync(long motoristaId,
        DateTime captura, CancellationToken ct)
    {
        var abertas = db.SessoesAcompanhamento.Where(s =>
            (s.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA || s.Status == StatusAcompanhamento.ACOMPANHANDO) &&
            db.Vinculos.Any(v => v.Id == s.VinculoId && v.MotoristaId == motoristaId));

        var aguardando = await (
                from s in abertas
                join v in db.Vinculos on s.VinculoId equals v.Id
                join p in db.Passageiros on v.PassageiroId equals p.Id
                where s.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA
                select new SessaoQueComecouAAcompanhar(s.Id, p.Id, p.ResponsavelUsuarioId))
            .ToListAsync(ct);

        await abertas.ExecuteUpdateAsync(s => s
            .SetProperty(x => x.DataUltimaLocalizacao, captura)
            .SetProperty(x => x.Status, x => x.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA
                ? StatusAcompanhamento.ACOMPANHANDO
                : x.Status), ct);

        return aguardando;
    }

    private void AdicionarEventoEncerramento(SessaoCompartilhamento sessao) =>
        // RN-19: a Fase 6 usa este evento para notificar responsáveis com sessões em espera.
        outbox.Adicionar(TiposEvento.CompartilhamentoEncerrado,
            new { SessaoId = sessao.Id, sessao.MotoristaId, sessao.MotivoEncerramento },
            $"{TiposEvento.CompartilhamentoEncerrado}:{sessao.Id}");

    private static List<PontoGps> ValidarFormato(EnviarLocalizacoesRequest request)
    {
        var pontos = request.Pontos;
        if (pontos is null || pontos.Count == 0)
            throw new ValidacaoException("pontos", "Envie ao menos um ponto.");
        if (pontos.Count > EnviarLocalizacoesRequest.MaximoPontos)
            throw new ValidacaoException("pontos", $"Máximo de {EnviarLocalizacoesRequest.MaximoPontos} pontos por envio.");

        var erros = new Dictionary<string, string[]>();
        var resultado = new List<PontoGps>();
        for (var i = 0; i < pontos.Count; i++)
        {
            var p = pontos[i];
            var prefixo = $"pontos[{i}].";
            if (p.Latitude is not { } lat || lat is < -90 or > 90) erros[prefixo + "latitude"] = ["Latitude entre -90 e 90."];
            if (p.Longitude is not { } lon || lon is < -180 or > 180) erros[prefixo + "longitude"] = ["Longitude entre -180 e 180."];
            if (p.Latitude == 0 && p.Longitude == 0) erros[prefixo + "latitude"] = ["Coordenada (0,0) inválida."];
            if (p.PrecisaoMetros is < 0 or > 999_999) erros[prefixo + "precisaoMetros"] = ["Precisão inválida."];
            if (p.DataCaptura is null) erros[prefixo + "dataCaptura"] = ["Horário de captura obrigatório."];

            if (!erros.Keys.Any(k => k.StartsWith(prefixo)))
                resultado.Add(new PontoGps(i, Math.Round(p.Latitude!.Value, 7), Math.Round(p.Longitude!.Value, 7),
                    p.PrecisaoMetros is { } prec ? Math.Round(prec, 2) : null, p.DataCaptura!.Value.UtcDateTime));
        }

        if (erros.Count > 0) throw new ValidacaoException(erros);
        return resultado;
    }

    private async Task<long> MotoristaIdAsync(CancellationToken ct) =>
        await db.Motoristas.Where(m => m.UsuarioId == usuario.Id).Select(m => (long?)m.Id).SingleOrDefaultAsync(ct)
        ?? throw new NaoEncontradoException("Motorista não encontrado.");

    /// <summary>A sessão precisa ser do motorista autenticado; de outro motorista é 404.</summary>
    private async Task<SessaoCompartilhamento> CarregarDoMotoristaAsync(long sessaoId, long motoristaId, CancellationToken ct) =>
        await db.SessoesCompartilhamento.SingleOrDefaultAsync(s => s.Id == sessaoId && s.MotoristaId == motoristaId, ct)
        ?? throw new NaoEncontradoException("Compartilhamento não encontrado.");

    private async Task<CompartilhamentoDto> ParaDtoAsync(SessaoCompartilhamento s, CancellationToken ct) =>
        new(s.Id, s.Status, s.DataInicio, s.DataFim, s.MotivoEncerramento,
            await parametros.ObterInteiroAsync(CatalogoParametros.GpsIntervalSeconds, ct), s.DataUltimaCaptura);

    private async Task Publicar(Func<Task> acao)
    {
        try { await acao(); }
        catch (Exception ex) { logger.LogWarning(ex, "Falha ao publicar evento de rastreamento em tempo real."); }
    }
}

public interface ILocalizacaoConsultaService
{
    Task<LocalizacaoMotoristaDto> ObterParaPassageiroAsync(long passageiroId, CancellationToken ct);
}

/// <summary>Leitura da posição do motorista pelo responsável, sempre autorizada no servidor.</summary>
internal sealed class LocalizacaoConsultaService(
    PassageirosDoResponsavel passageiros,
    IUsuarioAtual usuario,
    IAutorizacaoLocalizacao autorizacao,
    IEstadoGpsMotorista estadoGps) : ILocalizacaoConsultaService
{
    public async Task<LocalizacaoMotoristaDto> ObterParaPassageiroAsync(long passageiroId, CancellationToken ct)
    {
        await passageiros.CarregarAsync(passageiroId, ct); // 404 se não for do responsável
        var motoristaId = await autorizacao.MotoristaVisivelAsync(usuario.Id, passageiroId, ct)
                          ?? throw new NaoEncontradoException("Sem acompanhamento aberto para este passageiro.");
        return await estadoGps.ObterAsync(motoristaId, ct);
    }
}

/// <summary>Estado do GPS de um motorista. Não autoriza: o chamador já deve ter aplicado IAutorizacaoLocalizacao.</summary>
public interface IEstadoGpsMotorista
{
    Task<LocalizacaoMotoristaDto> ObterAsync(long motoristaId, CancellationToken ct);
}

internal sealed class EstadoGpsMotorista(AppDbContext db, IParametrosSistema parametros, IRelogio relogio)
    : IEstadoGpsMotorista
{
    public async Task<LocalizacaoMotoristaDto> ObterAsync(long motoristaId, CancellationToken ct)
    {
        // Sessão ativa ou, se parada, a mais recente que ainda tem posição dentro da retenção (RN-19).
        var sessao = await db.SessoesCompartilhamento.AsNoTracking()
            .Where(s => s.MotoristaId == motoristaId &&
                        (s.Status == StatusCompartilhamento.ATIVA || s.UltimaLatitude != null))
            .OrderByDescending(s => s.Status == StatusCompartilhamento.ATIVA)
            .ThenByDescending(s => s.DataInicio)
            .FirstOrDefaultAsync(ct);

        if (sessao is null) return new LocalizacaoMotoristaDto(false, true, null, null, null, null);

        var limite = TimeSpan.FromSeconds(await parametros.ObterInteiroAsync(CatalogoParametros.GpsDesatualizadoSegundos, ct));
        var compartilhando = sessao.EstaAtiva;
        var desatualizada = !compartilhando || sessao.DataUltimaCaptura is null ||
                            relogio.AgoraUtc - sessao.DataUltimaCaptura.Value > limite;

        return new LocalizacaoMotoristaDto(compartilhando, desatualizada, sessao.UltimaLatitude, sessao.UltimaLongitude,
            sessao.UltimaPrecisaoMetros, sessao.DataUltimaCaptura);
    }
}

public sealed record ResultadoLimpezaGps(int LocalizacoesExcluidas, int UltimasPosicoesApagadas, DateTime Limite);

public interface ILimpezaGpsService
{
    Task<ResultadoLimpezaGps> ExecutarAsync(CancellationToken ct);
}

/// <summary>RF-16 / RN-22: remove histórico GPS mais antigo que GPS_RETENTION_DAYS, em lotes.</summary>
internal sealed class LimpezaGpsService(AppDbContext db, IParametrosSistema parametros, IRelogio relogio)
    : ILimpezaGpsService
{
    public const int TamanhoLote = 5000;

    public async Task<ResultadoLimpezaGps> ExecutarAsync(CancellationToken ct)
    {
        var dias = await parametros.ObterInteiroAsync(CatalogoParametros.GpsRetentionDays, ct);
        var limite = relogio.AgoraUtc.AddDays(-dias);

        var total = 0;
        int excluidas;
        do
        {
            excluidas = await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE TOP ({TamanhoLote}) FROM dbo.LocalizacaoMotorista WHERE DataRegistro < {limite}", ct);
            total += excluidas;
        } while (excluidas == TamanhoLote && !ct.IsCancellationRequested);

        // A última posição guardada na sessão também expira: depois da retenção não é exibida.
        var apagadas = await db.SessoesCompartilhamento
            .Where(s => s.UltimaLatitude != null && s.DataUltimoRecebimento < limite)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.UltimaLatitude, (decimal?)null)
                .SetProperty(x => x.UltimaLongitude, (decimal?)null)
                .SetProperty(x => x.UltimaPrecisaoMetros, (decimal?)null)
                .SetProperty(x => x.DataUltimaCaptura, (DateTime?)null)
                .SetProperty(x => x.DataUltimoRecebimento, (DateTime?)null), ct);

        return new ResultadoLimpezaGps(total, apagadas, limite);
    }
}
