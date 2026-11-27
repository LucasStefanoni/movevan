import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:geolocator/geolocator.dart';

import '../core/api.dart';
import '../core/movevan_api.dart';
import 'fila_pontos.dart';

enum EstadoRastreador { parado, iniciando, compartilhando, semPermissao, gpsDesligado, erro }

/// Compartilhamento de GPS do motorista (RF-11, spec 5.4 e 11).
/// - Pede permissão explicando o motivo antes (a tela mostra a explicação; aqui só o pedido do sistema).
/// - No Android usa serviço em primeiro plano com notificação fixa, para continuar com a tela bloqueada.
/// - Captura continuamente e envia a cada `intervaloEnvioSegundos` (parâmetro do servidor, 10 s).
/// - Sem conexão, acumula na [FilaPontos] e envia em lote quando a rede volta.
class Rastreador extends ChangeNotifier {
  Rastreador(this._api, {GeolocatorPlatform? geolocator}) : _geo = geolocator ?? GeolocatorPlatform.instance;

  final MoveVanApi _api;
  final GeolocatorPlatform _geo;
  final FilaPontos _fila = FilaPontos();

  StreamSubscription<Position>? _assinatura;
  Timer? _envio;
  int? _sessaoId;
  bool _enviando = false;
  DateTime? _ultimaCapturaUtc;
  Duration _intervaloMinimo = const Duration(seconds: 9);

  EstadoRastreador estado = EstadoRastreador.parado;
  String? mensagem;
  DateTime? ultimoEnvio;
  DateTime? ultimaCaptura;
  double? ultimaPrecisao;

  int get pendentes => _fila.pendentes;
  bool get ativo => estado == EstadoRastreador.compartilhando;

  /// Há sessão aberta no servidor, mesmo que a captura local tenha falhado (permissão/GPS):
  /// a tela precisa oferecer o encerramento, senão a sessão ficaria presa como ATIVA.
  bool get sessaoAberta => _sessaoId != null;

  /// Retoma sessão já aberta no servidor (app reiniciado no meio da rota).
  Future<void> retomarSeAtivo() async {
    try {
      final atual = await _api.compartilhamentoAtual();
      if (atual != null) {
        _sessaoId = atual.id;
        await iniciar();
      }
    } on ApiException {
      // Sem conexão: o motorista inicia manualmente.
    }
  }

  Future<void> iniciar() async {
    if (estado == EstadoRastreador.compartilhando || estado == EstadoRastreador.iniciando) return;
    _definir(EstadoRastreador.iniciando);

    if (!await _geo.isLocationServiceEnabled()) {
      return _definir(EstadoRastreador.gpsDesligado, 'Ative a localização do aparelho para compartilhar.');
    }
    var permissao = await _geo.checkPermission();
    if (permissao == LocationPermission.denied) permissao = await _geo.requestPermission();
    if (permissao == LocationPermission.denied || permissao == LocationPermission.deniedForever) {
      return _definir(EstadoRastreador.semPermissao,
          'Permissão de localização negada. Libere nas configurações do aparelho para compartilhar a rota.');
    }

    try {
      final sessao = await _api.iniciarCompartilhamento();
      _sessaoId = sessao.id;
      _fila.limpar();
      _ultimaCapturaUtc = null;
      _intervaloMinimo = Duration(seconds: sessao.intervaloEnvioSegundos) - const Duration(milliseconds: 500);
      _intervaloEnvio = Duration(seconds: sessao.intervaloEnvioSegundos);
      _ultimoSinalUtc = null;
      _assinatura = _geo.getPositionStream(locationSettings: configuracaoCaptura(sessao.intervaloEnvioSegundos)).listen(_aoCapturar, onError: _aoFalharGps);
      _envio = Timer.periodic(Duration(seconds: sessao.intervaloEnvioSegundos), (_) => enviarPendentes());
      _definir(EstadoRastreador.compartilhando);
    } on ApiException catch (e) {
      _definir(EstadoRastreador.erro, e.mensagem);
    }
  }

  Future<void> parar() async {
    mensagem = null; // avisos da tentativa anterior (ex.: permissão negada) deixam de valer
    await _pararCaptura();
    final sessao = _sessaoId;
    _sessaoId = null;
    if (sessao != null) {
      await enviarPendentes(sessaoId: sessao); // último trecho antes de encerrar
      try {
        await _api.encerrarCompartilhamento(sessao);
      } on ApiException catch (e) {
        if (e.status != 409) mensagem = e.mensagem; // 409 = já encerrado (ex.: conta suspensa)
      }
    }
    _fila.limpar();
    _definir(EstadoRastreador.parado, mensagem);
  }

