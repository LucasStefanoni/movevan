/// Formatação e validação de documentos brasileiros e datas (exibição no horário local do aparelho).
class Fmt {
  const Fmt._();

  static String somenteDigitos(String v) => v.replaceAll(RegExp(r'\D'), '');

  static String cpf(String v) {
    final d = somenteDigitos(v);
    return d.length == 11 ? '${d.substring(0, 3)}.${d.substring(3, 6)}.${d.substring(6, 9)}-${d.substring(9)}' : v;
  }

  static String telefone(String? v) {
    final d = somenteDigitos(v ?? '');
    return d.length == 11 ? '(${d.substring(0, 2)}) ${d.substring(2, 7)}-${d.substring(7)}' : (v ?? '—');
  }

  static String data(DateTime d) => '${_doisDigitos(d.day)}/${_doisDigitos(d.month)}/${d.year}';

  static String dataHora(DateTime d) => '${data(d)} ${_doisDigitos(d.hour)}:${_doisDigitos(d.minute)}';

  static String hora(DateTime d) => '${_doisDigitos(d.hour)}:${_doisDigitos(d.minute)}';

  static String _doisDigitos(int n) => n.toString().padLeft(2, '0');

  /// Mesmo algoritmo do backend (dígitos verificadores; rejeita sequências repetidas).
  static bool cpfValido(String v) {
    final d = somenteDigitos(v);
    if (d.length != 11 || d.split('').toSet().length == 1) return false;
    int digito(int tamanho) {
      var soma = 0;
      for (var i = 0; i < tamanho; i++) {
        soma += int.parse(d[i]) * (tamanho + 1 - i);
      }
      final resto = soma % 11;
      return resto < 2 ? 0 : 11 - resto;
    }

    return digito(9) == int.parse(d[9]) && digito(10) == int.parse(d[10]);
  }

  /// Celular: DDD + 9 + 8 dígitos (como o backend).
  static bool celularValido(String v) {
    var d = somenteDigitos(v);
    if (d.length == 13 && d.startsWith('55')) d = d.substring(2);
    return d.length == 11 && d[0] != '0' && d[1] != '0' && d[2] == '9';
  }

  static bool emailValido(String v) => RegExp(r'^[^@\s]+@[^@\s]+\.[^@\s]+$').hasMatch(v.trim());

  static String? senhaValida(String v) {
    if (v.length < 8) return 'Mínimo de 8 caracteres.';
    if (!v.contains(RegExp(r'[A-Za-zÀ-ÿ]')) || !v.contains(RegExp(r'\d'))) return 'Use letras e números.';
    return null;
  }
}
