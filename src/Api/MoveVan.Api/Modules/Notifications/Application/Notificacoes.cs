using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Observabilidade;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Notifications.Domain;
using MoveVan.Api.Modules.SchoolTransport.Domain;
using MoveVan.BuildingBlocks.Authentication;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.Api.Modules.Notifications.Application;

// ============================================================ contratos

public sealed record NotificacaoDto(long Id, string Tipo, string Titulo, string Mensagem, DateTime DataCriacao,
    DateTime? DataLeitura, long? SessaoAcompanhamentoId);

public sealed record FiltroNotificacoes(bool SomenteNaoLidas = false, int Pagina = 1, int TamanhoPagina = 20);

public sealed record RegistrarDispositivoRequest(string? Token, PlataformaDispositivo? Plataforma);

public sealed record RemoverDispositivoRequest(string? Token);

public sealed record MonitoramentoDto(
    int OutboxPendentes,
    int OutboxComFalha,
    DateTime? OutboxPendenteMaisAntigo,
    int NotificacoesPendentes,
    int NotificacoesComFalha,
    string ProvedorPush,
    string ProvedorRotas);

public enum ResultadoPush
{
    Sucesso,
    /// <summary>Token não existe mais (app desinstalado, token trocado): o dispositivo é desativado.</summary>
    TokenInvalido,
    /// <summary>Indisponibilidade do provedor: a notificação é tentada de novo.</summary>
    FalhaTemporaria
}

/// <summary>Firebase Cloud Messaging (ou simulador). Nunca recebe segredo pela API: só por configuração.</summary>
public interface IEnvioPush
{
    string Nome { get; }
    Task<ResultadoPush> EnviarAsync(string token, string titulo, string mensagem, IReadOnlyDictionary<string, string> dados,
        CancellationToken ct);
}

/// <summary>SignalR NotificationCreated (best-effort; o histórico persistido é a fonte de verdade).</summary>
public interface INotificadorTempoReal
{
    Task NotificacaoCriadaAsync(long usuarioId, NotificacaoDto notificacao, CancellationToken ct);
}

// ============================================================ API do usuário (RF-15)

public interface INotificacaoService
{
    Task<PaginaResultado<NotificacaoDto>> ListarAsync(FiltroNotificacoes filtro, CancellationToken ct);
    Task MarcarLidaAsync(long id, CancellationToken ct);
    Task RegistrarDispositivoAsync(RegistrarDispositivoRequest request, CancellationToken ct);
    Task RemoverDispositivoAsync(RemoverDispositivoRequest request, CancellationToken ct);
}

internal sealed class NotificacaoService(AppDbContext db, IUsuarioAtual usuario, IRelogio relogio) : INotificacaoService
{
    /// <summary>RN-23: só as do usuário autenticado. Histórico sobrevive a logout e troca de aparelho.</summary>
    public async Task<PaginaResultado<NotificacaoDto>> ListarAsync(FiltroNotificacoes filtro, CancellationToken ct)
    {
        var pagina = new PaginaRequest(filtro.Pagina, filtro.TamanhoPagina);
        var query = db.Notificacoes.AsNoTracking().Where(n => n.UsuarioId == usuario.Id);
        if (filtro.SomenteNaoLidas) query = query.Where(n => n.DataLeitura == null);

        var total = await query.CountAsync(ct);
        var itens = await query.OrderByDescending(n => n.DataCriacao).ThenByDescending(n => n.Id)
            .Skip(pagina.Skip).Take(pagina.TamanhoNormalizado)
            .Select(n => new NotificacaoDto(n.Id, n.Tipo, n.Titulo, n.Mensagem, n.DataCriacao, n.DataLeitura,
                n.SessaoAcompanhamentoId))
            .ToListAsync(ct);
        return new PaginaResultado<NotificacaoDto>(itens, pagina.PaginaNormalizada, pagina.TamanhoNormalizado, total);
    }

    public async Task MarcarLidaAsync(long id, CancellationToken ct)
    {
        var notificacao = await db.Notificacoes.SingleOrDefaultAsync(n => n.Id == id && n.UsuarioId == usuario.Id, ct)
                          ?? throw new NaoEncontradoException("Notificação não encontrada.");
        notificacao.MarcarLida(relogio.AgoraUtc);
        await db.SaveChangesAsync(ct);
    }

