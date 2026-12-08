using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MoveVan.Api.Modules.Legal.Application;
using MoveVan.BuildingBlocks.Authentication;

namespace MoveVan.Api.Modules.Legal.Presentation;

/// <summary>Documentos vigentes que o app exibe e cujo aceite é exigido no cadastro.</summary>
[ApiController]
[Route("api/v1/legal/documentos-vigentes")]
public sealed class LegalController(ILegalService legal) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<DocumentoLegalDto>> Listar(CancellationToken ct) => legal.ListarVigentesAsync(ct);
}

/// <summary>Publicação dos Termos de Uso e da Política de Privacidade (exclusiva do administrador, auditada).</summary>
[ApiController]
[Route("api/v1/admin/documentos-legais")]
[Authorize(Policy = Politicas.Administrador)]
public sealed class AdminDocumentosLegaisController(ILegalAdminService servico) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<DocumentoLegalAdminDto>> Listar(CancellationToken ct) => servico.ListarAsync(ct);

    [HttpPost]
    [ProducesResponseType<DocumentoLegalAdminDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<DocumentoLegalAdminDto>> Publicar(PublicarDocumentoLegalRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await servico.PublicarAsync(request, ct));
}
