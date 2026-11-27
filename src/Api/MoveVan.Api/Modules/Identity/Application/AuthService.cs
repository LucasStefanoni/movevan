using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Administration.Application;
using MoveVan.Api.Modules.Administration.Domain;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.Api.Modules.Legal.Application;
using MoveVan.Api.Modules.SchoolTransport.Domain;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.Api.Modules.Identity.Application;

public interface IAuthService
{
    Task<RegistroResponse> RegistrarAsync(RegistrarRequest request, ContextoCliente cliente, CancellationToken ct);
    Task<TokensResponse> LoginAsync(LoginRequest request, ContextoCliente cliente, CancellationToken ct);
    Task<TokensResponse> RenovarAsync(RefreshRequest request, ContextoCliente cliente, CancellationToken ct);
    Task LogoutAsync(long usuarioId, long sessaoId, CancellationToken ct);
    Task SolicitarRecuperacaoSenhaAsync(EsqueciSenhaRequest request, CancellationToken ct);
    Task RedefinirSenhaAsync(RedefinirSenhaRequest request, CancellationToken ct);
}

internal sealed class AuthService(
    AppDbContext db,
    IHasherSenha hasher,
    IGeradorTokenAcesso geradorToken,
    IParametrosSistema parametros,
    ILegalService legal,
    IAuditoria auditoria,
    IEnvioEmail email,
    IRelogio relogio,
    ILogger<AuthService> logger) : IAuthService
{
    // Hash fixo usado quando o e-mail não existe, para igualar o custo da verificação (anti-enumeração).
    private readonly Lazy<string> _hashFicticio = new(() => hasher.Gerar(Guid.NewGuid().ToString()));

    // ---------------------------------------------------------------- RF-01 / RF-02

    public async Task<RegistroResponse> RegistrarAsync(RegistrarRequest request, ContextoCliente cliente,
        CancellationToken ct)
    {
        var erros = new Dictionary<string, string[]>();
        if (request.TipoUsuario is not (TipoUsuario.RESPONSAVEL or TipoUsuario.MOTORISTA))
            erros["tipoUsuario"] = ["Perfil deve ser RESPONSAVEL ou MOTORISTA."];
        var nome = request.NomeCompleto?.Trim() ?? "";
        if (nome.Length is < 3 or > 150) erros["nomeCompleto"] = ["Nome deve ter entre 3 e 150 caracteres."];
        if (!Email.EhValido(request.Email)) erros["email"] = ["E-mail inválido."];
        if (!Cpf.EhValido(request.Cpf)) erros["cpf"] = ["CPF inválido."];
        if (!Celular.EhValido(request.Telefone)) erros["telefone"] = ["Celular inválido. Informe DDD e número com 9 dígitos."];
        if (PoliticaSenha.Validar(request.Senha) is { } erroSenha) erros["senha"] = [erroSenha];
        if (erros.Count > 0) throw new ValidacaoException(erros);

        var emailNormalizado = Email.Normalizar(request.Email!);
        var cpf = Cpf.Normalizar(request.Cpf)!;
        if (await db.Usuarios.AnyAsync(u => u.EmailNormalizado == emailNormalizado || u.Cpf == cpf, ct))
            throw new ConflitoException("Já existe cadastro com este e-mail ou CPF.");

        var agora = relogio.AgoraUtc;
        var usuario = new Usuario(nome, request.Email!, cpf, Celular.Normalizar(request.Telefone),
            hasher.Gerar(request.Senha!), request.TipoUsuario!.Value, agora);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            db.Usuarios.Add(usuario);
            await db.SaveChangesAsync(ct);

            if (usuario.TipoUsuario == TipoUsuario.MOTORISTA)
                db.Motoristas.Add(new Motorista(usuario.Id));

            db.AceitesDocumento.AddRange(
                await legal.CriarAceitesAsync(usuario.Id, request.DocumentosAceitos, cliente.Ip, ct));

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Corrida entre dois cadastros simultâneos com o mesmo e-mail/CPF.
            throw new ConflitoException("Já existe cadastro com este e-mail ou CPF.");
        }

        return new RegistroResponse(usuario.Id, usuario.TipoUsuario, usuario.StatusCadastro);
    }

    // ---------------------------------------------------------------- Login / sessão

    public async Task<TokensResponse> LoginAsync(LoginRequest request, ContextoCliente cliente, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Senha))
            throw new NaoAutenticadoException();

        var emailNormalizado = Email.Normalizar(request.Email);
        var usuario = await db.Usuarios.SingleOrDefaultAsync(u => u.EmailNormalizado == emailNormalizado, ct);

        var resultado = hasher.Verificar(usuario?.SenhaHash ?? _hashFicticio.Value, request.Senha);
        if (usuario is null || resultado == ResultadoVerificacaoSenha.Invalida)
            throw new NaoAutenticadoException();

        if (!usuario.PodeAutenticar)
            throw new AcessoNegadoException("Conta bloqueada ou desativada. Procure o suporte.");

        if (resultado == ResultadoVerificacaoSenha.ValidaPrecisaRehash)
            usuario.AtualizarHashSenha(hasher.Gerar(request.Senha));

        return await CriarSessaoAsync(usuario, cliente with { Dispositivo = request.Dispositivo ?? cliente.Dispositivo },
            sessaoAnterior: null, ct);
    }

    /// <summary>Rotação do refresh token a cada uso, com detecção de reutilização.</summary>
    public async Task<TokensResponse> RenovarAsync(RefreshRequest request, ContextoCliente cliente, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken)) throw new NaoAutenticadoException("Refresh token inválido.");

        var agora = relogio.AgoraUtc;
        var hash = TokenSeguro.Hash(request.RefreshToken);
        var sessao = await db.SessoesAutenticacao.AsNoTracking()
            .SingleOrDefaultAsync(s => s.RefreshTokenHash == hash, ct);

        if (sessao is null) throw new NaoAutenticadoException("Refresh token inválido.");

        if (sessao.RevogadoEm is not null)
        {
            if (sessao.MotivoRevogacao == MotivosRevogacao.Rotacao)
                await TratarReusoAsync(sessao.UsuarioId, sessao.Id, ct);
            throw new NaoAutenticadoException("Refresh token inválido.");
        }

        if (sessao.ExpiraEm <= agora) throw new NaoAutenticadoException("Refresh token expirado.");

        var usuario = await db.Usuarios.SingleAsync(u => u.Id == sessao.UsuarioId, ct);
        if (!usuario.PodeAutenticar)
        {
            await RevogarTodasAsync(usuario.Id, MotivosRevogacao.Administrativo, ct);
            throw new NaoAutenticadoException("Conta bloqueada ou desativada.");
        }

        return await CriarSessaoAsync(usuario, cliente with { Dispositivo = request.Dispositivo ?? sessao.Dispositivo },
            sessao, ct);
    }

    public async Task LogoutAsync(long usuarioId, long sessaoId, CancellationToken ct)
    {
        var agora = relogio.AgoraUtc;
        await db.SessoesAutenticacao
            .Where(s => s.Id == sessaoId && s.UsuarioId == usuarioId && s.RevogadoEm == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.RevogadoEm, agora)
                .SetProperty(x => x.MotivoRevogacao, MotivosRevogacao.Logout), ct);
    }

    private async Task<TokensResponse> CriarSessaoAsync(Usuario usuario, ContextoCliente cliente,
        SessaoAutenticacao? sessaoAnterior, CancellationToken ct)
    {
        var agora = relogio.AgoraUtc;
        var diasRefresh = await parametros.ObterInteiroAsync(CatalogoParametros.RefreshTokenDays, ct);
        var minutosAccess = await parametros.ObterInteiroAsync(CatalogoParametros.AccessTokenMinutes, ct);

        var refreshToken = TokenSeguro.Gerar();
        var novaSessao = new SessaoAutenticacao(usuario.Id, TokenSeguro.Hash(refreshToken), agora,
            agora.AddDays(diasRefresh), cliente.Dispositivo, cliente.Ip);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.SessoesAutenticacao.Add(novaSessao);
        await db.SaveChangesAsync(ct);

        if (sessaoAnterior is not null)
        {
            // Update condicional: se outra requisição já rotacionou este token, nenhuma linha é afetada.
            var linhas = await db.SessoesAutenticacao
                .Where(s => s.Id == sessaoAnterior.Id && s.RevogadoEm == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.RevogadoEm, agora)
                    .SetProperty(x => x.MotivoRevogacao, MotivosRevogacao.Rotacao)
                    .SetProperty(x => x.SubstituidoPorId, novaSessao.Id)
                    .SetProperty(x => x.UltimoUsoEm, agora), ct);

            if (linhas == 0)
            {
                await tx.RollbackAsync(ct);
                db.ChangeTracker.Clear();
                await TratarReusoAsync(usuario.Id, sessaoAnterior.Id, ct);
                throw new NaoAutenticadoException("Refresh token inválido.");
            }
        }

        await tx.CommitAsync(ct);

        var (accessToken, accessExpira) = geradorToken.Gerar(usuario, novaSessao.Id, minutosAccess);
        return new TokensResponse(accessToken, accessExpira, refreshToken, novaSessao.ExpiraEm, usuario.TipoUsuario,
            usuario.StatusCadastro);
    }

    /// <summary>Token já rotacionado foi reapresentado: possível roubo. Revoga todas as sessões do usuário.</summary>
    private async Task TratarReusoAsync(long usuarioId, long sessaoId, CancellationToken ct)
    {
        logger.LogWarning("Reutilização de refresh token detectada. UsuarioId={UsuarioId} SessaoId={SessaoId}",
            usuarioId, sessaoId);
        await RevogarTodasAsync(usuarioId, MotivosRevogacao.ReusoDetectado, ct);
        auditoria.Registrar(usuarioId, AcoesAuditoria.ReusoRefreshToken, nameof(SessaoAutenticacao),
            sessaoId.ToString());
        await db.SaveChangesAsync(ct);
    }

    private Task<int> RevogarTodasAsync(long usuarioId, string motivo, CancellationToken ct)
    {
        var agora = relogio.AgoraUtc;
        return db.SessoesAutenticacao
            .Where(s => s.UsuarioId == usuarioId && s.RevogadoEm == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.RevogadoEm, agora)
                .SetProperty(x => x.MotivoRevogacao, motivo), ct);
    }

    // ---------------------------------------------------------------- RF-17

    /// <summary>Sempre conclui sem erro, para não revelar se o e-mail existe.</summary>
    public async Task SolicitarRecuperacaoSenhaAsync(EsqueciSenhaRequest request, CancellationToken ct)
    {
        if (!Email.EhValido(request.Email)) return;

        var emailNormalizado = Email.Normalizar(request.Email!);
        var usuario = await db.Usuarios.AsNoTracking()
            .SingleOrDefaultAsync(u => u.EmailNormalizado == emailNormalizado, ct);
        if (usuario is null || !usuario.PodeAutenticar) return;

        var agora = relogio.AgoraUtc;
        var minutos = await parametros.ObterInteiroAsync(CatalogoParametros.PasswordResetMinutes, ct);
        var token = TokenSeguro.Gerar();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.TokensRecuperacaoSenha
            .Where(t => t.UsuarioId == usuario.Id && t.DataUtilizacao == null && t.DataInvalidacao == null)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.DataInvalidacao, agora), ct);
        db.TokensRecuperacaoSenha.Add(new TokenRecuperacaoSenha(usuario.Id, TokenSeguro.Hash(token), agora,
            agora.AddMinutes(minutos)));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await email.EnviarAsync(usuario.Email, "Recuperação de senha",
            $"Use o código abaixo para redefinir sua senha. Ele expira em {minutos} minutos e só pode ser usado uma vez.\n\n{token}",
            ct);
    }

    public async Task RedefinirSenhaAsync(RedefinirSenhaRequest request, CancellationToken ct)
    {
        if (PoliticaSenha.Validar(request.NovaSenha) is { } erroSenha)
            throw new ValidacaoException("novaSenha", erroSenha);
        if (string.IsNullOrWhiteSpace(request.Token))
            throw new ValidacaoException("token", "Token inválido ou expirado.");

        var agora = relogio.AgoraUtc;
        var hash = TokenSeguro.Hash(request.Token);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var token = await db.TokensRecuperacaoSenha.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null || !token.EhUtilizavel(agora))
            throw new ValidacaoException("token", "Token inválido ou expirado.");

        // Marca como usado de forma condicional para impedir duas redefinições simultâneas com o mesmo token.
        var linhas = await db.TokensRecuperacaoSenha
            .Where(t => t.Id == token.Id && t.DataUtilizacao == null && t.DataInvalidacao == null)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.DataUtilizacao, agora), ct);
        if (linhas == 0) throw new ValidacaoException("token", "Token inválido ou expirado.");

        var usuario = await db.Usuarios.SingleAsync(u => u.Id == token.UsuarioId, ct);
        if (!usuario.PodeAutenticar) throw new ValidacaoException("token", "Token inválido ou expirado.");

        usuario.AlterarSenha(hasher.Gerar(request.NovaSenha!), agora);
        await RevogarTodasAsync(usuario.Id, MotivosRevogacao.TrocaSenha, ct);
        auditoria.Registrar(usuario.Id, AcoesAuditoria.SenhaRedefinida, nameof(Usuario), usuario.Id.ToString());

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
