namespace RotaVan.Api.Modules.SchoolTransport.Domain;

/// <summary>Um registro de motorista para cada usuário MOTORISTA (criado junto com o cadastro).</summary>
public class Motorista
{
    private Motorista() { }

    public Motorista(long usuarioId) => UsuarioId = usuarioId;

    public long Id { get; private set; }
    public long UsuarioId { get; private set; }
    /// <summary>Preenchida quando o código de 4 dígitos é gerado na aprovação.</summary>
    public DateTime? DataLiberacao { get; private set; }
}

/// <summary>
/// RN-09: histórico permanente de códigos. A PK em Codigo impede qualquer reutilização;
/// o código é gerado pela procedure dbo.usp_GerarCodigoMotorista.
/// </summary>
public class CodigoMotoristaHistorico
{
    private CodigoMotoristaHistorico() { }

    public string Codigo { get; private set; } = null!;
    public long MotoristaId { get; private set; }
    public DateTime ReservadoEm { get; private set; }
}
