import 'package:geolocator/geolocator.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/formatacao.dart';
import '../../core/modelos.dart';
import '../../mapa/mapa.dart';
import '../comum.dart';

/// Endereço e ponto exato de embarque (RF-06/RF-07, spec "Ponto de embarque"): campos manuais e marcador no mapa,
/// que pode ser tocado/arrastado ou posicionado pela localização atual do aparelho.
class EnderecoForm extends StatefulWidget {
  const EnderecoForm({super.key, this.inicial});

  final Endereco? inicial;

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

  void _marcar(LatLng p) => setState(() {
        _ponto = p;
        _pontoDefinido = true;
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

  Future<void> _digitarCoordenadas() async {
    final lat = TextEditingController(text: _ponto.latitude.toStringAsFixed(6));
    final lon = TextEditingController(text: _ponto.longitude.toStringAsFixed(6));
    final ok = await showDialog<bool>(
      context: context,
      builder: (c) => AlertDialog(
        title: const Text('Coordenadas do ponto de embarque'),
        content: Column(mainAxisSize: MainAxisSize.min, children: [
          TextField(controller: lat, decoration: const InputDecoration(labelText: 'Latitude'), keyboardType: TextInputType.number),
          TextField(controller: lon, decoration: const InputDecoration(labelText: 'Longitude'), keyboardType: TextInputType.number),
        ]),
        actions: [
          TextButton(onPressed: () => Navigator.pop(c, false), child: const Text('Cancelar')),
          FilledButton(onPressed: () => Navigator.pop(c, true), child: const Text('Usar')),
        ],
      ),
    );
    final la = double.tryParse(lat.text.replaceAll(',', '.'));
    final lo = double.tryParse(lon.text.replaceAll(',', '.'));
    if (ok == true && la != null && lo != null && la.abs() <= 90 && lo.abs() <= 180 && !(la == 0 && lo == 0)) _marcar(LatLng(la, lo));
  }

  @override
  Widget build(BuildContext context) {
    String? obrigatorio(String? v) => (v ?? '').trim().isEmpty ? 'Obrigatório.' : null;
    Widget campo(TextEditingController c, String rotulo, {String? Function(String?)? validar, TextInputType? teclado, int flex = 1}) =>
        Expanded(
          flex: flex,
          child: Padding(
            padding: const EdgeInsets.only(bottom: 12, right: 8),
            child: TextFormField(
              controller: c,
              keyboardType: teclado,
              decoration: InputDecoration(labelText: rotulo, border: const OutlineInputBorder(), isDense: true),
              validator: validar,
            ),
          ),
        );

    return Form(
      key: _form,
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Row(children: [
          campo(_cep, 'CEP', teclado: TextInputType.number,
              validar: (v) => Fmt.somenteDigitos(v ?? '').length == 8 ? null : 'CEP com 8 dígitos.'),
          campo(_estado, 'UF', validar: (v) => (v ?? '').trim().length == 2 ? null : 'UF.'),
        ]),
        Row(children: [campo(_logradouro, 'Rua/Avenida', validar: obrigatorio, flex: 2), campo(_numero, 'Número', validar: obrigatorio)]),
        Row(children: [campo(_complemento, 'Complemento'), campo(_bairro, 'Bairro', validar: obrigatorio)]),
        Row(children: [campo(_cidade, 'Cidade', validar: obrigatorio)]),
        Row(children: [campo(_condominio, 'Condomínio (opcional)')]),
        Row(children: [campo(_bloco, 'Bloco (opcional)'), campo(_unidade, 'Unidade (opcional)')]),
        Row(children: [campo(_referencia, 'Referência (ex.: portaria da rua X)')]),
        const SizedBox(height: 4),
        Text('Ponto exato de embarque', style: Theme.of(context).textTheme.titleSmall),
        Text(
          _pontoDefinido
              ? 'Toque no mapa ou arraste o marcador para ajustar (ex.: a portaria do condomínio).'
              : 'Toque no mapa no local onde a criança embarca, ou use sua localização atual.',
          style: Theme.of(context).textTheme.bodySmall,
        ),
        const SizedBox(height: 8),
        MapaRotaVan(destino: _ponto, aoMoverDestino: _marcar, altura: 260),
        const SizedBox(height: 8),
        Wrap(spacing: 8, children: [
          OutlinedButton.icon(onPressed: _usarLocalizacaoAtual, icon: const Icon(Icons.my_location), label: const Text('Minha localização')),
          TextButton(onPressed: _digitarCoordenadas, child: const Text('Informar coordenadas')),
        ]),
        if (_pontoDefinido)
          Text('Marcado: ${_ponto.latitude.toStringAsFixed(6)}, ${_ponto.longitude.toStringAsFixed(6)}',
              style: Theme.of(context).textTheme.bodySmall),
      ]),
    );
  }
}
