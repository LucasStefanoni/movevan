import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api.dart';
import '../../core/formatacao.dart';
import '../../core/modelos.dart';
import '../comum.dart';
import '../servicos.dart';
import '../tema.dart';

class _Moldura extends StatelessWidget {
  const _Moldura({required this.titulo, required this.filhos});

  final String titulo;
  final List<Widget> filhos;

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(titulo), actions: const [BotaoTema()]),
        body: SafeArea(
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 480),
              child: ListView(padding: const EdgeInsets.all(24), children: filhos),
            ),
          ),
        ),
      );
}

// ============================================================ login

class TelaLogin extends StatefulWidget {
  const TelaLogin({super.key});

  @override
  State<TelaLogin> createState() => _TelaLoginState();
}

class _TelaLoginState extends State<TelaLogin> {
  final _form = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _senha = TextEditingController();

  Future<void> _entrar() async {
    if (!_form.currentState!.validate()) return;
    await context.servicos.sessao.entrar(_email.text.trim(), _senha.text);
  }

  @override
  Widget build(BuildContext context) => _Moldura(titulo: 'RotaVan', filhos: [
        const SizedBox(height: 24),
        Icon(Icons.directions_bus_filled, size: 64, color: Theme.of(context).colorScheme.primary),
        const SizedBox(height: 8),
        Text('Transporte escolar acompanhado', textAlign: TextAlign.center, style: Theme.of(context).textTheme.titleMedium),
        const SizedBox(height: 24),
        Form(
          key: _form,
          child: Column(children: [
            TextFormField(
              controller: _email,
              decoration: const InputDecoration(labelText: 'E-mail', border: OutlineInputBorder()),
              keyboardType: TextInputType.emailAddress,
              autofillHints: const [AutofillHints.email],
              validator: (v) => Fmt.emailValido(v ?? '') ? null : 'Informe um e-mail válido.',
            ),
            const SizedBox(height: 12),
            CampoSenha(
              controller: _senha,
              autofillHints: const [AutofillHints.password],
              validator: (v) => (v ?? '').isEmpty ? 'Informe a senha.' : null,
              onFieldSubmitted: (_) => _entrar().catchError((Object e) {
                if (context.mounted) mostrarErro(context, e);
              }),
            ),
          ]),
        ),
        const SizedBox(height: 16),
        BotaoAcao(texto: 'Entrar', aoPressionar: _entrar),
        TextButton(onPressed: () => context.push('/recuperar-senha'), child: const Text('Esqueci minha senha')),
        const Divider(height: 32),
        OutlinedButton(onPressed: () => context.push('/cadastro'), child: const Text('Criar conta')),
        const SizedBox(height: 8),
        TextButton.icon(
          onPressed: () => context.push('/suporte'),
          icon: const Icon(Icons.support_agent),
          label: const Text('Precisa de ajuda? Fale conosco'),
        ),
      ]);
}

// ============================================================ cadastro (RF-01)

class TelaCadastro extends StatefulWidget {
  const TelaCadastro({super.key});

  @override
  State<TelaCadastro> createState() => _TelaCadastroState();
}

class _TelaCadastroState extends State<TelaCadastro> {
  final _form = GlobalKey<FormState>();
  final _nome = TextEditingController();
  final _email = TextEditingController();
  final _cpf = TextEditingController();
  final _telefone = TextEditingController();
  final _senha = TextEditingController();
  TipoUsuario _tipo = TipoUsuario.RESPONSAVEL;
  late final Future<List<DocumentoLegal>> _documentos = context.servicos.api.documentosVigentes();
  final Set<int> _aceitos = {};
  ApiException? _erro;

  Future<void> _cadastrar(List<DocumentoLegal> docs) async {
    setState(() => _erro = null);
    if (!_form.currentState!.validate()) return;
    if (_aceitos.length != docs.length) {
      mostrarMensagem(context, 'Leia e aceite os Termos de Uso e a Política de Privacidade.');
      return;
    }
    try {
      await context.servicos.api.registrar(
        tipo: _tipo,
        nome: _nome.text.trim(),
        email: _email.text.trim(),
        cpf: Fmt.somenteDigitos(_cpf.text),
        telefone: Fmt.somenteDigitos(_telefone.text),
        senha: _senha.text,
        documentosAceitos: _aceitos.toList(),
      );
    } on ApiException catch (e) {
      setState(() => _erro = e);
      _form.currentState!.validate();
      rethrow;
    }
    if (!mounted) return;
    await context.servicos.sessao.entrar(_email.text.trim(), _senha.text); // vai para "aguardando aprovação"
  }

  String? _doServidor(String campo) => _erro?.campo(campo);

  void _ler(DocumentoLegal d) => showDialog<void>(
        context: context,
        builder: (c) => AlertDialog(
          title: Text('${d.titulo} (versão ${d.versao})'),
          content: SingleChildScrollView(child: Text(d.conteudo)),
          actions: [TextButton(onPressed: () => Navigator.pop(c), child: const Text('Fechar'))],
        ),
      );

