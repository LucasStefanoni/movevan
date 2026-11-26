using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RotaVan.Api.Modules.Administration.Application;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.BuildingBlocks.Authentication;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.Api.Modules.Administration.Presentation;

[ApiController]
[Route("api/v1/admin")]
[Authorize(Policy = Politicas.Administrador)]
public sealed class AdminCadastrosController(IAprovacaoCadastroService servico) : ControllerBase
{
    [HttpGet("cadastros-pendentes")]
    public Task<PaginaResultado<CadastroResumoDto>> ListarPendentes([FromQuery] FiltroCadastrosPendentes filtro,
        CancellationToken ct) => servico.ListarPendentesAsync(filtro, ct);

    [HttpGet("usuarios")]
    public Task<PaginaResultado<CadastroResumoDto>> ListarUsuarios([FromQuery] FiltroUsuarios filtro, CancellationToken ct) =>
        servico.ListarUsuariosAsync(filtro, ct);

    [HttpGet("usuarios/{id:long}")]
    public Task<CadastroDetalheDto> Obter(long id, CancellationToken ct) => servico.ObterAsync(id, ct);

    [HttpPost("usuarios/{id:long}/aprovar")]
    public Task<DecisaoCadastroResponse> Aprovar(long id, CancellationToken ct) => servico.AprovarAsync(id, ct);

    [HttpPost("usuarios/{id:long}/rejeitar")]
    public Task<DecisaoCadastroResponse> Rejeitar(long id, RejeitarCadastroRequest request, CancellationToken ct) =>
        servico.RejeitarAsync(id, request, ct);

    [HttpPost("usuarios/{id:long}/bloquear")]
    public Task<DecisaoCadastroResponse> Bloquear(long id, AlterarSituacaoContaRequest request, CancellationToken ct) =>
        servico.SuspenderAsync(id, StatusCadastro.BLOQUEADO, request, ct);

    [HttpPost("usuarios/{id:long}/desativar")]
    public Task<DecisaoCadastroResponse> Desativar(long id, AlterarSituacaoContaRequest request, CancellationToken ct) =>
        servico.SuspenderAsync(id, StatusCadastro.DESATIVADO, request, ct);

    [HttpPost("usuarios/{id:long}/reativar")]
    public Task<DecisaoCadastroResponse> Reativar(long id, AlterarSituacaoContaRequest request, CancellationToken ct) =>
        servico.ReativarAsync(id, request, ct);
}

[ApiController]
[Route("api/v1/admin/parametros")]
[Authorize(Policy = Politicas.Administrador)]
public sealed class AdminParametrosController(IParametrosAdminService servico) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<ParametroDto>> Listar(CancellationToken ct) => servico.ListarAsync(ct);

    [HttpPut]
    public Task<IReadOnlyList<ParametroDto>> Atualizar(IReadOnlyList<AtualizarParametroRequest> alteracoes,
        CancellationToken ct) => servico.AtualizarAsync(alteracoes, ct);
}

[ApiController]
[Route("api/v1/admin/auditoria")]
[Authorize(Policy = Politicas.Administrador)]
public sealed class AdminAuditoriaController(IAuditoriaConsultaService servico) : ControllerBase
{
    [HttpGet]
    public Task<PaginaResultado<AuditoriaDto>> Listar([FromQuery] FiltroAuditoria filtro, CancellationToken ct) =>
        servico.ListarAsync(filtro, ct);
}
