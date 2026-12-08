import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:movevan/core/api.dart';
import 'package:movevan/core/modelos.dart';
import 'package:movevan/core/movevan_api.dart';

class ArmazenamentoMemoria implements ArmazenamentoTokens {
  ArmazenamentoMemoria([this.refresh]);

  String? refresh;

  @override
  Future<String?> lerRefresh() async => refresh;

  @override
  Future<void> gravarRefresh(String token) async => refresh = token;

  @override
  Future<void> limpar() async => refresh = null;
}

Map<String, dynamic> tokens(String sufixo) => {
      'accessToken': 'access-$sufixo',
      'refreshToken': 'refresh-$sufixo',
      'accessTokenExpiraEm': '2026-11-26T15:15:00Z',
      'refreshTokenExpiraEm': '2026-12-26T15:00:00Z',
      'tipoUsuario': 'RESPONSAVEL',
      'statusCadastro': 'APROVADO',
    };

http.Response json(Object corpo, [int status = 200]) =>
    http.Response.bytes(utf8.encode(jsonEncode(corpo)), status, headers: {'content-type': 'application/json'});

void main() {
  test('401 em chamadas simultâneas gera uma única renovação e repete com o token novo', () async {
    var renovacoes = 0;
    final cliente = MockClient((r) async {
      if (r.url.path == '/api/v1/auth/refresh') {
        renovacoes++;
        expect(jsonDecode(r.body)['refreshToken'], 'refresh-1');
        await Future<void>.delayed(const Duration(milliseconds: 20));
        return json(tokens('2'));
      }
      return r.headers['Authorization'] == 'Bearer access-2' ? json({'ok': r.url.path}) : json({}, 401);
    });
    final armazenamento = ArmazenamentoMemoria();
    final api = ApiClient(baseUrl: 'http://api', armazenamento: armazenamento, http: cliente)
      ..definirTokens(Tokens.fromJson(tokens('1')));

    final respostas = await Future.wait([api.get('/me'), api.get('/passageiros'), api.get('/vinculos')]);

    expect(renovacoes, 1);
    expect(respostas.map((r) => r['ok']), ['/api/v1/me', '/api/v1/passageiros', '/api/v1/vinculos']);
    expect(armazenamento.refresh, 'refresh-2');
  });

  test('renovação recusada apaga a sessão e avisa', () async {
    var expirou = false;
    final cliente = MockClient((r) async => r.url.path == '/api/v1/auth/refresh' ? json({}, 401) : json({}, 401));
    final armazenamento = ArmazenamentoMemoria('refresh-velho');
    final api = ApiClient(baseUrl: 'http://api', armazenamento: armazenamento, http: cliente)..aoExpirarSessao = () => expirou = true;

    await expectLater(api.get('/me'), throwsA(isA<ApiException>().having((e) => e.status, 'status', 401)));
    expect(expirou, isTrue);
    expect(armazenamento.refresh, isNull);
  });

  test('ProblemDetails vira mensagem e erros por campo', () async {
    final cliente = MockClient((_) async => json({
          'title': 'Dados inválidos',
          'detail': 'Um ou mais campos são inválidos.',
          'errors': {'cpf': ['CPF inválido.'], 'telefone': ['Celular inválido.']},
        }, 400));
    final api = ApiClient(baseUrl: 'http://api', armazenamento: ArmazenamentoMemoria(), http: cliente);

    try {
      await api.postPublico('/auth/register', {});
      fail('deveria lançar');
    } on ApiException catch (e) {
      expect(e.status, 400);
      expect(e.mensagem, 'CPF inválido. Celular inválido.');
      expect(e.campo('CPF'), 'CPF inválido.');
      expect(e.campo('email'), isNull);
    }
  });

  test('conflito usa o detail do servidor; sem conexão vira mensagem amigável', () async {
    final conflito = ApiClient(
        baseUrl: 'http://api',
        armazenamento: ArmazenamentoMemoria(),
        http: MockClient((_) async => json({'detail': 'O motorista não possui vagas disponíveis.'}, 409)));
    await expectLater(conflito.postPublico('/x', {}), throwsA(predicate((e) => '$e' == 'O motorista não possui vagas disponíveis.')));

    final semRede = ApiClient(
        baseUrl: 'http://api', armazenamento: ArmazenamentoMemoria(), http: MockClient((_) async => throw http.ClientException('offline')));
    await expectLater(semRede.getPublico('/x'), throwsA(isA<ApiException>().having((e) => e.status, 'status', 0)));
  });

  test('chamadas públicas não mandam token nem tentam renovar', () async {
    final caminhos = <String>[];
    final cliente = MockClient((r) async {
      caminhos.add(r.url.path);
      expect(r.headers.containsKey('Authorization'), isFalse);
      return json({'detail': 'Credenciais inválidas.'}, 401);
    });
    final api = ApiClient(baseUrl: 'http://api', armazenamento: ArmazenamentoMemoria('r'), http: cliente)
      ..definirTokens(Tokens.fromJson(tokens('1')));

    await expectLater(api.postPublico('/auth/login', {}), throwsA(isA<ApiException>()));
    expect(caminhos, ['/api/v1/auth/login']);
  });

  test('chave de rotas: GET, PUT com a chave no corpo e DELETE; a resposta só traz o final', () async {
    final chamadas = <String>[];
    final cliente = MockClient((r) async {
      chamadas.add('${r.method} ${r.url.path} ${r.body}');
      if (r.method == 'DELETE') return http.Response('', 204);
      final put = r.method == 'PUT';
      return json({'configurada': put, 'final': put ? 'stuv' : null, 'dataAtualizacao': put ? '2026-12-08T18:00:00Z' : null});
    });
    final api = MoveVanApi(ApiClient(baseUrl: 'http://api', armazenamento: ArmazenamentoMemoria('r'), http: cliente)
      ..definirTokens(Tokens.fromJson(tokens('1'))));

    expect((await api.chaveRotas()).configurada, isFalse);
    final salva = await api.salvarChaveRotas('AIzaSyA1234567890abcdefghijklmnopqrstuv');
    expect(salva.configurada, isTrue);
    expect(salva.final_, 'stuv');
    expect(salva.dataAtualizacao, DateTime.utc(2026, 12, 8, 18));
    await api.removerChaveRotas();

    expect(chamadas, [
      'GET /api/v1/motorista/chave-rotas ',
      'PUT /api/v1/motorista/chave-rotas {"chave":"AIzaSyA1234567890abcdefghijklmnopqrstuv"}',
      'DELETE /api/v1/motorista/chave-rotas ',
    ]);
  });
}