  @override
  Widget build(BuildContext context) => _Moldura(titulo: 'Criar conta', filhos: [
        Text('Você é', style: Theme.of(context).textTheme.labelLarge),
        const SizedBox(height: 8),
        SegmentedButton<TipoUsuario>(
          segments: const [
            ButtonSegment(value: TipoUsuario.RESPONSAVEL, label: Text('Responsável'), icon: Icon(Icons.family_restroom)),
            ButtonSegment(value: TipoUsuario.MOTORISTA, label: Text('Motorista'), icon: Icon(Icons.airport_shuttle)),
          ],
          selected: {_tipo},
          onSelectionChanged: (s) => setState(() => _tipo = s.first),
        ),
        const SizedBox(height: 16),
        Form(
          key: _form,
          child: Column(children: [
            _campo(_nome, 'Nome completo', validar: (v) => v.trim().length < 3 ? 'Informe o nome completo.' : _doServidor('nomeCompleto')),
            _campo(_email, 'E-mail', teclado: TextInputType.emailAddress,
                validar: (v) => Fmt.emailValido(v) ? _doServidor('email') : 'E-mail inválido.'),
            _campo(_cpf, 'CPF', teclado: TextInputType.number, validar: (v) => Fmt.cpfValido(v) ? _doServidor('cpf') : 'CPF inválido.'),
            _campo(_telefone, 'Celular com DDD', teclado: TextInputType.phone,
                validar: (v) => Fmt.celularValido(v) ? _doServidor('telefone') : 'Informe DDD + 9 dígitos.'),
            _campo(_senha, 'Senha', oculto: true, validar: (v) => Fmt.senhaValida(v) ?? _doServidor('senha')),
          ]),
        ),
        FutureBuilder<List<DocumentoLegal>>(
          future: _documentos,
          builder: (context, s) {
            if (!s.hasData) return const Padding(padding: EdgeInsets.all(16), child: LinearProgressIndicator());
            final docs = s.data!;
            return Column(children: [
              for (final d in docs)
                CheckboxListTile(
                  contentPadding: EdgeInsets.zero,
                  value: _aceitos.contains(d.id),
                  onChanged: (v) => setState(() => v == true ? _aceitos.add(d.id) : _aceitos.remove(d.id)),
                  title: Text('Li e aceito: ${d.titulo}'),
                  subtitle: Align(
                    alignment: Alignment.centerLeft,
                    child: TextButton(onPressed: () => _ler(d), child: const Text('Ler documento')),
                  ),
                ),
              const SizedBox(height: 8),
              BotaoAcao(texto: 'Criar conta', aoPressionar: () => _cadastrar(docs)),
              const SizedBox(height: 8),
              Text('Sua conta será analisada pela equipe RotaVan antes de liberar o uso.',
                  textAlign: TextAlign.center, style: Theme.of(context).textTheme.bodySmall),
            ]);
          },
        ),
      ]);

  Widget _campo(TextEditingController c, String rotulo,
          {required String? Function(String) validar, TextInputType? teclado, bool oculto = false}) =>
      Padding(
        padding: const EdgeInsets.only(bottom: 12),
        child: oculto
            ? CampoSenha(controller: c, rotulo: rotulo, validator: (v) => validar(v ?? ''))
            : TextFormField(
                controller: c,
                decoration: InputDecoration(labelText: rotulo, border: const OutlineInputBorder()),
                keyboardType: teclado,
                validator: (v) => validar(v ?? ''),
              ),
      );
}

// ============================================================ recuperação de senha (RF-17)

class TelaRecuperarSenha extends StatefulWidget {
  const TelaRecuperarSenha({super.key});

  @override
  State<TelaRecuperarSenha> createState() => _TelaRecuperarSenhaState();
}

class _TelaRecuperarSenhaState extends State<TelaRecuperarSenha> {
  final _email = TextEditingController();
  final _codigo = TextEditingController();
  final _senha = TextEditingController();
  bool _enviado = false;

