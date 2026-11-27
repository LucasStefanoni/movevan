using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.Administration.Application;
using MoveVan.Api.Modules.Administration.Domain;
using MoveVan.Api.Modules.Identity.Domain;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.Api.Modules.Identity.Application;

public interface IPerfilService
{
    Task<PerfilDto> ObterAsync(long usuarioId, CancellationToken ct);
    Task<PerfilDto> AtualizarAsync(long usuarioId, AtualizarPerfilRequest request, CancellationToken ct);
    Task<PerfilDto> ReenviarCadastroAsync(long usuarioId, ReenviarCadastroRequest request, CancellationToken ct);
}

internal sealed class PerfilService(AppDbContext db, IAuditoria auditoria) : IPerfilService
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
                select new PerfilDto(u.Id, u.NomeCompleto, u.Email, u.Cpf, u.Telefone, u.TipoUsuario,
                    u.StatusCadastro, u.MotivoReprovacao, u.DataCadastro, codigo))
            .SingleOrDefaultAsync(ct);

        return perfil ?? throw new NaoEncontradoException();
    }

    /// <summary>Nome e celular são editáveis; e-mail e CPF exigem fluxo de verificação ainda não definido.</summary>
    public async Task<PerfilDto> AtualizarAsync(long usuarioId, AtualizarPerfilRequest request, CancellationToken ct)
    {
        var erros = new Dictionary<string, string[]>();
        var nome = request.NomeCompleto?.Trim();
        if (nome is not null && nome.Length is < 3 or > 150)
            erros["nomeCompleto"] = ["Nome deve ter entre 3 e 150 caracteres."];
        if (request.Telefone is not null && !Celular.EhValido(request.Telefone))
            erros["telefone"] = ["Celular inválido. Informe DDD e número com 9 dígitos."];
        if (nome is null && request.Telefone is null) erros["perfil"] = ["Informe ao menos um campo."];
        if (erros.Count > 0) throw new ValidacaoException(erros);

        var usuario = await db.Usuarios.SingleOrDefaultAsync(u => u.Id == usuarioId, ct)
                      ?? throw new NaoEncontradoException();
        if (request.Telefone is not null && usuario.TipoUsuario == TipoUsuario.ADMINISTRADOR)
            throw new ValidacaoException("telefone", "Administrador não possui telefone cadastrado.");

        if (nome is not null) usuario.AtualizarNome(nome);
        if (request.Telefone is not null) usuario.AtualizarTelefone(Celular.Normalizar(request.Telefone)!);
        await db.SaveChangesAsync(ct);
        return await ObterAsync(usuarioId, ct);
    }

    /// <summary>Cadastro REJEITADO corrige nome, CPF e celular e volta para PENDENTE.</summary>
    public async Task<PerfilDto> ReenviarCadastroAsync(long usuarioId, ReenviarCadastroRequest request,
        CancellationToken ct)
    {
        var erros = new Dictionary<string, string[]>();
        var nome = request.NomeCompleto?.Trim() ?? "";
        if (nome.Length is < 3 or > 150) erros["nomeCompleto"] = ["Nome deve ter entre 3 e 150 caracteres."];
        if (!Cpf.EhValido(request.Cpf)) erros["cpf"] = ["CPF inválido."];
        if (!Celular.EhValido(request.Telefone))
            erros["telefone"] = ["Celular inválido. Informe DDD e número com 9 dígitos."];
        if (erros.Count > 0) throw new ValidacaoException(erros);

        var usuario = await db.Usuarios.SingleOrDefaultAsync(u => u.Id == usuarioId, ct)
                      ?? throw new NaoEncontradoException();
        if (usuario.StatusCadastro != StatusCadastro.REJEITADO)
            throw new ConflitoException("Somente cadastro rejeitado pode ser reenviado.");

        var cpf = Cpf.Normalizar(request.Cpf)!;
        if (await db.Usuarios.AnyAsync(u => u.Cpf == cpf && u.Id != usuarioId, ct))
            throw new ConflitoException("Já existe cadastro com este CPF.");

        var anterior = new
        {
            usuario.StatusCadastro, usuario.NomeCompleto, usuario.Cpf, usuario.Telefone, usuario.MotivoReprovacao
        };
        usuario.ReenviarCadastro(nome, cpf, Celular.Normalizar(request.Telefone)!);
        auditoria.Registrar(usuario.Id, AcoesAuditoria.CadastroReenviado, nameof(Usuario), usuario.Id.ToString(),
            anterior, new { usuario.StatusCadastro, usuario.NomeCompleto, usuario.Cpf, usuario.Telefone });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflitoException("O cadastro foi alterado por outra operação. Tente novamente.");
        }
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