    public async Task RegistrarDispositivoAsync(RegistrarDispositivoRequest request, CancellationToken ct)
    {
        var token = request.Token?.Trim();
        var erros = new Dictionary<string, string[]>();
        if (string.IsNullOrEmpty(token) || token.Length > 512) erros["token"] = ["Token FCM inválido."];
        if (request.Plataforma is null) erros["plataforma"] = ["Plataforma obrigatória (ANDROID ou IOS)."];
        if (erros.Count > 0) throw new ValidacaoException(erros);

        var agora = relogio.AgoraUtc;
        var existente = await db.Dispositivos.SingleOrDefaultAsync(d => d.TokenFcm == token, ct);
        if (existente is null)
            db.Dispositivos.Add(new DispositivoUsuario(usuario.Id, token!, request.Plataforma!.Value, agora));
        else
            existente.Reatribuir(usuario.Id, request.Plataforma!.Value, agora); // aparelho trocou de conta

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Registro simultâneo do mesmo token: o outro pedido já gravou; nada a fazer.
        }
    }

    /// <summary>Chamado pelo app no logout: o aparelho deixa de receber push desta conta.</summary>
    public async Task RemoverDispositivoAsync(RemoverDispositivoRequest request, CancellationToken ct)
    {
        var token = request.Token?.Trim();
        if (string.IsNullOrEmpty(token)) throw new ValidacaoException("token", "Token obrigatório.");
        var agora = relogio.AgoraUtc;
        await db.Dispositivos.Where(d => d.TokenFcm == token && d.UsuarioId == usuario.Id && d.Ativo)
            .ExecuteUpdateAsync(d => d.SetProperty(x => x.Ativo, false).SetProperty(x => x.DataUltimaAtualizacao, agora), ct);
    }
}

// ============================================================ processamento da outbox (adendo 22)

public interface IProcessadorOutbox
{
    /// <summary>Processa até <paramref name="limite"/> eventos. Retorna quantos foram tratados (sucesso ou falha).</summary>
    Task<int> ProcessarAsync(int limite, CancellationToken ct);
}

internal sealed class ProcessadorOutbox(
    AppDbContext db,
    TradutorEventos tradutor,
    IRelogio relogio,
    MetricasMoveVan metricas,
    ILogger<ProcessadorOutbox> logger) : IProcessadorOutbox
{
    public async Task<int> ProcessarAsync(int limite, CancellationToken ct)
    {
        var tratados = 0;
        while (tratados < limite && !ct.IsCancellationRequested)
        {
            var agora = relogio.AgoraUtc;
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            // UPDLOCK + READPAST: várias instâncias podem processar em paralelo sem pegar o mesmo evento.
            var mensagem = (await db.Outbox.FromSqlInterpolated($"""
                    SELECT TOP (1) * FROM dbo.OutboxMensagem WITH (UPDLOCK, READPAST, ROWLOCK)
                    WHERE DataProcessamento IS NULL AND DataFalha IS NULL
                      AND (ProximaTentativaEm IS NULL OR ProximaTentativaEm <= {agora})
                    ORDER BY DataCriacao
                    """).ToListAsync(ct)).SingleOrDefault();
            if (mensagem is null) break;

            try
            {
                var notificacoes = await tradutor.TraduzirAsync(mensagem, agora, ct);
                var chaves = notificacoes.Select(n => n.ChaveIdempotencia).ToList();
                var existentes = await db.Notificacoes.Where(n => chaves.Contains(n.ChaveIdempotencia))
                    .Select(n => n.ChaveIdempotencia).ToListAsync(ct);
                db.Notificacoes.AddRange(notificacoes.Where(n => !existentes.Contains(n.ChaveIdempotencia)));

                mensagem.MarcarProcessada(agora);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                await tx.RollbackAsync(CancellationToken.None);
                db.ChangeTracker.Clear();
                await RegistrarFalhaAsync(mensagem.Id, ex, agora, ct);
            }
            tratados++;
        }
        return tratados;
    }

    private async Task RegistrarFalhaAsync(Guid id, Exception ex, DateTime agora, CancellationToken ct)
    {
        var mensagem = await db.Outbox.SingleAsync(m => m.Id == id, ct);
        mensagem.RegistrarFalha($"{ex.GetType().Name}: {ex.Message}", agora);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        metricas.FalhasOutbox.Add(1, new KeyValuePair<string, object?>("definitiva", mensagem.DataFalha is not null));

        if (mensagem.DataFalha is not null)
            logger.LogError(ex, "Evento da outbox {Id} ({Tipo}) falhou definitivamente após {Tentativas} tentativas.",
                mensagem.Id, mensagem.Tipo, mensagem.Tentativas);
        else
            logger.LogWarning(ex, "Falha ao processar evento da outbox {Id} ({Tipo}); nova tentativa em {Proxima:o}.",
                mensagem.Id, mensagem.Tipo, mensagem.ProximaTentativaEm);
    }
}

// ============================================================ entrega (FCM + SignalR)

public interface IEntregaNotificacoes
{
    Task<int> EntregarAsync(int limite, CancellationToken ct);
}

