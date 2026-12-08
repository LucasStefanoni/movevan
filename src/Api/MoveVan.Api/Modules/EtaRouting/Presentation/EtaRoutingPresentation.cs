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
