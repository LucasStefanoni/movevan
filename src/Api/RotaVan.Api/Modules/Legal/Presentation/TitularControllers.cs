using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RotaVan.Api.Modules.Legal.Application;
using RotaVan.Api.Modules.Legal.Domain;
using RotaVan.BuildingBlocks.Authentication;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.Api.Modules.Legal.Presentation;

/// <summary>
/// LGPD art. 18 — direitos do titular. Disponível a qualquer conta autenticada (inclusive pendente/rejeitada),
/// porque os dados já existem desde o cadastro.
/// </summary>
[ApiController]
[Route("api/v1/me")]
[Authorize]
public sealed class TitularController(IDireitosTitularService servico) : ControllerBase
{
    /// <summary>Acesso e portabilidade: todos os dados pessoais do usuário em JSON.</summary>
    [HttpGet("exportacao")]
    public async Task<ActionResult<ExportacaoDadosDto>> Exportar(CancellationToken ct)
    {
        var dados = await servico.ExportarAsync(ct);
        Response.Headers.ContentDisposition = $"attachment; filename=\"rotavan-meus-dados-{dados.GeradoEm:yyyyMMdd}.json\"";
        return dados;
    }

    [HttpGet("solicitacoes-titular")]
    public Task<IReadOnlyList<SolicitacaoTitularDto>> Listar(CancellationToken ct) => servico.ListarSolicitacoesAsync(ct);

    [HttpPost("solicitacoes-titular")]
    [ProducesResponseType<SolicitacaoTitularDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<SolicitacaoTitularDto>> Solicitar(CriarSolicitacaoTitularRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await servico.SolicitarAsync(request, ct));
}

[ApiController]
[Route("api/v1/admin/solicitacoes-titular")]
[Authorize(Policy = Politicas.Administrador)]
public sealed class AdminSolicitacoesTitularController(ISolicitacoesTitularAdminService servico) : ControllerBase
{
    [HttpGet]
    public Task<PaginaResultado<SolicitacaoTitularAdminDto>> Listar([FromQuery] StatusSolicitacaoTitular? status,
        [FromQuery] int pagina = 1, [FromQuery] int tamanhoPagina = 20, CancellationToken ct = default) =>
        servico.ListarAsync(status, pagina, tamanhoPagina, ct);

    [HttpPost("{id:long}/concluir")]
    public Task<SolicitacaoTitularAdminDto> Concluir(long id, ConcluirSolicitacaoTitularRequest request, CancellationToken ct) =>
        servico.ConcluirAsync(id, request, ct);
}
