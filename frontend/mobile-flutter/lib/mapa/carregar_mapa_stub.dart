import 'package:google_maps_flutter_android/google_maps_flutter_android.dart';
import 'package:google_maps_flutter_platform_interface/google_maps_flutter_platform_interface.dart';

/// Android/iOS: a chave está no AndroidManifest/AppDelegate (configurada pelo build), nada a carregar.
///
/// No Android o mapa usa Hybrid Composition: no modo padrão (Texture Layer) o mapa ficou em branco num
/// aparelho real (só o logo e os botões +/− apareciam), embora funcionasse no emulador. Ver `docs/decisoes.md`.
Future<void> carregarMapa(String chave) async {
  final mapas = GoogleMapsFlutterPlatform.instance;
  if (mapas is GoogleMapsFlutterAndroid) mapas.useAndroidViewSurface = true;
}
