import 'package:material_ui/material_ui.dart';

import '../../core/api.dart';
import '../../core/formatacao.dart';
import '../../core/modelos.dart';
import '../../gps/rastreador.dart';
import '../app.dart';
import '../comum.dart';
import '../servicos.dart';

/// Início do motorista (spec 2): código para os responsáveis, veículo e compartilhamento de GPS (RF-11).
class TelaInicioMotorista extends StatefulWidget {
  const TelaInicioMotorista({super.key});

  @override
  State<TelaInicioMotorista> createState() => _TelaInicioMotoristaState();
}

class _TelaInicioMotoristaState extends State<TelaInicioMotorista> {
  Key _chave = UniqueKey();

  @override
  Widget build(BuildContext context) {
    final perfil = context.servicos.sessao.perfil!;
    return Scaffold(
      appBar: AppBar(title: const Text('MoveVan · Motorista'), actions: acoesBarra(context)),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        const _CartaoGps(),
        Secao(titulo: 'Seu código', filhos: [
          Text(perfil.codigoMotorista ?? '—', style: Theme.of(context).textTheme.displaySmall?.copyWith(letterSpacing: 8)),
          const Text('Informe este código aos responsáveis para que solicitem o vínculo dos passageiros.'),
        ]),
        Carregavel<Veiculo?>(
          key: _chave,
          carregar: () => context.servicos.api.veiculo(),
          construir: (context, veiculo, _) => _CartaoVeiculo(veiculo: veiculo, aoSalvar: () => setState(() => _chave = UniqueKey())),
        ),
        Carregavel<ChaveRotas>(
          carregar: () => context.servicos.api.chaveRotas(),
          construir: (context, chave, recarregar) => _CartaoChaveRotas(chave: chave, aoMudar: recarregar),
        ),
      ]),
    );
  }
}

class _CartaoGps extends StatelessWidget {
  const _CartaoGps();

  Future<void> _iniciar(BuildContext context, Rastreador r) async {
    // Explicação antes do pedido de permissão do sistema (spec 11; exigência das lojas para localização em 2º plano).
    final ok = await confirmar(
      context,
      titulo: 'Compartilhar localização',
      mensagem: 'Enquanto o compartilhamento estiver ligado, o MoveVan usa a localização do aparelho — inclusive com a '
          'tela bloqueada — para mostrar a van e a previsão de chegada só aos responsáveis que estão aguardando seus '
          'passageiros. Você pode parar a qualquer momento.',
      acao: 'Ligar',
    );
    if (ok) await r.iniciar();
  }

  @override
  Widget build(BuildContext context) {
    final r = context.servicos.rastreador;
    return ListenableBuilder(
      listenable: r,
      builder: (context, _) {
        final tema = Theme.of(context);
        final ativo = r.estado == EstadoRastreador.compartilhando;
        return Card(
          margin: const EdgeInsets.only(bottom: 12),
          color: ativo ? tema.colorScheme.primaryContainer : null,
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Row(children: [
                Icon(ativo ? Icons.gps_fixed : Icons.gps_off, size: 32),
                const SizedBox(width: 12),
                Expanded(
                  child: Text(ativo ? 'Compartilhando localização' : 'Localização desligada', style: tema.textTheme.titleMedium),
                ),
              ]),
              const SizedBox(height: 8),
              if (ativo) ...[
                Text(r.ultimaCaptura == null
                    ? 'Aguardando o primeiro sinal de GPS...'
                    : 'Última posição: ${Fmt.hora(r.ultimaCaptura!)}'
                        '${r.ultimaPrecisao == null ? '' : ' · precisão ${r.ultimaPrecisao!.round()} m'}'),
                if (r.ultimoEnvio != null) Text('Último envio: ${Fmt.hora(r.ultimoEnvio!)}'),
                if (r.pendentes > 0) Text(r.pendentes == 1 ? '1 posição aguardando envio' : '${r.pendentes} posições aguardando envio'),
              ],
              if (r.mensagem != null)
                Padding(padding: const EdgeInsets.only(top: 8), child: Text(r.mensagem!, style: TextStyle(color: tema.colorScheme.error))),
              const SizedBox(height: 12),
              if (r.estado == EstadoRastreador.iniciando)
                const LinearProgressIndicator()
              else if (ativo)
                BotaoAcao(texto: 'Parar compartilhamento', secundario: true, icone: Icons.stop, aoPressionar: r.parar)
              else ...[
                BotaoAcao(texto: r.sessaoAberta ? 'Retomar rota' : 'Iniciar rota', icone: Icons.play_arrow,
                    aoPressionar: () => _iniciar(context, r)),
                if (r.sessaoAberta)
                  Padding(
                    padding: const EdgeInsets.only(top: 8),
                    child: BotaoAcao(texto: 'Encerrar rota', secundario: true, icone: Icons.stop, aoPressionar: r.parar),
                  ),
              ],
              const SizedBox(height: 8),
              Text('Parar o compartilhamento não encerra a espera dos responsáveis: eles veem que a localização está indisponível.',
                  style: tema.textTheme.bodySmall),
            ]),
          ),
        );
      },
    );
  }
}

