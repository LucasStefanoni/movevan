using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MoveVan.Api.Infrastructure.Web;
using MoveVan.Api.Modules.Identity.Application;
using MoveVan.BuildingBlocks.Authentication;

namespace MoveVan.Api.Modules.Identity.Presentation;

[ApiController]
[Route("api/v1/auth")]
[EnableRateLimiting(PoliticasRateLimit.Auth)]
public sealed class AuthController(IAuthService auth) : ControllerBase
{
    /// <summary>RF-01: cadastro de responsável ou motorista (status PENDENTE).</summary>
    [HttpPost("register")]
    [ProducesResponseType<RegistroResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<RegistroResponse>> Registrar(RegistrarRequest request, CancellationToken ct)
    {
        var resultado = await auth.RegistrarAsync(request, HttpContext.ContextoCliente(), ct);
        return Created("/api/v1/me", resultado);
    }

    [HttpPost("login")]
    public Task<TokensResponse> Login(LoginRequest request, CancellationToken ct) =>
        auth.LoginAsync(request, HttpContext.ContextoCliente(), ct);

    [HttpPost("refresh")]
    public Task<TokensResponse> Refresh(RefreshRequest request, CancellationToken ct) =>
        auth.RenovarAsync(request, HttpContext.ContextoCliente(), ct);

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromServices] IUsuarioAtual usuario, CancellationToken ct)
    {
        await auth.LogoutAsync(usuario.Id, usuario.SessaoId, ct);
        return NoContent();
    }

    /// <summary>RF-17: sempre 202, exista ou não a conta.</summary>
    [HttpPost("password/forgot")]
    public async Task<IActionResult> EsqueciSenha(EsqueciSenhaRequest request, CancellationToken ct)
    {
        await auth.SolicitarRecuperacaoSenhaAsync(request, ct);
        return Accepted();
    }

    [HttpPost("password/reset")]
    public async Task<IActionResult> RedefinirSenha(RedefinirSenhaRequest request, CancellationToken ct)
    {
        await auth.RedefinirSenhaAsync(request, ct);
        return NoContent();
    }
}

/// <summary>Perfil do usuário autenticado. Acessível também a cadastros pendentes/rejeitados para exibir o status.</summary>
[ApiController]
[Route("api/v1/me")]
[Authorize]
public sealed class MeController(IPerfilService perfil, IUsuarioAtual usuario) : ControllerBase
{
    [HttpGet]
    public Task<PerfilDto> Obter(CancellationToken ct) => perfil.ObterAsync(usuario.Id, ct);

    [HttpPatch]
    public Task<PerfilDto> Atualizar(AtualizarPerfilRequest request, CancellationToken ct) =>
        perfil.AtualizarAsync(usuario.Id, request, ct);

    /// <summary>Cadastro rejeitado corrige os dados e volta para análise (status PENDENTE).</summary>
    [HttpPost("reenviar-cadastro")]
    public Task<PerfilDto> ReenviarCadastro(ReenviarCadastroRequest request, CancellationToken ct) =>
        perfil.ReenviarCadastroAsync(usuario.Id, request, ct);
}
