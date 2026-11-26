import 'dart:async';
import 'dart:js_interop';

import 'package:web/web.dart' as web;

/// Injeta o script do Google Maps com a chave do `--dart-define` — a chave nunca fica no index.html versionado.
Future<void> carregarMapa(String chave) {
  if (chave.isEmpty) return Future.value();
  final concluido = Completer<void>();
  final script = web.HTMLScriptElement()
    ..src = 'https://maps.googleapis.com/maps/api/js?key=${Uri.encodeComponent(chave)}&language=pt-BR&region=BR'
    ..async = true;
  script.onload = ((web.Event _) => concluido.complete()).toJS;
  script.onerror = ((web.Event _) => concluido.complete()).toJS; // sem mapa, o app segue com o modo coordenadas
  web.document.head!.append(script);
  return concluido.future.timeout(const Duration(seconds: 15), onTimeout: () {});
}