class _CartaoVeiculo extends StatefulWidget {
  const _CartaoVeiculo({required this.veiculo, required this.aoSalvar});

  final Veiculo? veiculo;
  final VoidCallback aoSalvar;

  @override
  State<_CartaoVeiculo> createState() => _CartaoVeiculoState();
}

class _CartaoVeiculoState extends State<_CartaoVeiculo> {
  late bool _editando = widget.veiculo == null;
  late final _modelo = TextEditingController(text: widget.veiculo?.modelo);
  late final _placa = TextEditingController(text: widget.veiculo?.placa);
  late final _ano = TextEditingController(text: widget.veiculo?.ano.toString());
  late final _cor = TextEditingController(text: widget.veiculo?.cor);
  ApiException? _erro;

  @override
  Widget build(BuildContext context) {
    final v = widget.veiculo;
    if (!_editando && v != null) {
      return Secao(
        titulo: 'Veículo',
        acao: TextButton(onPressed: () => setState(() => _editando = true), child: const Text('Editar')),
        filhos: [Text('${v.modelo} · ${v.cor}'), Text('Placa ${v.placa} · ${v.ano}')],
      );
    }
    InputDecoration dec(String rotulo, String campo) =>
        InputDecoration(labelText: rotulo, border: const OutlineInputBorder(), isDense: true, errorText: _erro?.campo(campo));
    return Secao(titulo: v == null ? 'Cadastre seu veículo' : 'Editar veículo', filhos: [
      TextField(controller: _modelo, decoration: dec('Modelo', 'modelo')),
      const SizedBox(height: 8),
      TextField(controller: _placa, decoration: dec('Placa (ABC1D23)', 'placa'), textCapitalization: TextCapitalization.characters),
      const SizedBox(height: 8),
      Row(children: [
        Expanded(child: TextField(controller: _ano, decoration: dec('Ano', 'ano'), keyboardType: TextInputType.number)),
        const SizedBox(width: 8),
        Expanded(child: TextField(controller: _cor, decoration: dec('Cor', 'cor'))),
      ]),
      const SizedBox(height: 12),
      BotaoAcao(
        texto: 'Salvar veículo',
        aoPressionar: () async {
          try {
            await context.servicos.api.salvarVeiculo(_modelo.text.trim(), _placa.text.trim(), int.tryParse(_ano.text) ?? 0, _cor.text.trim());
            setState(() => _erro = null);
            widget.aoSalvar();
          } on ApiException catch (e) {
            setState(() => _erro = e);
            rethrow;
          }
        },
      ),
    ]);
  }
}

/// Chave Google própria do motorista (Routes API): a previsão de chegada da van dele é cobrada na conta Google dele.
/// A chave nunca volta do servidor; o app mostra só os 4 últimos caracteres.
class _CartaoChaveRotas extends StatefulWidget {
  const _CartaoChaveRotas({required this.chave, required this.aoMudar});

  final ChaveRotas chave;
  final Future<void> Function() aoMudar;

  @override
  State<_CartaoChaveRotas> createState() => _CartaoChaveRotasState();
}

class _CartaoChaveRotasState extends State<_CartaoChaveRotas> {
  bool _editando = false;
  bool _oculta = true;
  final _campo = TextEditingController();
  ApiException? _erro;

  @override
  void dispose() {
    _campo.dispose();
    super.dispose();
  }

  Future<void> _salvar() async {
    try {
      await context.servicos.api.salvarChaveRotas(_campo.text.trim());
      _campo.clear();
      setState(() {
        _erro = null;
        _editando = false;
      });
      await widget.aoMudar();
    } on ApiException catch (e) {
      setState(() => _erro = e);
      rethrow;
    }
  }

