using RotaVan.Api.Modules.Identity.Domain;

namespace RotaVan.Api.Modules.Identity.Application;

public sealed record RegistrarRequest(
    TipoUsuario? TipoUsuario,
    string? NomeCompleto,
    string? Email,
    string? Cpf,
    string? Senha,
    IReadOnlyList<long>? DocumentosAceitos);

public sealed record RegistroResponse(long Id, TipoUsuario TipoUsuario, StatusCadastro StatusCadastro);

public sealed record LoginRequest(string? Email, string? Senha, string? Dispositivo);

public sealed record RefreshRequest(string? RefreshToken, string? Dispositivo);

public sealed record TokensResponse(
    string AccessToken,
    DateTime AccessTokenExpiraEm,
    string RefreshToken,
    DateTime RefreshTokenExpiraEm,
    TipoUsuario TipoUsuario,
    StatusCadastro StatusCadastro);

public sealed record EsqueciSenhaRequest(string? Email);

public sealed record RedefinirSenhaRequest(string? Token, string? NovaSenha);

public sealed record PerfilDto(
    long Id,
    string NomeCompleto,
    string Email,
    string Cpf,
    TipoUsuario TipoUsuario,
    StatusCadastro StatusCadastro,
    string? MotivoReprovacao,
    DateTime DataCadastro,
    string? CodigoMotorista);

public sealed record AtualizarPerfilRequest(string? NomeCompleto);

/// <summary>Contexto da requisição usado em registros de sessão e aceite.</summary>
public sealed record ContextoCliente(string? Ip, string? Dispositivo);