  @override
  Widget build(BuildContext context) => _Moldura(titulo: 'Recuperar senha', filhos: [
        if (!_enviado) ...[
          const Text('Informe seu e-mail. Se houver uma conta, enviaremos um código válido por 15 minutos.'),
          const SizedBox(height: 16),
          TextField(controller: _email, decoration: const InputDecoration(labelText: 'E-mail', border: OutlineInputBorder())),
          const SizedBox(height: 16),
          BotaoAcao(
            texto: 'Enviar código',
            aoPressionar: () async {
              await context.servicos.api.esqueciSenha(_email.text.trim());
              setState(() => _enviado = true);
            },
          ),
        ] else ...[
          const Text('Se o e-mail estiver cadastrado, você receberá um código. Cole-o abaixo e escolha a nova senha.'),
          const SizedBox(height: 16),
          TextField(controller: _codigo, decoration: const InputDecoration(labelText: 'Código recebido', border: OutlineInputBorder())),
          const SizedBox(height: 12),
          CampoSenha(controller: _senha, rotulo: 'Nova senha'),
          const SizedBox(height: 16),
          BotaoAcao(
            texto: 'Redefinir senha',
            aoPressionar: () async {
              final erro = Fmt.senhaValida(_senha.text);
              if (erro != null) throw ApiException(400, erro);
              await context.servicos.api.redefinirSenha(_codigo.text.trim(), _senha.text);
              if (!context.mounted) return;
              mostrarMensagem(context, 'Senha alterada. Entre com a nova senha.');
              context.go('/login');
            },
          ),
        ],
      ]);
}

// ============================================================ cadastro pendente / rejeitado (RN-01)

class TelaSituacaoCadastro extends StatelessWidget {
  const TelaSituacaoCadastro({super.key});

  @override
  Widget build(BuildContext context) {
    final sessao = context.servicos.sessao;
    return ListenableBuilder(
      listenable: sessao,
      builder: (context, _) {
        final p = sessao.perfil;
        if (p == null) return const Scaffold(body: Center(child: CircularProgressIndicator()));
        final rejeitado = p.statusCadastro == StatusCadastro.REJEITADO;
        return Scaffold(
          appBar: AppBar(title: const Text('Seu cadastro'), actions: [
            const BotaoTema(),
            IconButton(tooltip: 'Notificações', icon: const Icon(Icons.notifications_outlined), onPressed: () => context.push('/notificacoes')),
            IconButton(tooltip: 'Minha conta', icon: const Icon(Icons.account_circle_outlined), onPressed: () => context.push('/conta')),
          ]),
          body: RefreshIndicator(
            onRefresh: sessao.recarregarPerfil,
            child: ListView(padding: const EdgeInsets.all(24), children: [
              Icon(rejeitado ? Icons.error_outline : Icons.hourglass_top, size: 56,
                  color: rejeitado ? Theme.of(context).colorScheme.error : Theme.of(context).colorScheme.primary),
              const SizedBox(height: 16),
              Text(rejeitado ? 'Cadastro não aprovado' : 'Cadastro em análise',
                  textAlign: TextAlign.center, style: Theme.of(context).textTheme.headlineSmall),
              const SizedBox(height: 8),
              Text(
                rejeitado
                    ? 'Motivo: ${p.motivoReprovacao ?? '—'}\nCorrija os dados abaixo e reenvie para nova análise.'
                    : 'Olá, ${p.nomeCompleto.split(' ').first}! Assim que a equipe aprovar, você recebe uma notificação. '
                        'Puxe para baixo para atualizar.',
                textAlign: TextAlign.center,
              ),
              if (rejeitado) ...[const SizedBox(height: 24), _ReenvioCadastro(perfil: p)],
              const SizedBox(height: 16),
              TextButton.icon(
                onPressed: () => context.push('/suporte'),
                icon: const Icon(Icons.support_agent),
                label: const Text('Dúvidas? Fale conosco'),
              ),
            ]),
          ),
        );
      },
    );
  }
}

class _ReenvioCadastro extends StatefulWidget {
  const _ReenvioCadastro({required this.perfil});

  final Perfil perfil;

  @override
  State<_ReenvioCadastro> createState() => _ReenvioCadastroState();
}

class _ReenvioCadastroState extends State<_ReenvioCadastro> {
  late final _nome = TextEditingController(text: widget.perfil.nomeCompleto);
  late final _cpf = TextEditingController(text: Fmt.cpf(widget.perfil.cpf));
  late final _telefone = TextEditingController(text: Fmt.telefone(widget.perfil.telefone));

  @override
  Widget build(BuildContext context) => Column(children: [
        TextField(controller: _nome, decoration: const InputDecoration(labelText: 'Nome completo', border: OutlineInputBorder())),
        const SizedBox(height: 12),
        TextField(controller: _cpf, decoration: const InputDecoration(labelText: 'CPF', border: OutlineInputBorder())),
        const SizedBox(height: 12),
        TextField(controller: _telefone, decoration: const InputDecoration(labelText: 'Celular', border: OutlineInputBorder())),
        const SizedBox(height: 16),
        BotaoAcao(
          texto: 'Reenviar para análise',
          aoPressionar: () async {
            final perfil = await context.servicos.api.reenviarCadastro(
                nome: _nome.text.trim(), cpf: Fmt.somenteDigitos(_cpf.text), telefone: Fmt.somenteDigitos(_telefone.text));
            if (!context.mounted) return;
            context.servicos.sessao.atualizarPerfil(perfil);
            mostrarMensagem(context, 'Cadastro reenviado. Aguarde a nova análise.');
          },
        ),
      ]);
}
