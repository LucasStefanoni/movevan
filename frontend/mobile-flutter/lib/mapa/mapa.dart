import 'dart:ui' as ui;

import 'package:flutter/foundation.dart' show Factory;
import 'package:flutter/gestures.dart' show EagerGestureRecognizer, OneSequenceGestureRecognizer;
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:material_ui/material_ui.dart';

import '../config.dart';

/// Mapa do app: ponto de embarque (destino) e, quando houver, a van. Com [aoMoverDestino], o marcador do destino
/// pode ser arrastado ou o mapa tocado para reposicionar (RF-07: ajuste no mapa).
/// Sem chave da Google Maps Platform, mostra as coordenadas em texto (o app continua funcional).
/// Com [interativo], o mapa pode ser arrastado com o dedo mesmo dentro de uma tela com rolagem e mostra um botão
/// para voltar ao ponto de embarque (telas do passageiro).
class MapaMoveVan extends StatefulWidget {
  const MapaMoveVan({
    super.key,
    required this.destino,
    this.van,
    this.vanDesatualizada = false,
    this.aoMoverDestino,
    this.altura = 280,
    this.interativo = false,
  });

  final LatLng destino;
  final LatLng? van;
  final bool vanDesatualizada;
  final ValueChanged<LatLng>? aoMoverDestino;
  final double altura;

  /// Arrastar com um dedo (o mapa fica com o gesto em vez da rolagem da tela) e botão "centralizar no ponto".
  final bool interativo;

  @override
  State<MapaMoveVan> createState() => _MapaMoveVanState();
}

const _semPontosDeInteresse =
    '{"featureType":"poi","stylers":[{"visibility":"off"}]},'
    '{"featureType":"transit.station","stylers":[{"visibility":"off"}]}';

/// Mapa noturno para o modo escuro do app (um mapa branco ofuscaria a tela escura).
const _noturno =
    '{"elementType":"geometry","stylers":[{"color":"#242f3e"}]},'
    '{"elementType":"labels.text.stroke","stylers":[{"color":"#242f3e"}]},'
    '{"elementType":"labels.text.fill","stylers":[{"color":"#a5b1c2"}]},'
    '{"featureType":"road","elementType":"geometry","stylers":[{"color":"#38414e"}]},'
    '{"featureType":"road","elementType":"geometry.stroke","stylers":[{"color":"#212a37"}]},'
    '{"featureType":"road.highway","elementType":"geometry","stylers":[{"color":"#56606e"}]},'
    '{"featureType":"poi.park","elementType":"geometry","stylers":[{"color":"#263c3f"}]},'
    '{"featureType":"water","elementType":"geometry","stylers":[{"color":"#17263c"}]}';

/// Junta os estilos que valem para este mapa; null = estilo padrão do Google.
@visibleForTesting
String? estiloMapa({required bool escuro, required bool editando}) {
  final partes = [if (escuro) _noturno, if (editando) _semPontosDeInteresse];
  return partes.isEmpty ? null : '[${partes.join(',')}]';
}

/// Ícone da van: ônibus branco num círculo azul. Desenhado em tempo de execução porque o Google Maps na web
/// ignora a cor de `defaultMarkerWithHue` e mostraria a van com o mesmo pino vermelho do ponto de embarque.
Future<BitmapDescriptor>? _iconeVan;

Future<BitmapDescriptor> _desenharIconeVan() async {
  const lado = 96.0; // px; exibido com 40 px lógicos
  final gravador = ui.PictureRecorder();
  final tela = Canvas(gravador);
  const centro = Offset(lado / 2, lado / 2);
  tela.drawCircle(centro, lado / 2, Paint()..color = Colors.white);
  tela.drawCircle(centro, lado / 2 - 6, Paint()..color = const Color(0xFF1565C0));
  final icone = TextPainter(textDirection: TextDirection.ltr)
    ..text = TextSpan(
      text: String.fromCharCode(Icons.directions_bus.codePoint),
      style: TextStyle(fontSize: 54, fontFamily: Icons.directions_bus.fontFamily, color: Colors.white),
    )
    ..layout();
  icone.paint(tela, centro - Offset(icone.width / 2, icone.height / 2));
  final imagem = await gravador.endRecording().toImage(lado.toInt(), lado.toInt());
  final png = await imagem.toByteData(format: ui.ImageByteFormat.png);
  return BitmapDescriptor.bytes(png!.buffer.asUint8List(), width: 40);
}

class _MapaMoveVanState extends State<MapaMoveVan> {
  GoogleMapController? _controle;

  /// A pessoa arrastou ou deu zoom: o mapa para de reenquadrar a van sozinho.
  bool _mexeuNoMapa = false;
  BitmapDescriptor? _van;

  @override
  void initState() {
    super.initState();
    if (Config.mapaDisponivel) {
      (_iconeVan ??= _desenharIconeVan()).then((i) {
        if (mounted) setState(() => _van = i);
      });
    }
  }

