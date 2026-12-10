import 'package:geolocator/geolocator.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/busca_endereco.dart';
import '../../core/formatacao.dart';
import '../../core/modelos.dart';
import '../../mapa/mapa.dart';
import '../comum.dart';

/// Endereço e ponto exato de embarque (RF-06/RF-07, spec "Ponto de embarque"): o CEP preenche os campos e posiciona
/// o marcador no endereço; o marcador pode ser tocado/arrastado ou posicionado pela localização atual do aparelho.
class EnderecoForm extends StatefulWidget {
  const EnderecoForm({super.key, this.inicial, this.busca});

  final Endereco? inicial;

  /// Busca de CEP/endereço; substituída nos testes.
  final BuscaEndereco? busca;

  @override
  State<EnderecoForm> createState() => EnderecoFormState();
}

class EnderecoFormState extends State<EnderecoForm> {
  final _form = GlobalKey<FormState>();
  late final _cep = TextEditingController(text: widget.inicial?.cep);
  late final _logradouro = TextEditingController(text: widget.inicial?.logradouro);
  late final _numero = TextEditingController(text: widget.inicial?.numero);
  late final _complemento = TextEditingController(text: widget.inicial?.complemento);
  late final _bairro = TextEditingController(text: widget.inicial?.bairro);
  late final _cidade = TextEditingController(text: widget.inicial?.cidade);
  late final _estado = TextEditingController(text: widget.inicial?.estado);
  late final _condominio = TextEditingController(text: widget.inicial?.condominio);
  late final _bloco = TextEditingController(text: widget.inicial?.bloco);
  late final _unidade = TextEditingController(text: widget.inicial?.unidade);
  late final _referencia = TextEditingController(text: widget.inicial?.referencia);

  /// Sem ponto ainda: centro de São Paulo só como posição inicial do mapa (não é salvo até o usuário marcar).
  late LatLng _ponto = widget.inicial == null
      ? const LatLng(-23.55052, -46.633308)
      : LatLng(widget.inicial!.latitude, widget.inicial!.longitude);
  late bool _pontoDefinido = widget.inicial != null;

  /// O usuário mexeu no marcador (toque, arraste ou localização atual): a busca pelo número não o sobrescreve.
  late bool _pontoAjustado = widget.inicial != null;

  late final BuscaEndereco _busca = widget.busca ?? BuscaEndereco();
  /// Último CEP consultado (o CEP inicial de um endereço já salvo não é consultado de novo).
  late String _ultimoCep;
  bool _buscandoCep = false;
  bool _localizando = false;

  @override
  void initState() {
    super.initState();
    _ultimoCep = Fmt.somenteDigitos(_cep.text);
    _cep.addListener(_aoMudarCep);
  }

  @override
  void dispose() {
    for (final c in [_cep, _logradouro, _numero, _complemento, _bairro, _cidade, _estado, _condominio, _bloco, _unidade, _referencia]) {
      c.dispose();
    }
    super.dispose();
  }

  /// Valida e devolve o endereço, ou null (com mensagens nos campos).
  Endereco? valor() {
    final valido = _form.currentState!.validate();
    if (!_pontoDefinido) {
      mostrarMensagem(context, 'Marque no mapa o ponto exato onde a criança embarca.');
      return null;
    }
    if (!valido) return null;
    String? opc(TextEditingController c) => c.text.trim().isEmpty ? null : c.text.trim();
    return Endereco(
      cep: Fmt.somenteDigitos(_cep.text),
      logradouro: _logradouro.text.trim(),
      numero: _numero.text.trim(),
      complemento: opc(_complemento),
      bairro: _bairro.text.trim(),
      cidade: _cidade.text.trim(),
      estado: _estado.text.trim().toUpperCase(),
      condominio: opc(_condominio),
      bloco: opc(_bloco),
      unidade: opc(_unidade),
      referencia: opc(_referencia),
      latitude: _ponto.latitude,
      longitude: _ponto.longitude,
    );
  }

  void _aoMudarCep() {
    final cep = Fmt.somenteDigitos(_cep.text);
    if (cep.length != 8 || cep == _ultimoCep) return;
    _ultimoCep = cep;
    _buscarCep(cep);
  }

  Future<void> _buscarCep(String cep) async {
    setState(() => _buscandoCep = true);
    EnderecoDoCep? e;
    try {
      e = await _busca.porCep(cep);
    } on BuscaCepFalhou {
      if (mounted) mostrarMensagem(context, 'Não foi possível consultar o CEP agora. Preencha o endereço.');
      return;
    } finally {
      if (mounted) setState(() => _buscandoCep = false);
    }
    if (!mounted || Fmt.somenteDigitos(_cep.text) != cep) return; // CEP mudou durante a consulta
    if (e == null) {
      mostrarMensagem(context, 'CEP não encontrado. Confira o número ou preencha o endereço.');
      return;
    }
    // CEP de cidade pequena vem sem rua/bairro: mantém o que o usuário já digitou.
    void preencher(TextEditingController c, String v) {
      if (v.isNotEmpty) c.text = v;
    }

    preencher(_logradouro, e.logradouro);
    preencher(_bairro, e.bairro);
    preencher(_cidade, e.cidade);
    preencher(_estado, e.uf);
    await _localizarNoMapa(automatico: true, sobrescrever: true);
  }

