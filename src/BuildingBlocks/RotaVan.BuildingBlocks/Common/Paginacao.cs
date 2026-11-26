namespace RotaVan.BuildingBlocks.Common;

public sealed record PaginaRequest(int Pagina = 1, int TamanhoPagina = 20)
{
    public const int TamanhoMaximo = 100;

    public int PaginaNormalizada => Pagina < 1 ? 1 : Pagina;
    public int TamanhoNormalizado => TamanhoPagina switch
    {
        < 1 => 20,
        > TamanhoMaximo => TamanhoMaximo,
        _ => TamanhoPagina
    };
    public int Skip => (PaginaNormalizada - 1) * TamanhoNormalizado;
}

public sealed record PaginaResultado<T>(IReadOnlyList<T> Itens, int Pagina, int TamanhoPagina, int Total);

public interface IRelogio
{
    DateTime AgoraUtc { get; }
}

public sealed class RelogioSistema : IRelogio
{
    public DateTime AgoraUtc => DateTime.UtcNow;
}
