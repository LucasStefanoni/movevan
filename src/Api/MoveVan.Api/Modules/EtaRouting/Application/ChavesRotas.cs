using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MoveVan.Api.Infrastructure.Persistence;
using MoveVan.Api.Modules.EtaRouting.Domain;
using MoveVan.BuildingBlocks.Authentication;
using MoveVan.BuildingBlocks.Common;

namespace MoveVan.Api.Modules.EtaRouting.Application;

/// <summary>A chave nunca é devolvida: só se está configurada e os 4 últimos caracteres.</summary>
public sealed record ChaveRotasDto(bool Configurada, string? Final, DateTime? DataAtualizacao);

public sealed record SalvarChaveRotasRequest(string? Chave);

/// <summary>Cifra autenticada da chave, amarrada ao motorista dono (não pode ser copiada para outra linha).</summary>
public interface ICifraChaveRotas
{
    string Cifrar(string chave, long motoristaId);
    /// <summary>Null se o texto não puder ser decifrado (ex.: chave-mestra trocada): o ETA fica indisponível.</summary>
    string? Decifrar(string chaveCifrada, long motoristaId);
}

public enum ResultadoValidacaoChave
{
    Valida,
    /// <summary>Chave inexistente ou revogada.</summary>
    Invalida,
    /// <summary>Chave existe, mas a Routes API não está ativada, faturamento ausente ou restrição bloqueia o servidor.</summary>
    SemPermissao,
    /// <summary>Não foi possível consultar o Google agora (rede/timeout/5xx).</summary>
    Indisponivel
}

/// <summary>Confirma que a chave consegue calcular rotas antes de gravá-la.</summary>
public interface IValidadorChaveRotas
{
    Task<ResultadoValidacaoChave> ValidarAsync(string chave, CancellationToken ct);
}

public static partial class FormatoChaveGoogle
{
    /// <summary>Chaves de API do Google: "AIza" + 35 caracteres [A-Za-z0-9_-].</summary>
    public static bool Valido(string? chave) => chave is not null && Padrao().IsMatch(chave);

    [GeneratedRegex("^AIza[0-9A-Za-z_-]{35}$")]
    private static partial Regex Padrao();
}

public interface IChaveRotasService
{
    Task<ChaveRotasDto> ObterAsync(CancellationToken ct);
    Task<ChaveRotasDto> SalvarAsync(SalvarChaveRotasRequest request, CancellationToken ct);
    Task RemoverAsync(CancellationToken ct);
}

/// <summary>O motorista autenticado cadastra, troca ou remove a própria chave de rotas.</summary>
internal sealed class ChaveRotasService(
    AppDbContext db,
    IUsuarioAtual usuario,
    ICifraChaveRotas cifra,
    IValidadorChaveRotas validador,
    IRelogio relogio) : IChaveRotasService
{
    public const string Campo = "chave";

    public async Task<ChaveRotasDto> ObterAsync(CancellationToken ct)
    {
        var motoristaId = await MotoristaIdAsync(ct);
        var chave = await db.ChavesRotasMotorista.AsNoTracking().SingleOrDefaultAsync(c => c.MotoristaId == motoristaId, ct);
        return ParaDto(chave);
    }

    public async Task<ChaveRotasDto> SalvarAsync(SalvarChaveRotasRequest request, CancellationToken ct)
    {
        var texto = request.Chave?.Trim();
        if (!FormatoChaveGoogle.Valido(texto))
            throw new ValidacaoException(Campo, "Chave inválida. Ela começa com \"AIza\" e tem 39 caracteres.");

        var motoristaId = await MotoristaIdAsync(ct);
        switch (await validador.ValidarAsync(texto!, ct))
        {
            case ResultadoValidacaoChave.Valida:
                break;
            case ResultadoValidacaoChave.Invalida:
                throw new ValidacaoException(Campo, "O Google recusou esta chave. Confira se ela foi copiada inteira.");
            case ResultadoValidacaoChave.SemPermissao:
                throw new ValidacaoException(Campo,
                    "A chave existe, mas não pode calcular rotas. Ative a \"Routes API\" e o faturamento no projeto do " +
                    "Google Cloud e, se a chave tiver restrição de app, permita a Routes API sem restrição de aplicativo.");
            default:
                throw new ValidacaoException(Campo, "Não foi possível verificar a chave com o Google agora. Tente novamente.");
        }

        var agora = relogio.AgoraUtc;
        var cifrada = cifra.Cifrar(texto!, motoristaId);
        var final = texto![^4..];
        var chave = await db.ChavesRotasMotorista.SingleOrDefaultAsync(c => c.MotoristaId == motoristaId, ct);
        if (chave is null)
        {
            chave = new ChaveRotasMotorista(motoristaId, cifrada, final, agora);
            db.ChavesRotasMotorista.Add(chave);
        }
        else
        {
            chave.Substituir(cifrada, final, agora);
        }
        await db.SaveChangesAsync(ct);
        return ParaDto(chave);
    }

    public async Task RemoverAsync(CancellationToken ct)
    {
        var motoristaId = await MotoristaIdAsync(ct);
        await db.ChavesRotasMotorista.Where(c => c.MotoristaId == motoristaId).ExecuteDeleteAsync(ct);
    }

    private async Task<long> MotoristaIdAsync(CancellationToken ct)
    {
        var id = await db.Motoristas.Where(m => m.UsuarioId == usuario.Id).Select(m => m.Id).SingleOrDefaultAsync(ct);
        return id == 0 ? throw new NaoEncontradoException("Motorista não encontrado.") : id;
    }

    private static ChaveRotasDto ParaDto(ChaveRotasMotorista? c) =>
        c is null ? new ChaveRotasDto(false, null, null) : new ChaveRotasDto(true, c.Final, c.DataAtualizacao ?? c.DataCadastro);
}
