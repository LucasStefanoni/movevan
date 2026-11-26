// Carrega o SDK JavaScript do Google Maps só na web; nas plataformas nativas a chave vai no manifesto.
export 'carregar_mapa_stub.dart' if (dart.library.js_interop) 'carregar_mapa_web.dart';