  Future<void> _remover() async {
    final ok = await confirmar(
      context,
      titulo: 'Remover chave',
      mensagem: 'Sem a chave, os responsáveis continuam vendo a van no mapa, mas sem a previsão de chegada.',
      acao: 'Remover',
    );
    if (!ok || !mounted) return;
    await context.servicos.api.removerChaveRotas();
    await widget.aoMudar();
  }

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final c = widget.chave;
    if (!_editando) {
      return Secao(
        titulo: 'Previsão de chegada',
        acao: c.configurada ? TextButton(onPressed: () => setState(() => _editando = true), child: const Text('Trocar')) : null,
        filhos: c.configurada
            ? [
                Row(children: [
                  Icon(Icons.check_circle, color: tema.colorScheme.primary, size: 20),
                  const SizedBox(width: 8),
                  Expanded(child: Text('Chave Google cadastrada (final ${c.final_})')),
                ]),
                if (c.dataAtualizacao != null)
                  Text('Atualizada em ${Fmt.dataHora(c.dataAtualizacao!.toLocal())}', style: tema.textTheme.bodySmall),
                const SizedBox(height: 4),
                const Text('Os responsáveis recebem a previsão de chegada da sua van. As consultas são cobradas na sua conta Google.'),
                const SizedBox(height: 12),
                BotaoAcao(texto: 'Remover chave', secundario: true, icone: Icons.delete_outline, aoPressionar: _remover),
              ]
            : [
                const Text('Para os responsáveis verem em quantos minutos a van chega, cadastre a sua chave da Google Maps '
                    'Platform (Routes API). As consultas são cobradas na sua conta Google.'),
                const SizedBox(height: 4),
                Text('Sem a chave, a van aparece no mapa normalmente, mas sem a previsão de chegada.', style: tema.textTheme.bodySmall),
                const SizedBox(height: 12),
                BotaoAcao(texto: 'Cadastrar chave', icone: Icons.key, aoPressionar: () async => setState(() => _editando = true)),
              ],
      );
    }

    return Secao(titulo: c.configurada ? 'Trocar chave Google' : 'Cadastrar chave Google', filhos: [
      const _ComoConseguirChave(),
      const SizedBox(height: 12),
      TextField(
        controller: _campo,
        obscureText: _oculta,
        autocorrect: false,
        enableSuggestions: false,
        decoration: InputDecoration(
          labelText: 'Chave da API (começa com AIza)',
          border: const OutlineInputBorder(),
          isDense: true,
          errorText: _erro?.campo('chave') ?? _erro?.mensagem,
          errorMaxLines: 4,
          suffixIcon: IconButton(
            tooltip: _oculta ? 'Mostrar' : 'Ocultar',
            icon: Icon(_oculta ? Icons.visibility : Icons.visibility_off),
            onPressed: () => setState(() => _oculta = !_oculta),
          ),
        ),
      ),
      const SizedBox(height: 4),
      Text('Ao salvar, o MoveVan faz um teste com o Google (1 consulta na sua conta).', style: tema.textTheme.bodySmall),
      const SizedBox(height: 12),
      BotaoAcao(texto: 'Salvar chave', aoPressionar: _salvar),
      const SizedBox(height: 8),
      BotaoAcao(
        texto: 'Cancelar',
        secundario: true,
        aoPressionar: () async => setState(() {
          _campo.clear();
          _erro = null;
          _editando = false;
        }),
      ),
    ]);
  }
}

class _ComoConseguirChave extends StatelessWidget {
  const _ComoConseguirChave();

  @override
  Widget build(BuildContext context) {
    return ExpansionTile(
      tilePadding: EdgeInsets.zero,
      childrenPadding: const EdgeInsets.only(bottom: 8),
      expandedCrossAxisAlignment: CrossAxisAlignment.start,
      title: const Text('Como conseguir a chave'),
      children: const [
        Text('1. Entre em console.cloud.google.com com a sua conta Google e crie um projeto.'),
        Text('2. Ative o faturamento do projeto (o Google dá uma cota gratuita mensal).'),
        Text('3. Em "APIs e serviços", ative a "Routes API".'),
        Text('4. Em "Credenciais", crie uma chave de API e restrinja-a à Routes API.'),
        Text('5. Copie a chave e cole abaixo. Dica: crie um alerta de orçamento para acompanhar os gastos.'),
      ],
    );
  }
}
