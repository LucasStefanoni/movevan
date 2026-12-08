import 'package:material_ui/material_ui.dart';

import '../core/api.dart';

void mostrarErro(BuildContext context, Object erro) {
  final mensagem = erro is ApiException ? erro.mensagem : 'Algo deu errado. Tente novamente.';
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(content: Text(mensagem), backgroundColor: Theme.of(context).colorScheme.error));
}

void mostrarMensagem(BuildContext context, String mensagem) {
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(content: Text(mensagem)));
}

/// Campo de senha com o olho para mostrar/ocultar o que foi digitado (começa oculto).
class CampoSenha extends StatefulWidget {
  const CampoSenha({
    super.key,
    required this.controller,
    this.rotulo = 'Senha',
    this.validator,
    this.onFieldSubmitted,
    this.autofillHints,
  });

  final TextEditingController controller;
  final String rotulo;
  final String? Function(String?)? validator;
  final void Function(String)? onFieldSubmitted;
  final Iterable<String>? autofillHints;

  @override
  State<CampoSenha> createState() => _CampoSenhaState();
}

class _CampoSenhaState extends State<CampoSenha> {
  bool _oculta = true;

  @override
  Widget build(BuildContext context) => TextFormField(
        controller: widget.controller,
        obscureText: _oculta,
        autofillHints: widget.autofillHints,
        validator: widget.validator,
        onFieldSubmitted: widget.onFieldSubmitted,
        decoration: InputDecoration(
          labelText: widget.rotulo,
          border: const OutlineInputBorder(),
          suffixIcon: IconButton(
            tooltip: _oculta ? 'Mostrar senha' : 'Ocultar senha',
            icon: Icon(_oculta ? Icons.visibility_outlined : Icons.visibility_off_outlined),
            onPressed: () => setState(() => _oculta = !_oculta),
          ),
        ),
      );
}

/// Confirmação antes de ações que encerram algo (RN-14: cancelar espera exige confirmação).
Future<bool> confirmar(BuildContext context, {required String titulo, required String mensagem, required String acao}) async {
  final ok = await showDialog<bool>(
    context: context,
    builder: (c) => AlertDialog(
      title: Text(titulo),
      content: Text(mensagem),
      actions: [
        TextButton(onPressed: () => Navigator.pop(c, false), child: const Text('Voltar')),
        FilledButton(onPressed: () => Navigator.pop(c, true), child: Text(acao)),
      ],
    ),
  );
  return ok ?? false;
}

/// Carrega dados assíncronos com estados de carregando/erro/tentar de novo e puxar para atualizar.
class Carregavel<T> extends StatefulWidget {
  const Carregavel({super.key, required this.carregar, required this.construir});

  final Future<T> Function() carregar;
  final Widget Function(BuildContext context, T dados, Future<void> Function() recarregar) construir;

  @override
  State<Carregavel<T>> createState() => _CarregavelState<T>();
}

class _CarregavelState<T> extends State<Carregavel<T>> {
  late Future<T> _futuro = widget.carregar();

  Future<void> _recarregar() async {
    final f = widget.carregar();
    setState(() {
      _futuro = f; // bloco: com "=>" o setState receberia o Future e lançaria erro
    });
    await f.catchError((_) => null as T);
  }

  @override
  Widget build(BuildContext context) => FutureBuilder<T>(
        future: _futuro,
        builder: (context, s) {
          if (s.connectionState != ConnectionState.done) return const Center(child: CircularProgressIndicator());
          if (s.hasError) {
            return Center(
              child: Padding(
                padding: const EdgeInsets.all(24),
                child: Column(mainAxisSize: MainAxisSize.min, children: [
                  Text(s.error is ApiException ? (s.error as ApiException).mensagem : 'Não foi possível carregar.', textAlign: TextAlign.center),
                  const SizedBox(height: 12),
                  OutlinedButton(onPressed: _recarregar, child: const Text('Tentar de novo')),
                ]),
              ),
            );
          }
          return RefreshIndicator(onRefresh: _recarregar, child: widget.construir(context, s.data as T, _recarregar));
        },
      );
}

class Secao extends StatelessWidget {
  const Secao({super.key, required this.titulo, required this.filhos, this.acao});

  final String titulo;
  final List<Widget> filhos;
  final Widget? acao;

  @override
  Widget build(BuildContext context) => Card(
        margin: const EdgeInsets.only(bottom: 12),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Row(children: [
              Expanded(child: Text(titulo, style: Theme.of(context).textTheme.titleMedium)),
              ?acao,
            ]),
            const SizedBox(height: 8),
            ...filhos,
          ]),
        ),
      );
}

class Etiqueta extends StatelessWidget {
  const Etiqueta(this.texto, {super.key, this.cor});

  final String texto;
  final Color? cor;

  @override
  Widget build(BuildContext context) {
    final c = cor ?? Theme.of(context).colorScheme.secondaryContainer;
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 3),
      decoration: BoxDecoration(color: c, borderRadius: BorderRadius.circular(12)),
      child: Text(texto, style: Theme.of(context).textTheme.labelMedium),
    );
  }
}

/// Botão que mostra progresso enquanto a ação assíncrona roda e trata o erro.
class BotaoAcao extends StatefulWidget {
  const BotaoAcao({super.key, required this.texto, required this.aoPressionar, this.secundario = false, this.icone});

  final String texto;
  final Future<void> Function() aoPressionar;
  final bool secundario;
  final IconData? icone;

  @override
  State<BotaoAcao> createState() => _BotaoAcaoState();
}

class _BotaoAcaoState extends State<BotaoAcao> {
  bool _ocupado = false;

  Future<void> _executar() async {
    setState(() => _ocupado = true);
    try {
      await widget.aoPressionar();
    } catch (e) {
      if (mounted) mostrarErro(context, e);
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final filho = _ocupado
        ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2))
        : Text(widget.texto);
    final icone = widget.icone == null ? null : Icon(widget.icone);
    if (widget.secundario) {
      return icone == null
          ? OutlinedButton(onPressed: _ocupado ? null : _executar, child: filho)
          : OutlinedButton.icon(onPressed: _ocupado ? null : _executar, icon: icone, label: filho);
    }
    return icone == null
        ? FilledButton(onPressed: _ocupado ? null : _executar, child: filho)
        : FilledButton.icon(onPressed: _ocupado ? null : _executar, icon: icone, label: filho);
  }
}
