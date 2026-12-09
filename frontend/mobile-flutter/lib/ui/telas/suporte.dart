import 'package:material_ui/material_ui.dart';
import 'package:package_info_plus/package_info_plus.dart';
import 'package:url_launcher/url_launcher.dart';

import '../comum.dart';

/// WhatsApp do suporte MoveVan, só dígitos com DDI. Pode ser trocado no build com
/// `--dart-define=SUPORTE_WHATSAPP=55...` sem mudar o código.
const suporteWhatsApp = String.fromEnvironment('SUPORTE_WHATSAPP', defaultValue: '5511966309382');

/// Link que abre a conversa com o suporte no WhatsApp (app instalado ou WhatsApp Web).
/// A mensagem inicial é genérica: nenhum dado do usuário vai na URL.
Uri linkSuporteWhatsApp() => Uri.https('wa.me', '/$suporteWhatsApp', {'text': 'Olá! Preciso de ajuda com o app MoveVan.'});

/// Ajuda e suporte: acessível logado ou não (quem não consegue entrar também precisa de ajuda).
class TelaSuporte extends StatelessWidget {
  const TelaSuporte({super.key});

  Future<void> _faleConosco(BuildContext context) async {
    final abriu = await launchUrl(linkSuporteWhatsApp(), mode: LaunchMode.externalApplication).catchError((_) => false);
    if (!abriu && context.mounted) {
      mostrarMensagem(context, 'Não foi possível abrir o WhatsApp. Fale com a gente pelo número +55 11 96630-9382.');
    }
  }

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: const Text('Ajuda e suporte')),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        Container(
          padding: const EdgeInsets.symmetric(vertical: 28, horizontal: 16),
          decoration: BoxDecoration(color: tema.colorScheme.primaryContainer, borderRadius: BorderRadius.circular(16)),
          child: Column(children: [
            Icon(Icons.support_agent, size: 56, color: tema.colorScheme.onPrimaryContainer),
            const SizedBox(height: 12),
            Text('Estamos aqui para ajudar',
                textAlign: TextAlign.center,
                style: tema.textTheme.titleLarge?.copyWith(color: tema.colorScheme.onPrimaryContainer, fontWeight: FontWeight.w600)),
          ]),
        ),
        const SizedBox(height: 16),
        Card(
          margin: EdgeInsets.zero,
          child: ListTile(
            leading: const Icon(Icons.forum_outlined),
            title: const Text('Fale conosco'),
            subtitle: const Text('Converse com o suporte pelo WhatsApp'),
            trailing: const Icon(Icons.chevron_right),
            onTap: () => _faleConosco(context),
          ),
        ),
        const SizedBox(height: 24),
        const VersaoDoApp(),
      ]),
    );
  }
}

/// Versão instalada, lida do próprio pacote (vem do `version:` do pubspec no build), para o suporte saber qual
/// versão a pessoa tem. Não precisa ser alterada à mão: muda sozinha a cada nova versão gerada.
class VersaoDoApp extends StatelessWidget {
  const VersaoDoApp({super.key});

  static final Future<PackageInfo> _info = PackageInfo.fromPlatform();

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return FutureBuilder<PackageInfo>(
      future: _info,
      builder: (context, s) {
        final versao = s.data?.version;
        if (versao == null || versao.isEmpty) return const SizedBox.shrink();
        return Text('MoveVan versão $versao',
            textAlign: TextAlign.center, style: tema.textTheme.bodySmall?.copyWith(color: tema.colorScheme.onSurfaceVariant));
      },
    );
  }
}
