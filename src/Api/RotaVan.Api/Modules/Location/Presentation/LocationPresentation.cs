using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using RotaVan.Api.Modules.Location.Application;
using RotaVan.BuildingBlocks.Authentication;

namespace RotaVan.Api.Modules.Location.Presentation;

/// <summary>Spec 8 — Localização: compartilhamento do motorista autenticado.</summary>
[ApiController]
[Route("api/v1/motorista/compartilhamentos")]
[Authorize(Policy = Politicas.MotoristaAprovado)]
public sealed class CompartilhamentosController(ICompartilhamentoService servico) : ControllerBase
{
    /// <summary>Inicia (201) ou retoma a sessão já ativa (200).</summary>
    [HttpPost("iniciar")]
    public async Task<ActionResult<CompartilhamentoDto>> Iniciar(CancellationToken ct)
    {
        var (sessao, criada) = await servico.IniciarAsync(ct);
        return criada ? StatusCode(StatusCodes.Status201Created, sessao) : Ok(sessao);
    }

    [HttpGet("atual")]
    public Task<CompartilhamentoDto> Atual(CancellationToken ct) => servico.ObterAtualAsync(ct);

    [HttpPost("{id:long}/localizacoes")]
    [RequestSizeLimit(16 * 1024)]
    public Task<EnvioLocalizacoesResponse> Enviar(long id, EnviarLocalizacoesRequest request, CancellationToken ct) =>
        servico.EnviarAsync(id, request, ct);

    [HttpPost("{id:long}/encerrar")]
    public Task<CompartilhamentoDto> Encerrar(long id, CancellationToken ct) => servico.EncerrarAsync(id, ct);
}

/// <summary>Posição do motorista do passageiro, para o responsável (estado inicial antes do tempo real).</summary>
[ApiController]
[Route("api/v1/passageiros/{passageiroId:long}/localizacao-motorista")]
[Authorize(Policy = Politicas.ResponsavelAprovado)]
public sealed class LocalizacaoMotoristaController(ILocalizacaoConsultaService servico) : ControllerBase
{
    [HttpGet]
    public Task<LocalizacaoMotoristaDto> Obter(long passageiroId, CancellationToken ct) =>
        servico.ObterParaPassageiroAsync(passageiroId, ct);
}

/// <summary>
/// Hub autenticado. Não expõe métodos para entrar em grupos: o servidor decide os destinatários a cada evento,
/// a partir da identidade validada (spec 8, SignalR). Eventos: LocationUpdated, SharingStarted, SharingStopped.
/// </summary>
[Authorize(Policy = Politicas.Aprovado)]
public sealed class RastreamentoHub(RotaVan.Api.Infrastructure.Observabilidade.MetricasRotaVan metricas) : Hub
{
    public const string Rota = "/hubs/rastreamento";

    public override Task OnConnectedAsync()
    {
        metricas.ConexoesSignalR.Add(1);
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        metricas.ConexoesSignalR.Add(-1);
        return base.OnDisconnectedAsync(exception);
    }
}

public static class EventosRastreamento
{
    public const string LocationUpdated = "LocationUpdated";
    public const string SharingStarted = "SharingStarted";
    public const string SharingStopped = "SharingStopped";
    public const string TrackingStatusChanged = "TrackingStatusChanged";
}
