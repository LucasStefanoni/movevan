using Microsoft.AspNetCore.Mvc;
using MoveVan.Api.Modules.Legal.Application;

namespace MoveVan.Api.Modules.Legal.Presentation;

/// <summary>Documentos vigentes que o app exibe e cujo aceite é exigido no cadastro.</summary>
[ApiController]
[Route("api/v1/legal/documentos-vigentes")]
public sealed class LegalController(ILegalService legal) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<DocumentoLegalDto>> Listar(CancellationToken ct) => legal.ListarVigentesAsync(ct);
}
