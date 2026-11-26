import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { filter, finalize, switchMap } from 'rxjs';
import { AdminApi } from '../core/api';
import { Feedback } from '../core/feedback';
import { Parametro } from '../core/modelos';
import { confirmar } from '../shared/componentes';
import { DataHoraPipe } from '../shared/formatacao';

/**
 * Parâmetros operacionais (adendo 24). Limites técnicos são validados no servidor; toda alteração exige motivo
 * e gera auditoria.
 */
@Component({
  selector: 'rv-parametros',
  imports: [MatTableModule, MatFormFieldModule, MatInputModule, MatButtonModule, MatProgressBarModule, DataHoraPipe],
  template: `
    <h1>Parâmetros do sistema</h1>
    <p class="ajuda">Os valores são validados no servidor. Toda alteração exige motivo e fica registrada na auditoria.</p>

    <div class="acoes">
      <button mat-flat-button [disabled]="alterados().length === 0 || ocupado()" (click)="salvar()">
        Salvar {{ alterados().length || '' }} alteração{{ alterados().length > 1 ? 'ões' : '' }}
      </button>
      <button mat-button [disabled]="alterados().length === 0 || ocupado()" (click)="edicoes.set({})">Descartar</button>
    </div>

    @if (ocupado()) { <mat-progress-bar mode="indeterminate" /> }
    <div class="tabela-rolagem">
      <table mat-table [dataSource]="parametros()">
        <ng-container matColumnDef="parametro">
          <th mat-header-cell *matHeaderCellDef>Parâmetro</th>
          <td mat-cell *matCellDef="let p"><div class="descricao">{{ p.descricao }}</div><code>{{ p.chave }}</code></td>
        </ng-container>
        <ng-container matColumnDef="valor">
          <th mat-header-cell *matHeaderCellDef>Valor</th>
          <td mat-cell *matCellDef="let p">
            <mat-form-field appearance="outline" subscriptSizing="dynamic" class="campo-valor" [class.alterado]="foiAlterado(p)">
              <input matInput [value]="valorAtual(p)" (input)="editar(p, $any($event.target).value)" [attr.aria-label]="p.chave" />
            </mat-form-field>
          </td>
        </ng-container>
        <ng-container matColumnDef="atualizacao">
          <th mat-header-cell *matHeaderCellDef>Última alteração</th>
          <td mat-cell *matCellDef="let p">
            @if (p.dataAtualizacao) { {{ p.dataAtualizacao | dataHora }} · usuário #{{ p.atualizadoPorUsuarioId }} } @else { Valor inicial }
          </td>
        </ng-container>
        <tr mat-header-row *matHeaderRowDef="colunas"></tr>
        <tr mat-row *matRowDef="let p; columns: colunas"></tr>
      </table>
    </div>
  `,
  styles: `
    .ajuda { color: var(--mat-sys-on-surface-variant); }
    .acoes { display: flex; gap: 8px; margin-bottom: 16px; }
    .tabela-rolagem td.mat-column-parametro { white-space: normal; min-width: 260px; }
    .descricao { margin-bottom: 2px; }
    code { font-size: 12px; color: var(--mat-sys-on-surface-variant); }
    .campo-valor { width: 140px; margin: 6px 0; }
    .alterado { --mat-form-field-outlined-outline-color: var(--mat-sys-primary); --mat-form-field-outlined-outline-width: 2px; }
  `,
})
export class ParametrosPage {
  private readonly api = inject(AdminApi);
  private readonly feedback = inject(Feedback);
  private readonly dialog = inject(MatDialog);

  protected readonly colunas = ['parametro', 'valor', 'atualizacao'];
  protected readonly parametros = signal<Parametro[]>([]);
  protected readonly edicoes = signal<Record<string, string>>({});
  protected readonly ocupado = signal(false);

  protected readonly alterados = computed(() =>
    this.parametros().filter((p) => {
      const editado = this.edicoes()[p.chave];
      return editado !== undefined && editado.trim() !== p.valor;
    }),
  );

  constructor() {
    this.carregar();
  }

  protected valorAtual(p: Parametro): string {
    return this.edicoes()[p.chave] ?? p.valor;
  }

  protected foiAlterado(p: Parametro): boolean {
    return this.alterados().some((a) => a.chave === p.chave);
  }

  protected editar(p: Parametro, valor: string): void {
    this.edicoes.update((e) => ({ ...e, [p.chave]: valor }));
  }

  protected salvar(): void {
    const alterados = this.alterados();
    const lista = alterados.map((p) => `${p.chave}: ${p.valor} → ${this.edicoes()[p.chave]!.trim()}`).join('; ');
    confirmar(this.dialog, { titulo: 'Alterar parâmetros', mensagem: lista, textoConfirmar: 'Salvar', exigirMotivo: true })
      .pipe(
        filter((motivo): motivo is string => motivo !== undefined),
        switchMap((motivo) => {
          this.ocupado.set(true);
          return this.api
            .atualizarParametros(alterados.map((p) => ({ chave: p.chave, valor: this.edicoes()[p.chave]!.trim(), motivo })))
            .pipe(finalize(() => this.ocupado.set(false)));
        }),
      )
      .subscribe({
        next: (lista) => {
          this.parametros.set(lista);
          this.edicoes.set({});
          this.feedback.sucesso('Parâmetros atualizados.');
        },
        error: (e: unknown) => this.feedback.erro(e),
      });
  }

  private carregar(): void {
    this.ocupado.set(true);
    this.api
      .parametros()
      .pipe(finalize(() => this.ocupado.set(false)))
      .subscribe({ next: (p) => this.parametros.set(p), error: (e: unknown) => this.feedback.erro(e) });
  }
}
