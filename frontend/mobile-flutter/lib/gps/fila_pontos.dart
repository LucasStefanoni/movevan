/// Ponto GPS capturado no aparelho, ainda não enviado.
class PontoCapturado {
  PontoCapturado({required this.latitude, required this.longitude, required this.precisaoMetros, required this.capturadoEm});

  final double latitude;
  final double longitude;
  final double? precisaoMetros;
  final DateTime capturadoEm;

  Map<String, dynamic> toJson() => {
        'latitude': double.parse(latitude.toStringAsFixed(7)),
        'longitude': double.parse(longitude.toStringAsFixed(7)),
        'precisaoMetros': precisaoMetros == null ? null : double.parse(precisaoMetros!.toStringAsFixed(2)),
        'dataCaptura': capturadoEm.toUtc().toIso8601String(),
      };
}

/// Fila de pontos aguardando envio (adendo 25.4: interrupção de conexão e retomada).
/// Lógica pura, testável: guarda no máximo [capacidade] pontos — sem rede por muito tempo, descarta os mais
/// antigos, porque o que importa para quem espera é a posição atual — e entrega lotes de até [tamanhoLote]
/// (limite da API: 30 pontos por envio).
class FilaPontos {
  FilaPontos({this.capacidade = 180, this.tamanhoLote = 30});

  final int capacidade;
  final int tamanhoLote;
  final List<PontoCapturado> _pontos = [];
  int _descartados = 0;

  int get pendentes => _pontos.length;
  int get descartadosPorFalta => _descartados;

  void adicionar(PontoCapturado ponto) {
    _pontos.add(ponto);
    if (_pontos.length > capacidade) {
      final excesso = _pontos.length - capacidade;
      _pontos.removeRange(0, excesso);
      _descartados += excesso;
    }
  }

  /// Próximo lote, do mais antigo para o mais novo (a API exige ordem temporal).
  List<PontoCapturado> proximoLote() => _pontos.take(tamanhoLote).toList();

  /// Confirma o envio do lote (aceito ou descartado pelo servidor, não reenvia).
  void confirmar(List<PontoCapturado> lote) => _pontos.removeRange(0, lote.length.clamp(0, _pontos.length));

  void limpar() {
    _pontos.clear();
    _descartados = 0;
  }
}
