import { DecimalPipe } from '@angular/common';
import { Component, effect, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { Router, RouterLink } from '@angular/router';
import { filter, finalize, switchMap } from 'rxjs';
import { AdminApi } from '../core/api';
import { Feedback } from '../core/feedback';
import { VinculoDetalheAdmin, VinculoResumoAdmin } from '../core/modelos';
import { CampoComponent, StatusComponent, confirmar } from '../shared/componentes';
import { CepPipe, DataHoraPipe, DataPipe, TelefonePipe } from '../shared/formatacao';
import { HistoricoComponent } from '../shared/historico';

type Decisao = 'aprovar' | 'rejeitar' | 'encerrar';

/** Detalhe com os dados necessários à decisão (spec 5.2/5.3 e 11). */
@Component({
  selector: 'rv-vinculo-detalhe',
  imports: [MatCardModule, MatButtonModule, MatIconModule, MatProgressBarModule, MatTableModule, RouterLink, DecimalPipe,
    StatusComponent, CampoComponent, HistoricoComponent, DataHoraPipe, DataPipe, TelefonePipe, CepPipe],
  template: `
    <a mat-button routerLink="/vinculos"><mat-icon>arrow_back</mat-icon> Vínculos</a>
    @if (ocupado()) { <mat-progress-bar mode="indeterminate" /> }

    @if (vinculo(); as v) {
      <div class="titulo">
        <h1>{{ v.passageiro.nomeCompleto }} → {{ v.motorista.usuario.nomeCompleto }}</h1>
        <rv-status [valor]="v.status" />
      </div>

      @if (v.ehTroca && v.vinculoAtualDoPassageiro; as atual) {
        <div class="aviso" role="note">
          <mat-icon>swap_horiz</mat-icon>
          <span>Troca de motorista: ao aprovar, o vínculo atual com <strong>{{ atual.motoristaNome }}</strong>
            (código {{ atual.codigoMotorista }}) será encerrado na mesma operação.</span>
        </div>
      }

      <div class="acoes">
        @if (v.status === 'PENDENTE') {
          <button mat-flat-button [disabled]="ocupado()" (click)="decidir('aprovar')">Aprovar</button>
          <button mat-flat-button class="botao-destrutivo" [disabled]="ocupado()" (click)="decidir('rejeitar')">Rejeitar</button>
        }
        @if (v.status === 'APROVADO') {
          <button mat-flat-button class="botao-destrutivo" [disabled]="ocupado()" (click)="decidir('encerrar')">Encerrar vínculo</button>
        }
      </div>

      <div class="colunas">
        <mat-card appearance="outlined">
          <mat-card-header><mat-card-title>Passageiro</mat-card-title></mat-card-header>
          <mat-card-content class="grade-campos">
            <rv-campo rotulo="Nome">{{ v.passageiro.nomeCompleto }}</rv-campo>
            <rv-campo rotulo="Nascimento">{{ v.passageiro.dataNascimento | data }}</rv-campo>
            <rv-campo rotulo="Situação">{{ v.passageiro.ativo ? 'Ativo' : 'Inativo' }}</rv-campo>
            @if (v.passageiro.endereco; as e) {
              <rv-campo rotulo="Endereço">
                {{ e.logradouro }}, {{ e.numero }}@if (e.complemento) { - {{ e.complemento }} } · {{ e.bairro }} ·
                {{ e.cidade }}/{{ e.estado }} · CEP {{ e.cep | cep }}
              </rv-campo>
              @if (e.condominio || e.bloco || e.unidade) {
                <rv-campo rotulo="Condomínio">{{ e.condominio }} {{ e.bloco ? 'Bloco ' + e.bloco : '' }} {{ e.unidade ? 'Unidade ' + e.unidade : '' }}</rv-campo>
              }
              @if (e.referencia) { <rv-campo rotulo="Referência">{{ e.referencia }}</rv-campo> }
              <rv-campo rotulo="Ponto de embarque">{{ e.latitude | number: '1.6-6' }}, {{ e.longitude | number: '1.6-6' }}</rv-campo>
            } @else {
              <rv-campo rotulo="Endereço"><span class="erro">Sem ponto de embarque</span></rv-campo>
            }
          </mat-card-content>
        </mat-card>

        <mat-card appearance="outlined">
          <mat-card-header><mat-card-title>Responsável</mat-card-title></mat-card-header>
          <mat-card-content class="grade-campos">
            <rv-campo rotulo="Nome"><a [routerLink]="['/usuarios', v.responsavel.usuarioId]">{{ v.responsavel.nomeCompleto }}</a></rv-campo>
            <rv-campo rotulo="Situação"><rv-status [valor]="v.responsavel.statusCadastro" /></rv-campo>
            <rv-campo rotulo="E-mail">{{ v.responsavel.email }}</rv-campo>
            <rv-campo rotulo="Celular">{{ v.responsavel.telefone | telefone }}</rv-campo>
          </mat-card-content>
        </mat-card>

        <mat-card appearance="outlined">
          <mat-card-header><mat-card-title>Motorista</mat-card-title></mat-card-header>
          <mat-card-content class="grade-campos">
            <rv-campo rotulo="Nome"><a [routerLink]="['/usuarios', v.motorista.usuario.usuarioId]">{{ v.motorista.usuario.nomeCompleto }}</a></rv-campo>
            <rv-campo rotulo="Situação"><rv-status [valor]="v.motorista.usuario.statusCadastro" /></rv-campo>
            <rv-campo rotulo="Código">{{ v.motorista.codigoMotorista }}</rv-campo>
            <rv-campo rotulo="Ocupação">
              <span [class.erro]="v.motorista.vinculosAtivos >= v.motorista.capacidade">
                {{ v.motorista.vinculosAtivos }} de {{ v.motorista.capacidade }} vagas
              </span>
            </rv-campo>
            <rv-campo rotulo="Veículo">
              @if (v.motorista.veiculo; as ve) { {{ ve.modelo }} · {{ ve.cor }} · {{ ve.placa }} } @else { Não cadastrado }
            </rv-campo>
            <rv-campo rotulo="Celular">{{ v.motorista.usuario.telefone | telefone }}</rv-campo>
          </mat-card-content>
        </mat-card>

        <mat-card appearance="outlined">
          <mat-card-header><mat-card-title>Solicitação</mat-card-title></mat-card-header>
          <mat-card-content class="grade-campos">
            <rv-campo rotulo="Solicitado em">{{ v.dataSolicitacao | dataHora }}</rv-campo>
            @if (v.dataAprovacao) { <rv-campo rotulo="Aprovado em">{{ v.dataAprovacao | dataHora }} · usuário #{{ v.aprovadoPorUsuarioId }}</rv-campo> }
            @if (v.vinculoSubstituidoId) { <rv-campo rotulo="Substituiu"><a [routerLink]="['/vinculos', v.vinculoSubstituidoId]">vínculo #{{ v.vinculoSubstituidoId }}</a></rv-campo> }
            @if (v.dataRejeicao) { <rv-campo rotulo="Rejeitado em">{{ v.dataRejeicao | dataHora }} · usuário #{{ v.rejeitadoPorUsuarioId }}</rv-campo> }
            @if (v.motivoRejeicao) { <rv-campo rotulo="Motivo da rejeição">{{ v.motivoRejeicao }}</rv-campo> }
            @if (v.dataCancelamento) { <rv-campo rotulo="Cancelado pelo responsável em">{{ v.dataCancelamento | dataHora }}</rv-campo> }
            @if (v.dataEncerramento) { <rv-campo rotulo="Encerrado em">{{ v.dataEncerramento | dataHora }} · usuário #{{ v.encerradoPorUsuarioId }}</rv-campo> }
            @if (v.motivoEncerramento) { <rv-campo rotulo="Motivo do encerramento">{{ v.motivoEncerramento }}</rv-campo> }
          </mat-card-content>
        </mat-card>
      </div>

      <h2>Vínculos do passageiro</h2>
      <mat-card appearance="outlined">
        <div class="tabela-rolagem">
          <table mat-table [dataSource]="historicoPassageiro()">
            <ng-container matColumnDef="data"><th mat-header-cell *matHeaderCellDef>Solicitado em</th><td mat-cell *matCellDef="let h">{{ h.dataSolicitacao | dataHora }}</td></ng-container>
            <ng-container matColumnDef="motorista"><th mat-header-cell *matHeaderCellDef>Motorista</th><td mat-cell *matCellDef="let h">{{ h.motoristaNome }} ({{ h.codigoMotorista }})</td></ng-container>
            <ng-container matColumnDef="status"><th mat-header-cell *matHeaderCellDef>Situação</th><td mat-cell *matCellDef="let h"><rv-status [valor]="h.status" /></td></ng-container>
            <tr mat-header-row *matHeaderRowDef="colunasHistorico"></tr>
            <tr mat-row *matRowDef="let h; columns: colunasHistorico" class="linha-clicavel" [class.atual]="h.id === v.id" (click)="abrir(h)"></tr>
          </table>
        </div>
      </mat-card>

      <h2>Auditoria</h2>
      <mat-card appearance="outlined">
        <mat-card-content><rv-historico entidade="VinculoMotoristaPassageiro" [entidadeId]="v.id" [versao]="versao()" /></mat-card-content>
      </mat-card>
    }
  `,
  styles: `
    .titulo { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
    .titulo h1 { margin: 8px 0; }
    .acoes { display: flex; gap: 8px; flex-wrap: wrap; margin-bottom: 16px; }
    .colunas { display: grid; grid-template-columns: repeat(auto-fit, minmax(320px, 1fr)); gap: 16px; }
    .aviso { display: flex; gap: 8px; align-items: center; padding: 12px 16px; margin-bottom: 16px; border-radius: 8px;
             background: var(--mat-sys-secondary-container); color: var(--mat-sys-on-secondary-container); }
    .erro { color: var(--mat-sys-error); }
    tr.atual { background: var(--mat-sys-surface-container); }
  `,
})
export class VinculoDetalhePage {
  private readonly api = inject(AdminApi);
  private readonly feedback = inject(Feedback);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);

  readonly id = input.required<string>();

  protected readonly vinculo = signal<VinculoDetalheAdmin | null>(null);
  protected readonly historicoPassageiro = signal<VinculoResumoAdmin[]>([]);
  protected readonly ocupado = signal(false);
  protected readonly versao = signal(0);
  protected readonly colunasHistorico = ['data', 'motorista', 'status'];

  constructor() {
    effect(() => this.carregar(Number(this.id())));
  }

  protected abrir(h: VinculoResumoAdmin): void {
    void this.router.navigate(['/vinculos', h.id]);
  }

  protected decidir(decisao: Decisao): void {
    const v = this.vinculo();
    if (!v) return;
    const passageiro = v.passageiro.nomeCompleto;
    const motorista = v.motorista.usuario.nomeCompleto;
    const textos: Record<Decisao, { titulo: string; mensagem: string; botao: string; motivo: boolean; sucesso: string }> = {
      aprovar: {
        titulo: v.ehTroca ? 'Aprovar troca de motorista' : 'Aprovar vínculo',
        mensagem: `Vincular ${passageiro} a ${motorista}? Ocupação atual: ${v.motorista.vinculosAtivos} de ${v.motorista.capacidade}.` +
          (v.ehTroca ? ' O vínculo atual do passageiro será encerrado.' : ''),
        botao: 'Aprovar', motivo: false, sucesso: 'Vínculo aprovado.',
      },
      rejeitar: {
        titulo: 'Rejeitar solicitação', mensagem: `Rejeitar o vínculo de ${passageiro} com ${motorista}? O vínculo atual, se houver, não muda.`,
        botao: 'Rejeitar', motivo: true, sucesso: 'Solicitação rejeitada.',
      },
      encerrar: {
        titulo: 'Encerrar vínculo', mensagem: `Encerrar o vínculo de ${passageiro} com ${motorista}? Acompanhamentos abertos serão encerrados e a vaga será liberada.`,
        botao: 'Encerrar', motivo: true, sucesso: 'Vínculo encerrado.',
      },
    };
    const t = textos[decisao];

    confirmar(this.dialog, { titulo: t.titulo, mensagem: t.mensagem, textoConfirmar: t.botao, exigirMotivo: t.motivo, destrutivo: decisao !== 'aprovar' })
      .pipe(
        filter((motivo): motivo is string => motivo !== undefined),
        switchMap((motivo) => {
          this.ocupado.set(true);
          return this.api.decidirVinculo(v.id, decisao, t.motivo ? motivo : undefined).pipe(finalize(() => this.ocupado.set(false)));
        }),
      )
      .subscribe({
        next: () => {
          this.feedback.sucesso(t.sucesso);
          this.carregar(v.id);
        },
        error: (e: unknown) => {
          this.feedback.erro(e); // ex.: capacidade esgotada, cancelado pelo responsável, decidido por outro administrador
          this.carregar(v.id);
        },
      });
  }

  private carregar(id: number): void {
    this.ocupado.set(true);
    this.api
      .vinculo(id)
      .pipe(finalize(() => this.ocupado.set(false)))
      .subscribe({
        next: (v) => {
          this.vinculo.set(v);
          this.versao.update((n) => n + 1);
          this.api.vinculos({ passageiroId: v.passageiro.id, ordem: 'RECENTES', pagina: 1, tamanhoPagina: 50 })
            .subscribe({ next: (p) => this.historicoPassageiro.set(p.itens), error: (e: unknown) => this.feedback.erro(e) });
        },
        error: (e: unknown) => this.feedback.erro(e),
      });
  }
}