  @override
  void didUpdateWidget(MapaMoveVan antigo) {
    super.didUpdateWidget(antigo);
    // Acompanha a van enquanto ela se move, até a pessoa mexer no mapa (senão a atualização da van desfaria o arrasto).
    if (widget.van != null && widget.van != antigo.van) {
      if (_mexeuNoMapa) return;
      _controle?.animateCamera(CameraUpdate.newLatLngBounds(_limites(), 64));
    } else if (widget.van == null && widget.destino != antigo.destino) {
      // Ponto de embarque mudou (busca por CEP, localização atual, toque): o mapa acompanha o marcador.
      _controle?.animateCamera(CameraUpdate.newLatLng(widget.destino));
    }
  }

  LatLngBounds _limites() {
    final pontos = [widget.destino, if (widget.van != null) widget.van!];
    final lat = pontos.map((p) => p.latitude);
    final lon = pontos.map((p) => p.longitude);
    return LatLngBounds(
      southwest: LatLng(lat.reduce((a, b) => a < b ? a : b) - 0.002, lon.reduce((a, b) => a < b ? a : b) - 0.002),
      northeast: LatLng(lat.reduce((a, b) => a > b ? a : b) + 0.002, lon.reduce((a, b) => a > b ? a : b) + 0.002),
    );
  }

  @override
  Widget build(BuildContext context) {
    if (!Config.mapaDisponivel) return _SemMapa(destino: widget.destino, van: widget.van, altura: widget.altura);

    final marcadores = <Marker>{
      Marker(
        markerId: const MarkerId('destino'),
        position: widget.destino,
        draggable: widget.aoMoverDestino != null,
        onDragEnd: widget.aoMoverDestino,
        infoWindow: const InfoWindow(title: 'Ponto de embarque'),
      ),
      if (widget.van != null)
        Marker(
          markerId: const MarkerId('van'),
          position: widget.van!,
          alpha: widget.vanDesatualizada ? 0.5 : 1,
          icon: _van ?? BitmapDescriptor.defaultMarkerWithHue(BitmapDescriptor.hueAzure),
          anchor: _van == null ? const Offset(0.5, 1) : const Offset(0.5, 0.5),
          infoWindow: InfoWindow(title: widget.vanDesatualizada ? 'Van (posição desatualizada)' : 'Van'),
        ),
    };

    final mapa = Listener(
      onPointerDown: (_) => _mexeuNoMapa = widget.interativo,
      child: GoogleMap(
        initialCameraPosition: CameraPosition(target: widget.destino, zoom: 16),
        markers: marcadores,
        onTap: widget.aoMoverDestino,
        // Ao marcar o ponto, toques em lojas/locais do Google abririam o balão do local em vez de mover o marcador.
        style: estiloMapa(
          escuro: Theme.of(context).brightness == Brightness.dark,
          editando: widget.aoMoverDestino != null,
        ),
        myLocationButtonEnabled: false,
        mapToolbarEnabled: false,
        onMapCreated: (c) {
          _controle = c;
          if (widget.van != null) c.animateCamera(CameraUpdate.newLatLngBounds(_limites(), 64));
        },
        // Dentro de ListView a rolagem da tela ficava com o arrasto vertical: o mapa só aceitava +/− e toque duplo.
        gestureRecognizers: widget.interativo
            ? {Factory<OneSequenceGestureRecognizer>(EagerGestureRecognizer.new)}
            : const <Factory<OneSequenceGestureRecognizer>>{},
      ),
    );

    return SizedBox(
      height: widget.altura,
      child: ClipRRect(
        borderRadius: BorderRadius.circular(12),
        child: !widget.interativo
            ? mapa
            : Stack(
                children: [
                  mapa,
                  Positioned(
                    top: 8,
                    right: 8,
                    child: Material(
                      color: Theme.of(context).colorScheme.surface,
                      shape: const CircleBorder(),
                      elevation: 2,
                      child: IconButton(
                        tooltip: 'Centralizar no ponto de embarque',
                        icon: const Icon(Icons.filter_center_focus),
                        onPressed: () => _controle?.animateCamera(CameraUpdate.newLatLngZoom(widget.destino, 16)),
                      ),
                    ),
                  ),
                ],
              ),
      ),
    );
  }
}

class _SemMapa extends StatelessWidget {
  const _SemMapa({required this.destino, this.van, required this.altura});

  final LatLng destino;
  final LatLng? van;
  final double altura;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    String fmt(LatLng p) => '${p.latitude.toStringAsFixed(6)}, ${p.longitude.toStringAsFixed(6)}';
    return Container(
      height: altura,
      width: double.infinity,
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: tema.colorScheme.surfaceContainerHighest,
        borderRadius: BorderRadius.circular(12),
      ),
      child: Column(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          Icon(Icons.map_outlined, size: 40, color: tema.colorScheme.onSurfaceVariant),
          const SizedBox(height: 8),
          Text(
            'Mapa indisponível (chave do Google Maps não configurada)',
            textAlign: TextAlign.center,
            style: tema.textTheme.bodySmall,
          ),
          const SizedBox(height: 12),
          Text('Embarque: ${fmt(destino)}', style: tema.textTheme.bodyMedium),
          if (van != null) Text('Van: ${fmt(van!)}', style: tema.textTheme.bodyMedium),
        ],
      ),
    );
  }
}
