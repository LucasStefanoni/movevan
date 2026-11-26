using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RotaVan.Api.Infrastructure.Persistence;
using RotaVan.Api.Modules.Location.Application;
using RotaVan.Api.Modules.Notifications.Application;
using RotaVan.Api.Modules.Notifications.Domain;
using RotaVan.Api.Modules.SchoolTransport.Domain;
using RotaVan.BuildingBlocks.Authentication;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.Api.Modules.SchoolTransport.Application;

public sealed record IniciarAcompanhamentoRequest(long? PassageiroId);

public sealed record DestinoDto(decimal Latitude, decimal Longitude, string EnderecoSnapshot);

/// <summary>
/// Estado de uma sessão de acompanhamento. RN-24: <c>EtaConfiavel</c> só é verdadeiro com ETA calculado e GPS
/// atualizado; nos demais casos o app não deve exibir previsão como confiável.
/// </summary>
public sealed record AcompanhamentoDto(
    long Id,
    long PassageiroId,
    string PassageiroNome,
    long VinculoId,
    StatusAcompanhamento Status,
    MotivoEncerramentoAcompanhamento? MotivoEncerramento,
    DateTime DataInicio,
    DateTime? DataFim,
    DestinoDto Destino,
    LocalizacaoMotoristaDto? Motorista,
    bool GpsDisponivel,
    int? EtaMinutos,
    DateTime? EtaCalculadoEm,
    bool EtaConfiavel,
    DateTime EsperandoDesde,
    DateTime? ConfirmacaoEsperaSolicitadaEm);

public interface IAcompanhamentoService
{
    Task<AcompanhamentoDto> IniciarAsync(IniciarAcompanhamentoRequest request, CancellationToken ct);
    Task<IReadOnlyList<AcompanhamentoDto>> ListarAbertosAsync(CancellationToken ct);
    Task<AcompanhamentoDto> ObterAsync(long id, CancellationToken ct);
    Task<AcompanhamentoDto> RegistrarEmbarqueAsync(long id, CancellationToken ct);
    Task<AcompanhamentoDto> CancelarAsync(long id, CancellationToken ct);
    Task<AcompanhamentoDto> ContinuarEsperaAsync(long id, CancellationToken ct);
}

