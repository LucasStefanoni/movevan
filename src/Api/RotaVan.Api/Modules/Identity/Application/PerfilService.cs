using Microsoft.EntityFrameworkCore;
using RotaVan.Api.Infrastructure.Persistence;
using RotaVan.Api.Modules.Administration.Application;
using RotaVan.Api.Modules.Administration.Domain;
using RotaVan.Api.Modules.Identity.Domain;
using RotaVan.BuildingBlocks.Common;

namespace RotaVan.Api.Modules.Identity.Application;

public interface IPerfilService
{
    Task<PerfilDto> ObterAsync(long usuarioId, CancellationToken ct);
    Task<PerfilDto> AtualizarAsync(long usuarioId, AtualizarPerfilRequest request, CancellationToken ct);
}

internal sealed class PerfilService(AppDbContext db) : IPerfilService
{
    public async Task<PerfilDto> ObterAsync(long usuarioId, CancellationToken ct)
    {
        var perfil = await (
                from u in db.Usuarios.AsNoTracking()
                where u.Id == usuarioId
                let codigo = (from m in db.Motoristas
                              join c in db.CodigosMotorista on m.Id equals c.MotoristaId
                              where m.UsuarioId == u.Id
                              select c.Codigo).FirstOrDefault()
                select new PerfilDto(u.Id, u.NomeCompleto, u.Email, u.Cpf, u.TipoUsuario, u.StatusCadastro,
                    u.MotivoReprovacao, u.DataCadastro, codigo))
            .SingleOrDefaultAsync(ct);

        return perfil ?? throw new NaoEncontradoException();
    }

    /// <summary>No MVP só o nome é editável; e-mail e CPF exigem fluxo de verificação ainda não definido.</summary>
    public async Task<PerfilDto> AtualizarAsync(long usuarioId, AtualizarPerfilRequest request, CancellationToken ct)
    {
        var nome = request.NomeCompleto?.Trim() ?? "";
        if (nome.Length is < 3 or > 150)
            throw new ValidacaoException("nomeCompleto", "Nome deve ter entre 3 e 150 caracteres.");

        var usuario = await db.Usuarios.SingleOrDefaultAsync(u => u.Id == usuarioId, ct)
                      ?? throw new NaoEncontradoException();
        usuario.AtualizarNome(nome);
        await db.SaveChangesAsync(ct);
        return await ObterAsync(usuarioId, ct);
    }
}

/// <summary>Cria o administrador inicial por processo de implantação (nunca por cadastro público).</summary>
public interface IProvisionamentoAdmin
{
    Task<long> ProvisionarAsync(string nomeCompleto, string email, string cpf, string senha, CancellationToken ct);
}

internal sealed class ProvisionamentoAdmin(AppDbContext db, IHasherSenha hasher, IAuditoria auditoria, IRelogio relogio)
    : IProvisionamentoAdmin
{
    public async Task<long> ProvisionarAsync(string nomeCompleto, string email, string cpf, string senha,
        CancellationToken ct)
    {
        var erros = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(nomeCompleto) || nomeCompleto.Trim().Length is < 3 or > 150)
            erros["nome"] = ["Nome deve ter entre 3 e 150 caracteres."];
        if (!Email.EhValido(email)) erros["email"] = ["E-mail inválido."];
        if (!Cpf.EhValido(cpf)) erros["cpf"] = ["CPF inválido."];
        if (PoliticaSenha.Validar(senha) is { } erroSenha) erros["senha"] = [erroSenha];
        if (erros.Count > 0) throw new ValidacaoException(erros);

        if (await db.Usuarios.AnyAsync(u => u.TipoUsuario == TipoUsuario.ADMINISTRADOR, ct))
            throw new ConflitoException("Já existe administrador provisionado.");

        var emailNormalizado = Email.Normalizar(email);
        var cpfNormalizado = Cpf.Normalizar(cpf)!;
        if (await db.Usuarios.AnyAsync(u => u.EmailNormalizado == emailNormalizado || u.Cpf == cpfNormalizado, ct))
            throw new ConflitoException("Já existe cadastro com este e-mail ou CPF.");

        var admin = Usuario.ProvisionarAdministrador(nomeCompleto, email, cpfNormalizado, hasher.Gerar(senha),
            relogio.AgoraUtc);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.Usuarios.Add(admin);
        await db.SaveChangesAsync(ct);
        auditoria.Registrar(null, AcoesAuditoria.AdministradorProvisionado, nameof(Usuario), admin.Id.ToString(),
            valoresNovos: new { admin.Email, admin.TipoUsuario, admin.StatusCadastro });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return admin.Id;
    }
}
