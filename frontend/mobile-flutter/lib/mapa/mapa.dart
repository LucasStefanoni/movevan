import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:material_ui/material_ui.dart';

import '../config.dart';

/// Mapa do app: ponto de embarque (destino) e, quando houver, a van. Com [aoMoverDestino], o marcador do destino
/// pode ser arrastado ou o mapa tocado para reposicionar (RF-07: ajuste no mapa).
/// Sem chave da Google Maps Platform, mostra as coordenadas em texto (o app continua funcional).
class MapaRotaVan extends StatefulWidget {
  const MapaRotaVan({super.key, required this.destino, this.van, this.vanDesatualizada = false, this.aoMoverDestino, this.altura = 280});

  final LatLng destino;
  final LatLng? van;
  final bool vanDesatualizada;
  final ValueChanged<LatLng>? aoMoverDestino;
  final double altura;

  @override
  State<MapaRotaVan> createState() => _MapaRotaVanState();
}

class _MapaRotaVanState extends State<MapaRotaVan> {
  GoogleMapController? _controle;

  @override
  void didUpdateWidget(MapaRotaVan antigo) {
    super.didUpdateWidget(antigo);
    // Acompanha a van enquanto ela se move.
    if (widget.van != null && widget.van != antigo.van) {
      _controle?.animateCamera(CameraUpdate.newLatLngBounds(_limites(), 64));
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
          icon: BitmapDescriptor.defaultMarkerWithHue(BitmapDescriptor.hueAzure),
          infoWindow: InfoWindow(title: widget.vanDesatualizada ? 'Van (posição desatualizada)' : 'Van'),
        ),
    };

    return SizedBox(
      height: widget.altura,
      child: ClipRRect(
        borderRadius: BorderRadius.circular(12),
        child: GoogleMap(
          initialCameraPosition: CameraPosition(target: widget.destino, zoom: 16),
          markers: marcadores,
          onTap: widget.aoMoverDestino,
          myLocationButtonEnabled: false,
          mapToolbarEnabled: false,
          onMapCreated: (c) {
            _controle = c;
            if (widget.van != null) c.animateCamera(CameraUpdate.newLatLngBounds(_limites(), 64));
          },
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
      decoration: BoxDecoration(color: tema.colorScheme.surfaceContainerHighest, borderRadius: BorderRadius.circular(12)),
      child: Column(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          Icon(Icons.map_outlined, size: 40, color: tema.colorScheme.onSurfaceVariant),
          const SizedBox(height: 8),
          Text('Mapa indisponível (chave do Google Maps não configurada)', textAlign: TextAlign.center, style: tema.textTheme.bodySmall),
          const SizedBox(height: 12),
          Text('Embarque: ${fmt(destino)}', style: tema.textTheme.bodyMedium),
          if (van != null) Text('Van: ${fmt(van!)}', style: tema.textTheme.bodyMedium),
        ],
      ),
    );
  }
}
