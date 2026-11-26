namespace RotaVan.Api.Modules.Identity.Domain;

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

    public Usuario(string nomeCompleto, string email, string cpf, string senhaHash, TipoUsuario tipo, DateTime agoraUtc)
    {
        NomeCompleto = nomeCompleto.Trim();
        Email = email.Trim();
        EmailNormalizado = RotaVan.BuildingBlocks.Common.Email.Normalizar(email);
        Cpf = cpf;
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
        var admin = new Usuario(nomeCompleto, email, cpf, senhaHash, TipoUsuario.ADMINISTRADOR, agoraUtc)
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

    public void AlterarSenha(string novoHash, DateTime agoraUtc)
    {
        SenhaHash = novoHash;
        DataUltimaAlteracaoSenha = agoraUtc;
    }

    public void AtualizarHashSenha(string novoHash) => SenhaHash = novoHash;

    public void AtualizarNome(string nomeCompleto) => NomeCompleto = nomeCompleto.Trim();
}
