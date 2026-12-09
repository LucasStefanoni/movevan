using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MoveVan.Api.Modules.EtaRouting.Application;
using MoveVan.BuildingBlocks.Authentication;

namespace MoveVan.Api.Modules.EtaRouting.Presentation;

/// <summary>Chave Google (Routes API) do motorista autenticado, usada na previsão de chegada da van dele.</summary>
[ApiController]
[Route("api/v1/motorista/chave-rotas")]
[Authorize(Policy = Politicas.MotoristaAprovado)]
public sealed class MotoristaChaveRotasController(IChaveRotasService servico) : ControllerBase
{
    [HttpGet]
    public Task<ChaveRotasDto> Obter(CancellationToken ct) => servico.ObterAsync(ct);

    /// <summary>Valida no Google e grava (cria ou substitui). A resposta nunca contém a chave.</summary>
    [HttpPut]
    [RequestSizeLimit(4 * 1024)]
    public Task<ChaveRotasDto> Salvar(SalvarChaveRotasRequest request, CancellationToken ct) => servico.SalvarAsync(request, ct);

    [HttpDelete]
    public async Task<IActionResult> Remover(CancellationToken ct)
    {
        await servico.RemoverAsync(ct);
        return NoContent();
    }
}

/// <summary>O administrador gerencia a chave de rotas de um motorista pelo painel ({id} = usuário do motorista).</summary>
[ApiController]
[Route("api/v1/admin/usuarios/{id:long}/chave-rotas")]
[Authorize(Policy = Politicas.Administrador)]
public sealed class AdminChaveRotasController(IChaveRotasAdminService servico) : ControllerBase
{
    [HttpGet]
    public Task<ChaveRotasDto> Obter(long id, CancellationToken ct) => servico.ObterAsync(id, ct);

    /// <summary>Valida no Google e grava (cria ou substitui), com auditoria. A resposta nunca contém a chave.</summary>
    [HttpPut]
    [RequestSizeLimit(4 * 1024)]
    public Task<ChaveRotasDto> Salvar(long id, SalvarChaveRotasRequest request, CancellationToken ct) =>
        servico.SalvarAsync(id, request, ct);

    [HttpDelete]
    public async Task<IActionResult> Remover(long id, CancellationToken ct)
    {
        await servico.RemoverAsync(id, ct);
        return NoContent();
    }
}