  /// Posiciona o marcador no endereço digitado. Automático: não avisa quando não encontra.
  Future<void> _localizarNoMapa({bool automatico = false, bool sobrescrever = false}) async {
    if (automatico && _pontoAjustado && !sobrescrever) return;
    if (_cidade.text.trim().isEmpty || _logradouro.text.trim().isEmpty) {
      if (!automatico) mostrarMensagem(context, 'Preencha CEP, rua e cidade para localizar no mapa.');
      return;
    }
    setState(() => _localizando = true);
    final p = await _busca.localizar(
      logradouro: _logradouro.text,
      numero: _numero.text,
      bairro: _bairro.text,
      cidade: _cidade.text,
      uf: _estado.text,
      cep: _cep.text,
    );
    if (!mounted) return;
    setState(() {
      _localizando = false;
      if (p != null) {
        _ponto = LatLng(p.latitude, p.longitude);
        _pontoDefinido = true;
        _pontoAjustado = false;
      }
    });
    if (p == null && !automatico) mostrarMensagem(context, 'Endereço não encontrado no mapa. Toque no mapa para marcar o ponto.');
  }

  void _marcar(LatLng p) => setState(() {
        _ponto = p;
        _pontoDefinido = true;
        _pontoAjustado = true;
      });

  Future<void> _usarLocalizacaoAtual() async {
    var permissao = await Geolocator.checkPermission();
    if (permissao == LocationPermission.denied) permissao = await Geolocator.requestPermission();
    if (permissao == LocationPermission.denied || permissao == LocationPermission.deniedForever) {
      if (mounted) mostrarMensagem(context, 'Sem permissão de localização. Marque o ponto no mapa.');
      return;
    }
    final p = await Geolocator.getCurrentPosition(locationSettings: const LocationSettings(accuracy: LocationAccuracy.high));
    _marcar(LatLng(p.latitude, p.longitude));
  }

  @override
  Widget build(BuildContext context) {
    String? obrigatorio(String? v) => (v ?? '').trim().isEmpty ? 'Obrigatório.' : null;
    Widget campo(TextEditingController c, String rotulo,
            {String? Function(String?)? validar, TextInputType? teclado, int flex = 1, Widget? sufixo, ValueChanged<String>? aoConcluir}) =>
        Expanded(
          flex: flex,
          child: Padding(
            padding: const EdgeInsets.only(bottom: 12, right: 8),
            child: TextFormField(
              controller: c,
              keyboardType: teclado,
              decoration: InputDecoration(labelText: rotulo, border: const OutlineInputBorder(), isDense: true, suffixIcon: sufixo),
              validator: validar,
              onFieldSubmitted: aoConcluir,
            ),
          ),
        );
    const carregando = SizedBox.square(dimension: 16, child: CircularProgressIndicator(strokeWidth: 2));

    return Form(
      key: _form,
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Row(children: [
          campo(_cep, 'CEP',
              teclado: TextInputType.number,
              sufixo: _buscandoCep ? const Padding(padding: EdgeInsets.all(12), child: carregando) : null,
              validar: (v) => Fmt.somenteDigitos(v ?? '').length == 8 ? null : 'CEP com 8 dígitos.'),
          campo(_estado, 'UF', validar: (v) => (v ?? '').trim().length == 2 ? null : 'UF.'),
        ]),
        Row(children: [
          campo(_logradouro, 'Rua/Avenida', validar: obrigatorio, flex: 2),
          campo(_numero, 'Número', validar: obrigatorio, aoConcluir: (_) => _localizarNoMapa(automatico: true)),
        ]),
        Row(children: [campo(_complemento, 'Complemento'), campo(_bairro, 'Bairro', validar: obrigatorio)]),
        Row(children: [campo(_cidade, 'Cidade', validar: obrigatorio)]),
        Row(children: [campo(_condominio, 'Condomínio (opcional)')]),
        Row(children: [campo(_bloco, 'Bloco'), campo(_unidade, 'Apto/unidade')]),
        Row(children: [campo(_referencia, 'Referência (ex.: portaria da rua X)')]),
        const SizedBox(height: 4),
        Text('Ponto exato de embarque', style: Theme.of(context).textTheme.titleSmall),
        Text(
          !_pontoDefinido
              ? 'Digite o CEP para posicionar o mapa, toque no local onde a criança embarca ou use sua localização atual.'
              : _pontoAjustado
                  ? 'Toque no mapa ou arraste o marcador para ajustar (ex.: a portaria do condomínio).'
                  : 'Marcador posicionado pelo endereço (aproximado). Confira e arraste até o local exato de embarque.',
          style: Theme.of(context).textTheme.bodySmall,
        ),
        const SizedBox(height: 8),
        MapaMoveVan(destino: _ponto, aoMoverDestino: _marcar, altura: 260, interativo: true),
        const SizedBox(height: 8),
        Wrap(spacing: 8, runSpacing: 8, children: [
          OutlinedButton.icon(
            onPressed: _localizando ? null : () => _localizarNoMapa(),
            icon: _localizando ? carregando : const Icon(Icons.travel_explore),
            label: const Text('Localizar endereço'),
          ),
          OutlinedButton.icon(onPressed: _usarLocalizacaoAtual, icon: const Icon(Icons.my_location), label: const Text('Minha localização')),
        ]),
        if (_pontoDefinido) Text('Ponto marcado no mapa.', style: Theme.of(context).textTheme.bodySmall),
      ]),
    );
  }
}
