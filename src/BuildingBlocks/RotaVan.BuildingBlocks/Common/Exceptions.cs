namespace RotaVan.BuildingBlocks.Common;

/// <summary>Erro de negócio previsto. Convertido em ProblemDetails pelo handler global.</summary>
public abstract class AppException(string message, int statusCode, string title) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
}

/// <summary>400 — dados inválidos, com erros por campo.</summary>
public sealed class ValidacaoException : AppException
{
    public IReadOnlyDictionary<string, string[]> Erros { get; }

    public ValidacaoException(IDictionary<string, string[]> erros)
        : base("Um ou mais campos são inválidos.", 400, "Dados inválidos")
        => Erros = new Dictionary<string, string[]>(erros);

    public ValidacaoException(string campo, string mensagem)
        : this(new Dictionary<string, string[]> { [campo] = [mensagem] }) { }
}

/// <summary>404 — registro inexistente ou não acessível ao usuário.</summary>
public sealed class NaoEncontradoException(string message = "Registro não encontrado.")
    : AppException(message, 404, "Não encontrado");

/// <summary>409 — conflito de regra de negócio (estado, unicidade, capacidade).</summary>
public sealed class ConflitoException(string message)
    : AppException(message, 409, "Conflito de negócio");

/// <summary>403 — usuário autenticado sem permissão para a operação.</summary>
public sealed class AcessoNegadoException(string message = "Usuário sem permissão.")
    : AppException(message, 403, "Acesso negado");

/// <summary>401 — credenciais ou token inválidos.</summary>
public sealed class NaoAutenticadoException(string message = "Credenciais inválidas.")
    : AppException(message, 401, "Não autenticado");
