using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RotaVan.Api.Modules.Notifications.Application;
using RotaVan.BuildingBlocks.Authentication;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.Api.Modules.Notifications.Presentation;

/// <summary>
/// RF-15: histórico do usuário autenticado. Aberto também a cadastros pendentes/rejeitados, que recebem as
/// notificações de decisão do cadastro.
/// </summary>
[ApiController]
[Route("api/v1/notificacoes")]
[Authorize]
public sealed class NotificacoesController(INotificacaoService servico) : ControllerBase
{
    [HttpGet]
    public Task<PaginaResultado<NotificacaoDto>> Listar([FromQuery] FiltroNotificacoes filtro, CancellationToken ct) =>
        servico.ListarAsync(filtro, ct);

    [HttpPatch("{id:long}/lida")]
    public async Task<IActionResult> MarcarLida(long id, CancellationToken ct)
    {
        await servico.MarcarLidaAsync(id, ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/v1/dispositivos")]
[Authorize]
public sealed class DispositivosController(INotificacaoService servico) : ControllerBase
{
    /// <summary>Registra ou atualiza o token FCM do aparelho para o usuário autenticado.</summary>
    [HttpPost]
    public async Task<IActionResult> Registrar(RegistrarDispositivoRequest request, CancellationToken ct)
    {
        await servico.RegistrarDispositivoAsync(request, ct);
        return NoContent();
    }

    /// <summary>Chamado no logout: o aparelho para de receber push desta conta.</summary>
    [HttpPost("remover")]
    public async Task<IActionResult> Remover(RemoverDispositivoRequest request, CancellationToken ct)
    {
        await servico.RemoverDispositivoAsync(request, ct);
        return NoContent();
    }
}

/// <summary>Adendo 22: monitoramento de eventos não processados e falhas de entrega.</summary>
[ApiController]
[Route("api/v1/admin/monitoramento")]
[Authorize(Policy = Politicas.Administrador)]
public sealed class AdminMonitoramentoController(IMonitoramentoService servico) : ControllerBase
{
    [HttpGet]
    public Task<MonitoramentoDto> Obter(CancellationToken ct) => servico.ObterAsync(ct);
}