  static const _prefixoFalhaGps = 'Falha no GPS';
  Duration _intervaloEnvio = const Duration(seconds: 10);
  DateTime? _ultimoSinalUtc;

  /// Erro do sensor só vira aviso se as posições pararam de chegar (mais de 2 intervalos sem sinal).
  /// Soluços isolados (ex.: tempo esgotado entre duas leituras) não são acionáveis e só assustariam o motorista.
  void _aoFalharGps(Object e) {
    final ultimo = _ultimoSinalUtc;
    if (ultimo != null && DateTime.now().toUtc().difference(ultimo) < _intervaloEnvio * 2) return;
    mensagem = '$_prefixoFalhaGps: $e';
    notifyListeners();
  }

  void _aoCapturar(Position p) {
    _ultimoSinalUtc = DateTime.now().toUtc();
    // O GPS voltou: o aviso de falha anterior não vale mais.
    if (mensagem?.startsWith(_prefixoFalhaGps) ?? false) mensagem = null;
    // iOS não tem intervalo de captura: guarda no máximo um ponto por intervalo (fila offline e bateria).
    final anterior = _ultimaCapturaUtc;
    if (anterior != null && p.timestamp.toUtc().difference(anterior) < _intervaloMinimo) return;
    _ultimaCapturaUtc = p.timestamp.toUtc();
    _fila.adicionar(PontoCapturado(
      latitude: p.latitude,
      longitude: p.longitude,
      precisaoMetros: p.accuracy,
      capturadoEm: p.timestamp,
    ));
    ultimaCaptura = p.timestamp.toLocal();
    ultimaPrecisao = p.accuracy;
    notifyListeners();
  }

  /// Envia a fila em lotes. Erro de rede mantém os pontos para a próxima tentativa.
  Future<void> enviarPendentes({int? sessaoId}) async {
    final sessao = sessaoId ?? _sessaoId;
    if (sessao == null || _enviando) return;
    _enviando = true;
    try {
      while (_fila.pendentes > 0) {
        final lote = _fila.proximoLote();
        await _api.enviarLocalizacoes(sessao, lote.map((p) => p.toJson()).toList());
        _fila.confirmar(lote);
        ultimoEnvio = DateTime.now();
        mensagem = null;
      }
    } on ApiException catch (e) {
      if (e.status == 409 || e.status == 403) {
        // Sessão encerrada no servidor (ex.: conta suspensa): para de compartilhar.
        mensagem = e.mensagem;
        _sessaoId = null;
        await _pararCaptura();
        _fila.limpar();
        estado = EstadoRastreador.parado;
      } else {
        mensagem = 'Sem conexão: ${_fila.pendentes} posições aguardando envio.';
      }
    } finally {
      _enviando = false;
      notifyListeners();
    }
  }

  /// Captura por TEMPO, não por distância (AGENTS: GPS a cada 10 s). Com filtro de distância a van parada
  /// (semáforo, porta da escola) não gerava pontos e os responsáveis viam "localização indisponível".
  @visibleForTesting
  static LocationSettings configuracaoCaptura(int intervaloSegundos) {
    const distancia = 0;
    if (defaultTargetPlatform == TargetPlatform.android && !kIsWeb) {
      return AndroidSettings(
        accuracy: LocationAccuracy.high,
        distanceFilter: distancia,
        intervalDuration: Duration(seconds: intervaloSegundos),
        foregroundNotificationConfig: const ForegroundNotificationConfig(
          notificationTitle: 'MoveVan compartilhando sua localização',
          notificationText: 'Os responsáveis em espera acompanham a van. Toque para abrir.',
          enableWakeLock: true,
          setOngoing: true,
        ),
      );
    }
    if (defaultTargetPlatform == TargetPlatform.iOS && !kIsWeb) {
      return AppleSettings(
        accuracy: LocationAccuracy.high,
        distanceFilter: distancia,
        activityType: ActivityType.automotiveNavigation,
        allowBackgroundLocationUpdates: true,
        showBackgroundLocationIndicator: true,
        pauseLocationUpdatesAutomatically: false,
      );
    }
    return const LocationSettings(accuracy: LocationAccuracy.high, distanceFilter: distancia);
  }

  Future<void> _pararCaptura() async {
    _envio?.cancel();
    _envio = null;
    await _assinatura?.cancel();
    _assinatura = null;
  }

  void _definir(EstadoRastreador novo, [String? msg]) {
    estado = novo;
    mensagem = msg;
    notifyListeners();
  }

  @override
  void dispose() {
    _pararCaptura();
    super.dispose();
  }
}
