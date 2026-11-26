import 'dart:async';

import 'package:signalr_netcore/signalr_client.dart';

import '../config.dart';

/// Evento recebido do hub /hubs/rastreamento. O servidor decide os destinatários; o app só escuta.
class EventoTempoReal {
  EventoTempoReal(this.nome, this.dados);

  final String nome;
  final Map<String, dynamic> dados;
}

/// Conexão SignalR com reconexão automática. Eventos: LocationUpdated, SharingStarted, SharingStopped,
/// TrackingStatusChanged, EtaUpdated, NotificationCreated.
class TempoReal {
  TempoReal(this._token);

  final String? Function() _token;
  HubConnection? _conexao;
  final _eventos = StreamController<EventoTempoReal>.broadcast();

  Stream<EventoTempoReal> get eventos => _eventos.stream;

  static const _nomes = [
    'LocationUpdated',
    'SharingStarted',
    'SharingStopped',
    'TrackingStatusChanged',
    'EtaUpdated',
    'NotificationCreated',
  ];

  Future<void> conectar() async {
    if (_conexao != null) return;
    final conexao = HubConnectionBuilder()
        .withUrl('${Config.apiBaseUrl}/hubs/rastreamento',
            options: HttpConnectionOptions(accessTokenFactory: () async => _token() ?? ''))
        .withAutomaticReconnect(retryDelays: [0, 2000, 5000, 10000, 30000])
        .build();
    for (final nome in _nomes) {
      conexao.on(nome, (args) {
        final dados = (args != null && args.isNotEmpty && args.first is Map) ? Map<String, dynamic>.from(args.first as Map) : <String, dynamic>{};
        _eventos.add(EventoTempoReal(nome, dados));
      });
    }
    _conexao = conexao;
    try {
      await conexao.start();
    } catch (_) {
      // Sem conexão agora: as telas também consultam a API; a reconexão automática cuida do resto.
    }
  }

  Future<void> desconectar() async {
    final c = _conexao;
    _conexao = null;
    await c?.stop();
  }
}