/// <summary>RF-12, spec 5.5: sessões de acompanhamento do responsável autenticado.</summary>
internal sealed class AcompanhamentoService(
    AppDbContext db,
    PassageirosDoResponsavel passageiros,
    IUsuarioAtual usuario,
    IEstadoGpsMotorista estadoGps,
    Administration.Application.IParametrosSistema parametros,
    IRelogio relogio) : IAcompanhamentoService
{
    /// <summary>
    /// Copia destino e snapshot (RN-17). Se o motorista já envia GPS atualizado, começa ACOMPANHANDO;
    /// senão AGUARDANDO_MOTORISTA, e o app informa indisponibilidade (RN-18). Não inicia o GPS (RN-12).
    /// </summary>
    public async Task<AcompanhamentoDto> IniciarAsync(IniciarAcompanhamentoRequest request, CancellationToken ct)
    {
        if (request.PassageiroId is null) throw new ValidacaoException("passageiroId", "Passageiro obrigatório.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var passageiro = await passageiros.CarregarAsync(request.PassageiroId.Value, ct);
        await TravaAplicacao.PassageiroAsync(db, passageiro.Id, ct);

        if (!passageiro.Ativo) throw new ConflitoException("Passageiro inativo.");
        var vinculo = await db.Vinculos.AsNoTracking()
                          .SingleOrDefaultAsync(v => v.PassageiroId == passageiro.Id && v.Status == StatusVinculo.APROVADO, ct)
                      ?? throw new ConflitoException("Passageiro sem vínculo ativo com motorista.");
        if (passageiro.Endereco is null) throw new ConflitoException("Passageiro sem ponto de embarque cadastrado.");

        if (await db.SessoesAcompanhamento.AnyAsync(s => s.VinculoId == vinculo.Id &&
                (s.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA || s.Status == StatusAcompanhamento.ACOMPANHANDO), ct))
            throw new ConflitoException("Já existe acompanhamento aberto para este passageiro.");

        var gps = await estadoGps.ObterAsync(vinculo.MotoristaId, ct);
        var sessao = new SessaoAcompanhamento(vinculo.Id, passageiro.Endereco.Latitude, passageiro.Endereco.Longitude,
            SessaoAcompanhamento.MontarSnapshot(passageiro.Endereco), gpsDisponivel: !gps.Desatualizada, relogio.AgoraUtc);
        db.SessoesAcompanhamento.Add(sessao);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw new ConflitoException("Já existe acompanhamento aberto para este passageiro.");
        }
        await tx.CommitAsync(ct);

        return await ObterAsync(sessao.Id, ct);
    }

    public async Task<IReadOnlyList<AcompanhamentoDto>> ListarAbertosAsync(CancellationToken ct)
    {
        var ids = await DoResponsavel()
            .Where(x => x.Sessao.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA ||
                        x.Sessao.Status == StatusAcompanhamento.ACOMPANHANDO)
            .OrderBy(x => x.PassageiroNome)
            .Select(x => x.Sessao.Id)
            .ToListAsync(ct);

        var lista = new List<AcompanhamentoDto>(ids.Count);
        foreach (var id in ids) lista.Add(await ObterAsync(id, ct));
        return lista;
    }

    public async Task<AcompanhamentoDto> ObterAsync(long id, CancellationToken ct)
    {
        var x = await DoResponsavel().AsNoTracking().SingleOrDefaultAsync(a => a.Sessao.Id == id, ct)
                ?? throw new NaoEncontradoException("Acompanhamento não encontrado.");
        var s = x.Sessao;

        // Posição do motorista só enquanto a sessão está aberta (spec 10: sessões autorizadas).
        var gps = s.EstaAberta ? await estadoGps.ObterAsync(x.MotoristaId, ct) : null;
        var gpsDisponivel = gps is { Compartilhando: true, Desatualizada: false };

        // RN-24: ETA só é confiável se recente (até 3 ciclos de recálculo) e com GPS atualizado.
        var ciclo = TimeSpan.FromSeconds(await parametros.ObterInteiroAsync(
            Administration.Application.CatalogoParametros.EtaRecalcSeconds, ct));
        var etaRecente = s.EtaCalculadoEm is { } calculado && relogio.AgoraUtc - calculado <= 3 * ciclo;

        return new AcompanhamentoDto(
            s.Id, x.PassageiroId, x.PassageiroNome, s.VinculoId, s.Status, s.MotivoEncerramento, s.DataInicio, s.DataFim,
            new DestinoDto(s.DestinoLatitude, s.DestinoLongitude, s.DestinoEnderecoSnapshot),
            gps, gpsDisponivel,
            s.EtaAtualMinutos, s.EtaCalculadoEm,
            EtaConfiavel: s.EstaAberta && gpsDisponivel && s.EtaAtualMinutos is not null && etaRecente,
            s.DataReferenciaEspera, s.DataConfirmacaoEsperaSolicitada);
    }

    /// <summary>"Já estou a bordo": encerra só esta sessão (RN-13).</summary>
    public Task<AcompanhamentoDto> RegistrarEmbarqueAsync(long id, CancellationToken ct) =>
        AlterarAsync(id, s => s.RegistrarEmbarque(relogio.AgoraUtc), ct);

    /// <summary>RN-14: a confirmação é feita no app; a sessão cancelada não recebe novos alertas.</summary>
    public Task<AcompanhamentoDto> CancelarAsync(long id, CancellationToken ct) =>
        AlterarAsync(id, s => s.Cancelar(relogio.AgoraUtc), ct);

    /// <summary>RN-21: resposta à pergunta "deseja continuar aguardando?".</summary>
    public Task<AcompanhamentoDto> ContinuarEsperaAsync(long id, CancellationToken ct) =>
        AlterarAsync(id, s => s.ContinuarEspera(relogio.AgoraUtc), ct);

    private async Task<AcompanhamentoDto> AlterarAsync(long id, Action<SessaoAcompanhamento> acao, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var passageiroId = await DoResponsavel().Where(x => x.Sessao.Id == id).Select(x => (long?)x.PassageiroId)
                               .SingleOrDefaultAsync(ct)
                           ?? throw new NaoEncontradoException("Acompanhamento não encontrado.");
        // Serializa ações sobre o mesmo passageiro (ex.: embarque e cancelamento simultâneos).
        await TravaAplicacao.PassageiroAsync(db, passageiroId, ct);

        var sessao = await db.SessoesAcompanhamento.SingleAsync(s => s.Id == id, ct);
        try { acao(sessao); }
        catch (InvalidOperationException ex) { throw new ConflitoException(ex.Message); }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await ObterAsync(id, ct);
    }

    private sealed class Linha
    {
        public SessaoAcompanhamento Sessao { get; init; } = null!;
        public long PassageiroId { get; init; }
        public string PassageiroNome { get; init; } = null!;
        public long MotoristaId { get; init; }
    }

    /// <summary>Sessões de passageiros do responsável do JWT; de outro responsável é 404.</summary>
    private IQueryable<Linha> DoResponsavel() =>
        from s in db.SessoesAcompanhamento
        join v in db.Vinculos on s.VinculoId equals v.Id
        join p in db.Passageiros on v.PassageiroId equals p.Id
        where p.ResponsavelUsuarioId == usuario.Id
        select new Linha { Sessao = s, PassageiroId = p.Id, PassageiroNome = p.NomeCompleto, MotoristaId = v.MotoristaId };
}

