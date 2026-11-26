import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import 'api.dart';
import 'modelos.dart';
import 'rotavan_api.dart';

/// Refresh token no armazenamento seguro do sistema (Keystore no Android, Keychain no iOS — spec 9).
class ArmazenamentoSeguro implements ArmazenamentoTokens {
  static const _chave = 'rotavan.refresh';
  final _storage = const FlutterSecureStorage();

  @override
  Future<String?> lerRefresh() => _storage.read(key: _chave);

  @override
  Future<void> gravarRefresh(String token) => _storage.write(key: _chave, value: token);

  @override
  Future<void> limpar() => _storage.delete(key: _chave);
}

enum EstadoSessao { carregando, deslogado, logado }

/// Estado da sessão do app. A navegação é decidida pelo perfil e pela situação do cadastro (spec 2).
class Sessao extends ChangeNotifier {
  Sessao(this._cliente, this.api) {
    _cliente.aoExpirarSessao = () {
      if (_estado == EstadoSessao.logado) _limpar();
    };
  }

  final ApiClient _cliente;
  final RotaVanApi api;

  EstadoSessao _estado = EstadoSessao.carregando;
  Perfil? _perfil;

  EstadoSessao get estado => _estado;
  Perfil? get perfil => _perfil;
  bool get aprovado => _perfil?.statusCadastro == StatusCadastro.APROVADO;
  bool get ehMotorista => _perfil?.tipoUsuario == TipoUsuario.MOTORISTA;
  String? get accessToken => _cliente.accessToken;

  /// Ao abrir o app: tenta renovar a sessão guardada.
  Future<void> restaurar() async {
    final tokens = await _cliente.renovar();
    if (tokens == null) {
      _estado = EstadoSessao.deslogado;
    } else {
      try {
        _perfil = await api.perfil();
        _estado = EstadoSessao.logado;
      } on ApiException {
        _estado = EstadoSessao.deslogado;
      }
    }
    notifyListeners();
  }

  Future<void> entrar(String email, String senha) async {
    final tokens = await api.login(email, senha);
    if (tokens.tipoUsuario == TipoUsuario.ADMINISTRADOR) {
      _cliente.definirTokens(tokens);
      await sair();
      throw ApiException(403, 'Administradores usam o painel web.');
    }
    _cliente.definirTokens(tokens);
    _perfil = await api.perfil();
    _estado = EstadoSessao.logado;
    notifyListeners();
  }

  Future<void> recarregarPerfil() async {
    _perfil = await api.perfil();
    notifyListeners();
  }

  void atualizarPerfil(Perfil perfil) {
    _perfil = perfil;
    notifyListeners();
  }

  Future<void> sair() async {
    try {
      if (_cliente.accessToken != null) await api.logout();
    } on ApiException {
      // Sem conexão: o token local é descartado mesmo assim; o servidor expira a sessão.
    }
    await _limpar();
  }

  Future<void> _limpar() async {
    await _cliente.esquecer();
    _perfil = null;
    _estado = EstadoSessao.deslogado;
    notifyListeners();
  }
}