internal sealed class EntregaNotificacoes(
    AppDbContext db,
    IEnvioPush push,
    INotificadorTempoReal tempoReal,
    IRelogio relogio,
    MetricasMoveVan metricas,
    ILogger<EntregaNotificacoes> logger) : IEntregaNotificacoes
{
    public async Task<int> EntregarAsync(int limite, CancellationToken ct)
    {
        var tratadas = 0;
        while (tratadas < limite && !ct.IsCancellationRequested)
        {
            var agora = relogio.AgoraUtc;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var notificacao = (await db.Notificacoes.FromSqlInterpolated($"""
                    SELECT TOP (1) * FROM dbo.Notificacao WITH (UPDLOCK, READPAST, ROWLOCK)
                    WHERE StatusEnvio = 'PENDENTE' AND (ProximaTentativaEm IS NULL OR ProximaTentativaEm <= {agora})
                    ORDER BY DataCriacao
                    """).ToListAsync(ct)).SingleOrDefault();
            if (notificacao is null) break;

            await EntregarAsync(notificacao, agora, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            tratadas++;
        }
        return tratadas;
    }

    private async Task EntregarAsync(Notificacao n, DateTime agora, CancellationToken ct)
    {
        // RN-14: alerta de sessão já encerrada não é mais entregue.
        if (n.SessaoAcompanhamentoId is { } sessaoId && TiposNotificacao.DependeDeSessaoAberta(n.Tipo) &&
            !await db.SessoesAcompanhamento.AnyAsync(s => s.Id == sessaoId &&
                (s.Status == StatusAcompanhamento.AGUARDANDO_MOTORISTA || s.Status == StatusAcompanhamento.ACOMPANHANDO), ct))
        {
            n.Descartar("Sessão de acompanhamento encerrada antes da entrega.");
            Registrar("descartada");
            return;
        }

        try
        {
            await tempoReal.NotificacaoCriadaAsync(n.UsuarioId, new NotificacaoDto(n.Id, n.Tipo, n.Titulo, n.Mensagem,
                n.DataCriacao, n.DataLeitura, n.SessaoAcompanhamentoId), ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha no envio em tempo real da notificação {Id}.", n.Id);
        }

        var dispositivos = await db.Dispositivos.Where(d => d.UsuarioId == n.UsuarioId && d.Ativo).ToListAsync(ct);
        var dados = new Dictionary<string, string> { ["notificacaoId"] = n.Id.ToString(), ["tipo"] = n.Tipo };
        if (n.SessaoAcompanhamentoId is { } sid) dados["acompanhamentoId"] = sid.ToString();

        var falhaTemporaria = false;
        foreach (var dispositivo in dispositivos)
        {
            ResultadoPush resultado;
            try { resultado = await push.EnviarAsync(dispositivo.TokenFcm, n.Titulo, n.Mensagem, dados, ct); }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Erro inesperado no push da notificação {Id}.", n.Id);
                resultado = ResultadoPush.FalhaTemporaria;
            }

            if (resultado == ResultadoPush.TokenInvalido) dispositivo.Desativar(agora);
            if (resultado == ResultadoPush.FalhaTemporaria) falhaTemporaria = true;
        }

        // Sem aparelho registrado, a notificação fica no histórico (RF-15) e conta como entregue.
        if (falhaTemporaria) n.RegistrarFalha("Falha temporária no provedor de push.", agora);
        else n.MarcarEnviada(agora);

        Registrar(n.StatusEnvio switch
        {
            StatusEnvioNotificacao.ENVIADA => "enviada",
            StatusEnvioNotificacao.FALHA => "falha",
            _ => "falha_temporaria"
        });
    }

    private void Registrar(string resultado) =>
        metricas.EntregasNotificacao.Add(1, new KeyValuePair<string, object?>("resultado", resultado));
}

// ============================================================ monitoramento

public interface IMonitoramentoService
{
    Task<MonitoramentoDto> ObterAsync(CancellationToken ct);
}

internal sealed class MonitoramentoService(AppDbContext db, IEnvioPush push,
    MoveVan.Api.Modules.EtaRouting.Application.IProvedorRotas rotas) : IMonitoramentoService
{
    public async Task<MonitoramentoDto> ObterAsync(CancellationToken ct) => new(
        await db.Outbox.CountAsync(o => o.DataProcessamento == null && o.DataFalha == null, ct),
        await db.Outbox.CountAsync(o => o.DataFalha != null, ct),
        await db.Outbox.Where(o => o.DataProcessamento == null && o.DataFalha == null)
            .MinAsync(o => (DateTime?)o.DataCriacao, ct),
        await db.Notificacoes.CountAsync(n => n.StatusEnvio == StatusEnvioNotificacao.PENDENTE, ct),
        await db.Notificacoes.CountAsync(n => n.StatusEnvio == StatusEnvioNotificacao.FALHA, ct),
        push.Nome,
        rotas.Nome);
}