/// <summary>
/// Encerramento de sessões por eventos de outros fluxos (vínculo encerrado, troca, passageiro desativado,
/// responsável suspenso). Roda dentro da transação do chamador; grava evento na outbox para a Fase 6.
/// </summary>
public interface IEncerramentoAcompanhamento
{
    Task<int> EncerrarDoVinculoAsync(long vinculoId, MotivoEncerramentoAcompanhamento motivo, CancellationToken ct);
    Task<int> EncerrarDoResponsavelAsync(long responsavelUsuarioId, MotivoEncerramentoAcompanhamento motivo, CancellationToken ct);
}

internal sealed class EncerramentoAcompanhamento(AppDbContext db, IOutbox outbox, IRelogio relogio)
    : IEncerramentoAcompanhamento
{
    public async Task<int> EncerrarDoVinculoAsync(long vinculoId, MotivoEncerramentoAcompanhamento motivo, CancellationToken ct) =>
        await EncerrarAsync(Abertas().Where(s => s.VinculoId == vinculoId), motivo, ct);

    public async Task<int> EncerrarDoResponsavelAsync(long responsavelUsuarioId, MotivoEncerramentoAcompanhamento motivo,
        CancellationToken ct) =>
        await EncerrarAsync(
            from s in Abertas()
            join v in db.Vinculos on s.VinculoId equals v.Id
            join p in db.Passageiros on v.PassageiroId equals p.Id
            where p.ResponsavelUsuarioId == responsavelUsuarioId
            select s, motivo, ct);

    private IQueryable<SessaoAcompanhamento> Abertas() => db.SessoesAcompanhamento.Where(s =>
        s.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA || s.Status == StatusAcompanhamento.ACOMPANHANDO);

    private async Task<int> EncerrarAsync(IQueryable<SessaoAcompanhamento> query, MotivoEncerramentoAcompanhamento motivo,
        CancellationToken ct)
    {
        var sessoes = await query.ToListAsync(ct);
        foreach (var s in sessoes)
        {
            s.EncerrarPorSistema(motivo, relogio.AgoraUtc);
            outbox.Adicionar(TiposEvento.AcompanhamentoEncerrado,
                new { AcompanhamentoId = s.Id, s.VinculoId, Motivo = motivo },
                $"{TiposEvento.AcompanhamentoEncerrado}:{s.Id}");
        }
        return sessoes.Count;
    }
}
