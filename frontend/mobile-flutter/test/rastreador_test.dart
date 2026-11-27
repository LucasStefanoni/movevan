import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:geolocator/geolocator.dart';
import 'package:http/testing.dart';
import 'package:movevan/core/api.dart';
import 'package:movevan/core/modelos.dart';
import 'package:movevan/core/movevan_api.dart';
import 'package:movevan/gps/rastreador.dart';

import 'api_test.dart' show ArmazenamentoMemoria, json, tokens;

/// GPS falso: só o que o Rastreador usa antes de capturar; o resto cai em noSuchMethod.
class GeoSemPermissao implements GeolocatorPlatform {
  @override
  Future<bool> isLocationServiceEnabled() async => true;

  @override
  Future<LocationPermission> checkPermission() async => LocationPermission.denied;

  @override
  Future<LocationPermission> requestPermission() async => LocationPermission.denied;

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

/// GPS falso com permissão concedida e um fluxo de posições controlado pelo teste.
class GeoControlado implements GeolocatorPlatform {
  final posicoes = StreamController<Position>();

  @override
  Future<bool> isLocationServiceEnabled() async => true;

  @override
  Future<LocationPermission> checkPermission() async => LocationPermission.whileInUse;

  @override
  Stream<Position> getPositionStream({LocationSettings? locationSettings}) => posicoes.stream;

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

Position posicao(DateTime quando) => Position(
      latitude: -23.56, longitude: -46.65, timestamp: quando, accuracy: 8, altitude: 0, altitudeAccuracy: 0,
      heading: 0, headingAccuracy: 0, speed: 0, speedAccuracy: 0);

void main() {
  test('falha passageira do GPS some da tela quando as posições voltam', () async {
    final cliente = MockClient((r) async => r.url.path.endsWith('/compartilhamentos/iniciar')
        ? json({'id': 9, 'status': 'ATIVA', 'intervaloEnvioSegundos': 10})
        : json({'aceitos': 1, 'descartados': []}));
    final api = ApiClient(baseUrl: 'http://api', armazenamento: ArmazenamentoMemoria('r'), http: cliente)
      ..definirTokens(Tokens.fromJson(tokens('1')));
    final geo = GeoControlado();
    final rastreador = Rastreador(MoveVanApi(api), geolocator: geo);

    await rastreador.iniciar();
    geo.posicoes.addError(TimeoutException('sem sinal'));
    await Future<void>.delayed(Duration.zero);
    expect(rastreador.mensagem, startsWith('Falha no GPS'));

    geo.posicoes.add(posicao(DateTime.now()));
    await Future<void>.delayed(Duration.zero);
    expect(rastreador.mensagem, isNull, reason: 'o GPS voltou: o aviso de falha não vale mais');
    expect(rastreador.estado, EstadoRastreador.compartilhando);

    geo.posicoes.addError(TimeoutException('soluço entre duas leituras'));
    await Future<void>.delayed(Duration.zero);
    expect(rastreador.mensagem, isNull, reason: 'posições chegando normalmente: erro isolado não vira aviso');

    await rastreador.parar();
  });

  test('captura por tempo (10 s), sem filtro de distância: van parada continua enviando', () {
    debugDefaultTargetPlatformOverride = TargetPlatform.android;
    try {
      final c = Rastreador.configuracaoCaptura(10) as AndroidSettings;
      expect(c.distanceFilter, 0);
      expect(c.intervalDuration, const Duration(seconds: 10));
      expect(c.foregroundNotificationConfig, isNotNull, reason: 'segundo plano com notificação fixa');
    } finally {
      debugDefaultTargetPlatformOverride = null;
    }
  });

  test('sessão aberta no servidor sem permissão de GPS continua encerrável (RF-11)', () async {
    final chamadas = <String>[];
    final cliente = MockClient((r) async {
      chamadas.add('${r.method} ${r.url.path}');
      if (r.url.path.endsWith('/compartilhamentos/atual')) {
        return json({'id': 7, 'status': 'ATIVA', 'intervaloEnvioSegundos': 10});
      }
      if (r.url.path.endsWith('/compartilhamentos/7/encerrar')) {
        return json({'id': 7, 'status': 'ENCERRADA', 'intervaloEnvioSegundos': 10});
      }
      return json({'title': 'inesperado'}, 500);
    });
    final api = ApiClient(baseUrl: 'http://api', armazenamento: ArmazenamentoMemoria('r'), http: cliente)
      ..definirTokens(Tokens.fromJson(tokens('1')));
    final rastreador = Rastreador(MoveVanApi(api), geolocator: GeoSemPermissao());

    await rastreador.retomarSeAtivo();

    expect(rastreador.estado, EstadoRastreador.semPermissao);
    expect(rastreador.sessaoAberta, isTrue, reason: 'a tela precisa oferecer "Encerrar rota"');

    await rastreador.parar();

    expect(chamadas, contains('POST /api/v1/motorista/compartilhamentos/7/encerrar'));
    expect(rastreador.sessaoAberta, isFalse);
    expect(rastreador.estado, EstadoRastreador.parado);
    expect(rastreador.mensagem, isNull, reason: 'o aviso de permissão não vale mais após encerrar');
  });
}
