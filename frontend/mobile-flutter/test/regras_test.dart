import 'package:flutter_test/flutter_test.dart';
import 'package:rotavan/core/formatacao.dart';
import 'package:rotavan/gps/fila_pontos.dart';

PontoCapturado _ponto(int segundos) => PontoCapturado(
      latitude: -23.5 - segundos / 100000,
      longitude: -46.6,
      precisaoMetros: 8,
      capturadoEm: DateTime.utc(2026, 11, 26, 10, 0, segundos),
    );

void main() {
  group('Fmt', () {
    test('CPF: mesmos casos do backend', () {
      expect(Fmt.cpfValido('529.982.247-25'), isTrue);
      expect(Fmt.cpfValido('11144477735'), isTrue);
      expect(Fmt.cpfValido('529.982.247-24'), isFalse);
      expect(Fmt.cpfValido('111.111.111-11'), isFalse);
      expect(Fmt.cpfValido('123'), isFalse);
    });

    test('celular: DDD + 9 + 8 dígitos, aceita +55', () {
      expect(Fmt.celularValido('(11) 98765-4321'), isTrue);
      expect(Fmt.celularValido('+55 21 99999-0000'), isTrue);
      expect(Fmt.celularValido('1133334444'), isFalse);
      expect(Fmt.celularValido('11887654321'), isFalse);
    });

    test('senha: 8+ com letras e números', () {
      expect(Fmt.senhaValida('abc12345'), isNull);
      expect(Fmt.senhaValida('curta1'), isNotNull);
      expect(Fmt.senhaValida('somenteletras'), isNotNull);
    });

    test('formatação', () {
      expect(Fmt.cpf('52998224725'), '529.982.247-25');
      expect(Fmt.telefone('11987654321'), '(11) 98765-4321');
      expect(Fmt.data(DateTime(2018, 5, 5)), '05/05/2018');
      expect(Fmt.dataHora(DateTime(2026, 11, 26, 7, 3)), '26/11/2026 07:03');
    });
  });

  group('FilaPontos', () {
    test('entrega lotes de até 30 em ordem de captura', () {
      final fila = FilaPontos();
      for (var i = 0; i < 45; i++) {
        fila.adicionar(_ponto(i));
      }
      final lote = fila.proximoLote();
      expect(lote, hasLength(30));
      expect(lote.first.capturadoEm.second, 0);
      fila.confirmar(lote);
      expect(fila.pendentes, 15);
      expect(fila.proximoLote().first.capturadoEm.second, 30);
    });

    test('sem conexão por muito tempo descarta os mais antigos', () {
      final fila = FilaPontos(capacidade: 5);
      for (var i = 0; i < 8; i++) {
        fila.adicionar(_ponto(i));
      }
      expect(fila.pendentes, 5);
      expect(fila.descartadosPorFalta, 3);
      expect(fila.proximoLote().first.capturadoEm.second, 3);
    });

    test('JSON no formato da API (UTC, 7 casas)', () {
      final json = PontoCapturado(latitude: -23.561350012, longitude: -46.656340049, precisaoMetros: 7.123, capturadoEm: DateTime.utc(2026, 11, 26, 13))
          .toJson();
      expect(json['latitude'], -23.56135);
      expect(json['longitude'], -46.65634);
      expect(json['precisaoMetros'], 7.12);
      expect(json['dataCaptura'], '2026-11-26T13:00:00.000Z');
    });
  });
}
