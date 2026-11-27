namespace MoveVan.Api.Modules.Identity.Domain;

public enum TipoUsuario
{
    RESPONSAVEL,
    MOTORISTA,
    ADMINISTRADOR
}

public enum StatusCadastro
{
    PENDENTE,
    APROVADO,
    REJEITADO,
    BLOQUEADO,
    DESATIVADO
}

/// <summary>Identidade compartilhada por RESPONSAVEL, MOTORISTA e ADMINISTRADOR.</summary>
public class Usuario
{
    public const int MotivoMinimo = 5;
    public const int MotivoMaximo = 500;

    private Usuario() { }

    public Usuario(string nomeCompleto, string email, string cpf, string? telefone, string senhaHash, TipoUsuario tipo,
        DateTime agoraUtc)
    {
        if (tipo != TipoUsuario.ADMINISTRADOR && string.IsNullOrWhiteSpace(telefone))
            throw new ArgumentException("Telefone é obrigatório para responsável e motorista.", nameof(telefone));

        NomeCompleto = nomeCompleto.Trim();
        Email = email.Trim();
        EmailNormalizado = MoveVan.BuildingBlocks.Common.Email.Normalizar(email);
        Cpf = cpf;
        Telefone = telefone;
        SenhaHash = senhaHash;
        TipoUsuario = tipo;
        StatusCadastro = StatusCadastro.PENDENTE;
        DataCadastro = agoraUtc;
    }

    public long Id { get; private set; }
    public string NomeCompleto { get; private set; } = null!;
    public string Email { get; private set; } = null!;
    public string EmailNormalizado { get; private set; } = null!;
    public string Cpf { get; private set; } = null!;
    /// <summary>Celular com DDD, só dígitos (11). Obrigatório para responsável e motorista.</summary>
    public string? Telefone { get; private set; }
    public string SenhaHash { get; private set; } = null!;
    public TipoUsuario TipoUsuario { get; private set; }
    public StatusCadastro StatusCadastro { get; private set; }
    public DateTime DataCadastro { get; private set; }
    public DateTime? DataAprovacao { get; private set; }
    public long? AprovadoPorUsuarioId { get; private set; }
    public DateTime? DataRejeicao { get; private set; }
    public long? RejeitadoPorUsuarioId { get; private set; }
    public string? MotivoReprovacao { get; private set; }
    public DateTime? DataUltimaAlteracaoSenha { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    /// <summary>Usuário bloqueado ou desativado não pode autenticar.</summary>
    public bool PodeAutenticar => StatusCadastro is not (StatusCadastro.BLOQUEADO or StatusCadastro.DESATIVADO);

    /// <summary>Provisionamento seguro do administrador inicial (nunca por cadastro público).</summary>
    public static Usuario ProvisionarAdministrador(
        string nomeCompleto, string email, string cpf, string senhaHash, DateTime agoraUtc)
    {
        var admin = new Usuario(nomeCompleto, email, cpf, telefone: null, senhaHash, TipoUsuario.ADMINISTRADOR, agoraUtc)
        {
            StatusCadastro = StatusCadastro.APROVADO,
            DataAprovacao = agoraUtc
        };
        return admin;
    }

    /// <summary>RF-02/RF-03: só cadastro PENDENTE pode ser aprovado.</summary>
    public void Aprovar(long administradorId, DateTime agoraUtc)
    {
        if (StatusCadastro != StatusCadastro.PENDENTE)
            throw new InvalidOperationException($"Cadastro com status {StatusCadastro} não pode ser aprovado.");

        StatusCadastro = StatusCadastro.APROVADO;
        DataAprovacao = agoraUtc;
        AprovadoPorUsuarioId = administradorId;
        MotivoReprovacao = null;
    }

    /// <summary>RF-03: rejeição exige motivo.</summary>
    public void Rejeitar(long administradorId, string motivo, DateTime agoraUtc)
    {
        if (StatusCadastro != StatusCadastro.PENDENTE)
            throw new InvalidOperationException($"Cadastro com status {StatusCadastro} não pode ser rejeitado.");

        var motivoLimpo = motivo?.Trim() ?? "";
        if (motivoLimpo.Length is < MotivoMinimo or > MotivoMaximo)
            throw new ArgumentException($"O motivo deve ter entre {MotivoMinimo} e {MotivoMaximo} caracteres.", nameof(motivo));

        StatusCadastro = StatusCadastro.REJEITADO;
        DataRejeicao = agoraUtc;
        RejeitadoPorUsuarioId = administradorId;
        MotivoReprovacao = motivoLimpo;
    }

    /// <summary>
    /// Cadastro rejeitado corrige os dados e volta para PENDENTE, na mesma conta.
    /// A rejeição anterior fica preservada na auditoria.
    /// </summary>
    public void ReenviarCadastro(string nomeCompleto, string cpf, string telefone)
    {
        if (StatusCadastro != StatusCadastro.REJEITADO)
            throw new InvalidOperationException("Somente cadastro rejeitado pode ser reenviado.");

        NomeCompleto = nomeCompleto.Trim();
        Cpf = cpf;
        Telefone = telefone;
        StatusCadastro = StatusCadastro.PENDENTE;
        DataRejeicao = null;
        RejeitadoPorUsuarioId = null;
        MotivoReprovacao = null;
    }

    /// <summary>BLOQUEADO e DESATIVADO têm o mesmo efeito no MVP: a conta não autentica, vínculos são mantidos.</summary>
    public void Suspender(StatusCadastro novoStatus)
    {
        if (novoStatus is not (StatusCadastro.BLOQUEADO or StatusCadastro.DESATIVADO))
            throw new ArgumentException("Use BLOQUEADO ou DESATIVADO.", nameof(novoStatus));
        if (TipoUsuario == TipoUsuario.ADMINISTRADOR)
            throw new InvalidOperationException("Conta de administrador não pode ser suspensa por esta operação.");
        if (StatusCadastro == novoStatus)
            throw new InvalidOperationException($"A conta já está {novoStatus}.");
        if (StatusCadastro == StatusCadastro.DESATIVADO)
            throw new InvalidOperationException("Conta desativada deve ser reativada antes de ser bloqueada.");

        StatusCadastro = novoStatus;
    }

    /// <summary>Volta à situação anterior à suspensão: aprovado, rejeitado ou pendente.</summary>
    public void Reativar()
    {
        if (StatusCadastro is not (StatusCadastro.BLOQUEADO or StatusCadastro.DESATIVADO))
            throw new InvalidOperationException("Somente conta bloqueada ou desativada pode ser reativada.");

        StatusCadastro = DataAprovacao is not null ? StatusCadastro.APROVADO
            : MotivoReprovacao is not null ? StatusCadastro.REJEITADO
            : StatusCadastro.PENDENTE;
    }

    public void AtualizarTelefone(string telefone) => Telefone = telefone;

    public void AlterarSenha(string novoHash, DateTime agoraUtc)
    {
        SenhaHash = novoHash;
        DataUltimaAlteracaoSenha = agoraUtc;
    }

    public void AtualizarHashSenha(string novoHash) => SenhaHash = novoHash;

    public void AtualizarNome(string nomeCompleto) => NomeCompleto = nomeCompleto.Trim();
}
