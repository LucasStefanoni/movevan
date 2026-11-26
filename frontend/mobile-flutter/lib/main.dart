import 'package:material_ui/material_ui.dart';

import 'config.dart';
import 'core/api.dart';
import 'core/rotavan_api.dart';
import 'core/sessao.dart';
import 'core/tempo_real.dart';
import 'gps/rastreador.dart';
import 'mapa/carregar_mapa.dart';
import 'ui/app.dart';
import 'ui/servicos.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  await carregarMapa(Config.mapsApiKey);

  final cliente = ApiClient(baseUrl: Config.apiBaseUrl, armazenamento: ArmazenamentoSeguro());
  final api = RotaVanApi(cliente);
  final sessao = Sessao(cliente, api);
  final servicos = Servicos(
    sessao: sessao,
    api: api,
    rastreador: Rastreador(api),
    tempoReal: TempoReal(() => sessao.accessToken),
  );

  runApp(RotaVanApp(servicos: servicos));
  await sessao.restaurar();
}
