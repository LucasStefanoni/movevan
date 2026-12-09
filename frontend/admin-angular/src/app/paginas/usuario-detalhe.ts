import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { Observable, filter, finalize, switchMap } from 'rxjs';
import { AdminApi } from '../core/api';
import { Feedback } from '../core/feedback';
import { CadastroDetalhe, DecisaoCadastro } from '../core/modelos';
import { CampoComponent, DadosConfirmacao, StatusComponent, confirmar } from '../shared/componentes';
import { CpfPipe, DataHoraPipe, RotuloPipe, TelefonePipe, rotulo } from '../shared/formatacao';
import { HistoricoComponent } from '../shared/historico';
import { ChaveRotasComponent } from './chave-rotas';

type Acao = 'aprovar' | 'rejeitar' | 'bloquear' | 'desativar' | 'reativar';

/** Detalhe da conta com os dados para decisão, ações com confirmação e histórico (spec 11). */
@Component({
  selector: 'rv-usuario-detalhe',
  imports: [MatCardModule, MatButtonModule, MatIconModule, MatProgressBarModule, RouterLink, StatusComponent, CampoComponent,
    HistoricoComponent, ChaveRotasComponent, CpfPipe, TelefonePipe, DataHoraPipe, RotuloPipe],
  template: `
    <a mat-button routerLink="/usuarios"><mat-icon>arrow_back</mat-icon> Contas</a>
    @if (ocupado()) { <mat-progress-bar mode="indeterminate" /> }

    @if (usuario(); as u) {
      <div class="titulo">
        <h1>{{ u.nomeCompleto }}</h1>
        <rv-status [valor]="u.statusCadastro" />
      </div>

      <div class="acoes">
        @for (a of acoesDisponiveis(); track a) {
          @if (a === 'bloquear' || a === 'desativar') {
            <button mat-stroked-button class="botao-destrutivo" [disabled]="ocupado()" (click)="executar(a)">{{ textos[a].botao }}</button>
          } @else {
            <button mat-flat-button [class.botao-destrutivo]="a === 'rejeitar'" [disabled]="ocupado()"
                    (click)="executar(a)">{{ textos[a].botao }}</button>
          }
        }
      </div>

      <mat-card appearance="outlined">
        <mat-card-content class="grade-campos">
          <rv-campo rotulo="Perfil">{{ u.tipoUsuario | rotulo }}</rv-campo>
          <rv-campo rotulo="E-mail">{{ u.email }}</rv-campo>
          <rv-campo rotulo="CPF">{{ u.cpf | cpf }}</rv-campo>
          <rv-campo rotulo="Celular">{{ u.telefone | telefone }}</rv-campo>
          <rv-campo rotulo="Cadastro em">{{ u.dataCadastro | dataHora }}</rv-campo>
          @if (u.codigoMotorista) { <rv-campo rotulo="Código do motorista"><strong>{{ u.codigoMotorista }}</strong></rv-campo> }
          @if (u.dataAprovacao) {
            <rv-campo rotulo="Aprovado em">{{ u.dataAprovacao | dataHora }} · usuário #{{ u.aprovadoPorUsuarioId }}</rv-campo>
          }
          @if (u.dataRejeicao) {
            <rv-campo rotulo="Rejeitado em">{{ u.dataRejeicao | dataHora }} · usuário #{{ u.rejeitadoPorUsuarioId }}</rv-campo>
          }
          @if (u.motivoReprovacao) { <rv-campo rotulo="Motivo da rejeição">{{ u.motivoReprovacao }}</rv-campo> }
        </mat-card-content>
      </mat-card>

      @if (u.tipoUsuario === 'MOTORISTA') {
        <h2>Previsão de chegada</h2>
        <p class="explicacao">Chave Google (Routes API) usada para calcular a previsão de chegada da van. O motorista também
          pode cadastrá-la no app; é a mesma configuração.</p>
        <rv-chave-rotas [usuarioId]="u.id" (alterada)="versao.update(v => v + 1)" />
      }

      <h2>Histórico</h2>
      <mat-card appearance="outlined">
        <mat-card-content><rv-historico entidade="Usuario" [entidadeId]="u.id" [versao]="versao()" /></mat-card-content>
      </mat-card>
    }
  `,
  styles: `
    .titulo { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
    .titulo h1 { margin: 8px 0; }
    .acoes { display: flex; gap: 8px; flex-wrap: wrap; margin-bottom: 16px; }
    .explicacao { margin: -8px 0 12px; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class UsuarioDetalhePage {
  private readonly api = inject(AdminApi);
  private readonly feedback = inject(Feedback);
  private readonly dialog = inject(MatDialog);

  /** Parâmetro de rota :id. */
  readonly id = input.required<string>();

  protected readonly usuario = signal<CadastroDetalhe | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly versao = signal(0);

  protected readonly textos: Record<Acao, { botao: string; confirmacao: Omit<DadosConfirmacao, 'mensagem'>; sucesso: string }> = {
    aprovar: { botao: 'Aprovar cadastro', confirmacao: { titulo: 'Aprovar cadastro', textoConfirmar: 'Aprovar' }, sucesso: 'Cadastro aprovado.' },
    rejeitar: { botao: 'Rejeitar', confirmacao: { titulo: 'Rejeitar cadastro', textoConfirmar: 'Rejeitar', exigirMotivo: true, destrutivo: true }, sucesso: 'Cadastro rejeitado.' },
    bloquear: { botao: 'Bloquear', confirmacao: { titulo: 'Bloquear conta', textoConfirmar: 'Bloquear', exigirMotivo: true, destrutivo: true }, sucesso: 'Conta bloqueada.' },
    desativar: { botao: 'Desativar', confirmacao: { titulo: 'Desativar conta', textoConfirmar: 'Desativar', exigirMotivo: true, destrutivo: true }, sucesso: 'Conta desativada.' },
    reativar: { botao: 'Reativar', confirmacao: { titulo: 'Reativar conta', textoConfirmar: 'Reativar', exigirMotivo: true }, sucesso: 'Conta reativada.' },
  };

  /** Transições permitidas pelo backend para o status atual. */
  protected readonly acoesDisponiveis = computed<Acao[]>(() => {
    switch (this.usuario()?.statusCadastro) {
      case 'PENDENTE': return ['aprovar', 'rejeitar', 'bloquear', 'desativar'];
      case 'APROVADO':
      case 'REJEITADO': return ['bloquear', 'desativar'];
      case 'BLOQUEADO': return ['reativar', 'desativar'];
      case 'DESATIVADO': return ['reativar'];
      default: return [];
    }
  });

  constructor() {
    effect(() => this.carregar(Number(this.id())));
  }

  protected executar(acao: Acao): void {
    const u = this.usuario();
    if (!u) return;
    confirmar(this.dialog, { ...this.textos[acao].confirmacao, mensagem: this.mensagem(acao, u) })
      .pipe(
        filter((motivo): motivo is string => motivo !== undefined),
        switchMap((motivo) => {
          this.ocupado.set(true);
          return this.chamar(acao, u.id, motivo).pipe(finalize(() => this.ocupado.set(false)));
        }),
      )
      .subscribe({
        next: (decisao) => {
          this.feedback.sucesso(
            decisao.codigoMotorista ? `${this.textos[acao].sucesso} Código do motorista: ${decisao.codigoMotorista}.` : this.textos[acao].sucesso,
          );
          this.carregar(u.id);
        },
        error: (e: unknown) => {
          this.feedback.erro(e);
          this.carregar(u.id); // o estado pode ter mudado (ex.: outro administrador decidiu antes)
        },
      });
  }

  private chamar(acao: Acao, id: number, motivo: string): Observable<DecisaoCadastro> {
    switch (acao) {
      case 'aprovar': return this.api.aprovarUsuario(id);
      case 'rejeitar': return this.api.rejeitarUsuario(id, motivo);
      default: return this.api.alterarSituacaoUsuario(id, acao, motivo);
    }
  }

  private mensagem(acao: Acao, u: CadastroDetalhe): string {
    const quem = `${u.nomeCompleto} (${rotulo(u.tipoUsuario).toLowerCase()})`;
    switch (acao) {
      case 'aprovar':
        return u.tipoUsuario === 'MOTORISTA'
          ? `Aprovar ${quem}? Um código de 4 dígitos será gerado e não poderá ser reutilizado.`
          : `Aprovar ${quem}? A pessoa poderá cadastrar passageiros e solicitar vínculos.`;
      case 'rejeitar':
        return `Rejeitar o cadastro de ${quem}? O motivo será mostrado no app, e a pessoa poderá corrigir e reenviar.`;
      case 'bloquear':
      case 'desativar':
        return `${acao === 'bloquear' ? 'Bloquear' : 'Desativar'} ${quem}? As sessões serão encerradas imediatamente e a conta não poderá entrar. ` +
          (u.tipoUsuario === 'MOTORISTA'
            ? 'O compartilhamento de GPS será interrompido; os vínculos são mantidos.'
            : 'Os acompanhamentos abertos serão encerrados; os vínculos são mantidos.');
      case 'reativar':
        return `Reativar ${quem}? A conta volta à situação anterior à suspensão.`;
    }
  }

  private carregar(id: number): void {
    this.ocupado.set(true);
    this.api
      .usuario(id)
      .pipe(finalize(() => this.ocupado.set(false)))
      .subscribe({
        next: (u) => {
          this.usuario.set(u);
          this.versao.update((v) => v + 1);
        },
        error: (e: unknown) => this.feedback.erro(e),
      });
  }
}
