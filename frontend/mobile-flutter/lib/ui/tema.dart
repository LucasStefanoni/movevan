import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:material_ui/material_ui.dart';

import 'servicos.dart';

const _corMarca = Color(0xFF1565C0);

final temaClaro = ThemeData(colorSchemeSeed: _corMarca, brightness: Brightness.light, useMaterial3: true);
final temaEscuro = ThemeData(colorSchemeSeed: _corMarca, brightness: Brightness.dark, useMaterial3: true);

/// Onde a escolha de tema fica gravada no aparelho.
abstract class ArmazenamentoTema {
  Future<String?> ler();
  Future<void> gravar(String valor);
}

/// Usa o mesmo armazenamento seguro do token (evita mais um pacote só para uma preferência).
class ArmazenamentoTemaAparelho implements ArmazenamentoTema {
  static const _chave = 'rotavan.tema';
  final _storage = const FlutterSecureStorage();

  @override
  Future<String?> ler() => _storage.read(key: _chave);

  @override
  Future<void> gravar(String valor) => _storage.write(key: _chave, value: valor);
}

/// Sem armazenamento (testes): a escolha vale só enquanto o app está aberto.
class ArmazenamentoTemaMemoria implements ArmazenamentoTema {
  ArmazenamentoTemaMemoria([this.valor]);

  String? valor;

  @override
  Future<String?> ler() async => valor;

  @override
  Future<void> gravar(String v) async => valor = v;
}

/// Modo claro/escuro escolhido pelo usuário. Até ele escolher, segue o tema do sistema.
class PreferenciaTema extends ChangeNotifier {
  PreferenciaTema([ArmazenamentoTema? armazenamento]) : _armazenamento = armazenamento ?? ArmazenamentoTemaMemoria();

  final ArmazenamentoTema _armazenamento;

  ThemeMode modo = ThemeMode.system;

  Future<void> carregar() async {
    try {
      modo = switch (await _armazenamento.ler()) {
        'escuro' => ThemeMode.dark,
        'claro' => ThemeMode.light,
        _ => ThemeMode.system,
      };
      notifyListeners();
    } catch (_) {
      // Sem acesso ao armazenamento: fica no tema do sistema.
    }
  }

  /// Troca para o oposto do que está na tela agora ([escuroAgora] já resolve o caso "sistema").
  Future<void> alternar({required bool escuroAgora}) async {
    modo = escuroAgora ? ThemeMode.light : ThemeMode.dark;
    notifyListeners();
    try {
      await _armazenamento.gravar(escuroAgora ? 'claro' : 'escuro');
    } catch (_) {
      // A troca vale nesta execução mesmo se não gravar.
    }
  }
}

/// Lua no modo claro (vai para o escuro), sol no modo escuro (volta ao claro).
class BotaoTema extends StatelessWidget {
  const BotaoTema({super.key});

  @override
  Widget build(BuildContext context) {
    final escuro = Theme.of(context).brightness == Brightness.dark;
    return IconButton(
      tooltip: escuro ? 'Modo claro' : 'Modo escuro',
      icon: Icon(escuro ? Icons.light_mode_outlined : Icons.dark_mode_outlined),
      onPressed: () => context.servicos.tema.alternar(escuroAgora: escuro),
    );
  }
}
