import 'dart:async';
import 'dart:convert';

import 'package:http/http.dart' as http;

import 'modelos.dart';

/// Erro da API já traduzido do ProblemDetails (RFC 9457) para mensagem ao usuário.
class ApiException implements Exception {
  ApiException(this.status, this.mensagem, {this.erros = const {}});

  final int status;
  final String mensagem;
  final Map<String, List<String>> erros;

  /// Erro de um campo específico (ex.: 'cpf'), para exibir no formulário.
  String? campo(String nome) {
    final lista = erros.entries.where((e) => e.key.toLowerCase() == nome.toLowerCase()).map((e) => e.value).firstOrNull;
    return lista?.join(' ');
  }

  @override
  String toString() => mensagem;

  static ApiException deResposta(http.Response r) {
    try {
      final corpo = jsonDecode(utf8.decode(r.bodyBytes)) as Map<String, dynamic>;
      final erros = <String, List<String>>{};
      (corpo['errors'] as Map<String, dynamic>?)?.forEach((k, v) => erros[k] = (v as List).cast<String>());
      final mensagem = erros.isNotEmpty ? erros.values.expand((e) => e).join(' ') : corpo['detail'] as String?;
      return ApiException(r.statusCode, mensagem ?? _padrao(r.statusCode), erros: erros);
    } catch (_) {
      return ApiException(r.statusCode, _padrao(r.statusCode));
    }
  }

  static String _padrao(int status) => switch (status) {
        401 => 'Sessão expirada. Entre novamente.',
        403 => 'Você não tem permissão para esta ação.',
        404 => 'Não encontrado.',
        429 => 'Muitas tentativas. Aguarde um minuto.',
        >= 500 => 'O serviço está indisponível no momento. Tente novamente.',
        _ => 'Não foi possível concluir a operação.',
      };
}

/// Onde os tokens ficam guardados. Em produção: flutter_secure_storage (Keystore/Keychain, spec 9).
abstract class ArmazenamentoTokens {
  Future<String?> lerRefresh();
  Future<void> gravarRefresh(String token);
  Future<void> limpar();
}

/// Cliente HTTP da API: anexa o Bearer, renova o token uma única vez em caso de 401 (chamadas simultâneas
/// compartilham a mesma renovação) e converte erros em [ApiException].
class ApiClient {
  ApiClient({required this.baseUrl, required this.armazenamento, http.Client? http}) : _http = http ?? _criarCliente();

  static http.Client _criarCliente() => http.Client();

  final String baseUrl;
  final ArmazenamentoTokens armazenamento;
  final http.Client _http;

  String? _accessToken;
  Future<Tokens?>? _renovacao;

  /// Chamado quando a sessão não pode mais ser renovada (refresh revogado/expirado).
  void Function()? aoExpirarSessao;

  String? get accessToken => _accessToken;

  void definirTokens(Tokens tokens) {
    _accessToken = tokens.accessToken;
    unawaited(armazenamento.gravarRefresh(tokens.refreshToken));
  }

  Future<void> esquecer() async {
    _accessToken = null;
    await armazenamento.limpar();
  }

  Future<dynamic> get(String caminho) => _enviar('GET', caminho, null);
  Future<dynamic> post(String caminho, [Object? corpo]) => _enviar('POST', caminho, corpo);
  Future<dynamic> put(String caminho, Object? corpo) => _enviar('PUT', caminho, corpo);
  Future<dynamic> patch(String caminho, [Object? corpo]) => _enviar('PATCH', caminho, corpo);
  Future<dynamic> delete(String caminho) => _enviar('DELETE', caminho, null);

  /// Chamadas de autenticação: sem Bearer e sem renovação automática.
  Future<dynamic> postPublico(String caminho, Object? corpo) => _enviar('POST', caminho, corpo, autenticar: false);
  Future<dynamic> getPublico(String caminho) => _enviar('GET', caminho, null, autenticar: false);

  Future<dynamic> _enviar(String metodo, String caminho, Object? corpo, {bool autenticar = true}) async {
    var resposta = await _requisicao(metodo, caminho, corpo, autenticar ? _accessToken : null);
    if (resposta.statusCode == 401 && autenticar) {
      final tokens = await renovar();
      if (tokens == null) {
        aoExpirarSessao?.call();
        throw ApiException.deResposta(resposta);
      }
      resposta = await _requisicao(metodo, caminho, corpo, tokens.accessToken);
    }
    if (resposta.statusCode >= 400) throw ApiException.deResposta(resposta);
    if (resposta.bodyBytes.isEmpty) return null;
    return jsonDecode(utf8.decode(resposta.bodyBytes));
  }

  Future<http.Response> _requisicao(String metodo, String caminho, Object? corpo, String? token) async {
    final requisicao = http.Request(metodo, Uri.parse('$baseUrl/api/v1$caminho'));
    requisicao.headers['Accept'] = 'application/json';
    if (token != null) requisicao.headers['Authorization'] = 'Bearer $token';
    if (corpo != null) {
      requisicao.headers['Content-Type'] = 'application/json; charset=utf-8';
      requisicao.body = jsonEncode(corpo);
    }
    try {
      return await http.Response.fromStream(await _http.send(requisicao).timeout(const Duration(seconds: 20)));
    } on TimeoutException {
      throw ApiException(0, 'Sem resposta do servidor. Verifique sua conexão.');
    } on http.ClientException {
      throw ApiException(0, 'Sem conexão com o servidor. Verifique sua internet.');
    }
  }

  /// Rotaciona o refresh token. Concorrência: todas as chamadas que receberam 401 aguardam a mesma renovação —
  /// duas renovações com o mesmo token seriam tratadas pelo servidor como roubo de sessão.
  Future<Tokens?> renovar() {
    return _renovacao ??= () async {
      try {
        final refresh = await armazenamento.lerRefresh();
        if (refresh == null) return null;
        final r = await _requisicao('POST', '/auth/refresh', {'refreshToken': refresh}, null);
        if (r.statusCode != 200) {
          await esquecer();
          return null;
        }
        final tokens = Tokens.fromJson(jsonDecode(utf8.decode(r.bodyBytes)) as Map<String, dynamic>);
        _accessToken = tokens.accessToken;
        await armazenamento.gravarRefresh(tokens.refreshToken);
        return tokens;
      } on ApiException {
        return null; // sem conexão: mantém o refresh para tentar depois
      } finally {
        _renovacao = null;
      }
    }();
  }
}
