/// Configuração de build. Valores vêm de `--dart-define-from-file=config/local.json` (fora do git).
/// Nunca coloque chaves no código-fonte (AGENTS.md).
class Config {
  const Config._();

  /// URL da API sem barra final. No emulador Android, `http://10.0.2.2:5053` aponta para o PC.
  static const apiBaseUrl = String.fromEnvironment('API_BASE_URL', defaultValue: 'http://localhost:5053');

  /// Chave da Google Maps Platform (restringir por app/referrer no console do Google).
  static const mapsApiKey = String.fromEnvironment('MAPS_API_KEY');

  static bool get mapaDisponivel => mapsApiKey.isNotEmpty;
}
