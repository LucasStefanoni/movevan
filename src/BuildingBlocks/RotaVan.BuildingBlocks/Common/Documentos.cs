namespace RotaVan.BuildingBlocks.Common;

public static class Cpf
{
    /// <summary>Remove pontuação. Retorna null se o resultado não tiver 11 dígitos.</summary>
    public static string? Normalizar(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var digitos = new string(valor.Where(char.IsAsciiDigit).ToArray());
        return digitos.Length == 11 ? digitos : null;
    }

    /// <summary>Valida dígitos verificadores. Rejeita sequências repetidas (000..., 111...).</summary>
    public static bool EhValido(string? valor)
    {
        var cpf = Normalizar(valor);
        if (cpf is null || cpf.Distinct().Count() == 1) return false;

        int Digito(int tamanho)
        {
            var soma = 0;
            for (var i = 0; i < tamanho; i++)
                soma += (cpf[i] - '0') * (tamanho + 1 - i);
            var resto = soma % 11;
            return resto < 2 ? 0 : 11 - resto;
        }

        return Digito(9) == cpf[9] - '0' && Digito(10) == cpf[10] - '0';
    }
}

/// <summary>Celular brasileiro: DDD (11–99) + 9 + 8 dígitos. Aceita máscara e prefixo +55.</summary>
public static class Celular
{
    public static string? Normalizar(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var digitos = new string(valor.Where(char.IsAsciiDigit).ToArray());
        if (digitos.Length == 13 && digitos.StartsWith("55")) digitos = digitos[2..];
        if (digitos.Length != 11) return null;
        if (digitos[0] == '0' || digitos[1] == '0' || digitos[2] != '9') return null;
        return digitos;
    }

    public static bool EhValido(string? valor) => Normalizar(valor) is not null;
}

public static class Email
{
    public static string Normalizar(string email) => email.Trim().ToUpperInvariant();

    public static bool EhValido(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254) return false;
        try
        {
            var endereco = new System.Net.Mail.MailAddress(email.Trim());
            return endereco.Address == email.Trim() && endereco.Host.Contains('.');
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
