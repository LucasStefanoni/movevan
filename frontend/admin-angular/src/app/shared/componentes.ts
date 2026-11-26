import { Component, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Observable, map } from 'rxjs';
import { rotulo } from './formatacao';

/** Etiqueta colorida de status (cadastro ou vínculo). */
@Component({
  selector: 'rv-status',
  template: `<span class="status" [class]="'status status-' + valor().toLowerCase()">{{ texto() }}</span>`,
  styles: `
    .status { display: inline-block; padding: 2px 10px; border-radius: 12px; font-size: 12px; font-weight: 500; white-space: nowrap; }
    .status-pendente { background: #fff4ce; color: #6b4e00; }
    .status-aprovado { background: #dcf5e3; color: #0f5b2a; }
    .status-rejeitado, .status-bloqueado { background: #fde2e1; color: #8a1c17; }
    .status-desativado, .status-cancelado, .status-encerrado { background: #e7e7ec; color: #3b3b45; }
  `,
})
export class StatusComponent {
  readonly valor = input.required<string>();
  readonly texto = computed(() => rotulo(this.valor()));
}

export interface DadosConfirmacao {
  titulo: string;
  mensagem: string;
  textoConfirmar: string;
  /** Rejeição, encerramento, bloqueio etc.: motivo obrigatório (spec 11). */
  exigirMotivo?: boolean;
  destrutivo?: boolean;
}

/** Resultado: motivo digitado (ou '' sem motivo) quando confirmado; undefined quando cancelado. */
@Component({
  selector: 'rv-confirmacao',
  imports: [MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, FormsModule],
  template: `
    <h2 mat-dialog-title>{{ dados.titulo }}</h2>
    <mat-dialog-content>
      <p>{{ dados.mensagem }}</p>
      @if (dados.exigirMotivo) {
        <mat-form-field appearance="outline" class="largura-total">
          <mat-label>Motivo</mat-label>
          <textarea matInput rows="3" maxlength="500" [ngModel]="motivo()" (ngModelChange)="motivo.set($event)"
                    cdkFocusInitial required></textarea>
          <mat-hint [class.dica-pendente]="!motivoValido()">Obrigatório, mínimo de {{ MINIMO }} caracteres.</mat-hint>
          <mat-hint align="end">{{ motivo().length }}/500</mat-hint>
        </mat-form-field>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button [class.botao-destrutivo]="dados.destrutivo" [disabled]="!podeConfirmar()" (click)="confirmar()">
        {{ dados.textoConfirmar }}
      </button>
    </mat-dialog-actions>
  `,
  styles: `.largura-total { width: 100%; } p { margin-top: 0; } .dica-pendente { color: var(--mat-sys-error); }`,
})
export class ConfirmacaoDialog {
  protected readonly MINIMO = 5;
  protected readonly dados = inject<DadosConfirmacao>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<ConfirmacaoDialog, string>);

  protected readonly motivo = signal('');
  protected readonly motivoValido = computed(() => this.motivo().trim().length >= this.MINIMO);
  protected readonly podeConfirmar = computed(() => !this.dados.exigirMotivo || this.motivoValido());

  protected confirmar(): void {
    this.ref.close(this.dados.exigirMotivo ? this.motivo().trim() : '');
  }
}

/** Abre a confirmação e emite o motivo (string) só quando o operador confirma. */
export function confirmar(dialog: MatDialog, dados: DadosConfirmacao): Observable<string | undefined> {
  return dialog
    .open<ConfirmacaoDialog, DadosConfirmacao, string>(ConfirmacaoDialog, { data: dados, width: '480px', maxWidth: '95vw' })
    .afterClosed()
    .pipe(map((resultado) => resultado));
}

/** Item rótulo/valor das telas de detalhe. */
@Component({
  selector: 'rv-campo',
  template: `<div class="campo"><span class="rotulo">{{ rotulo() }}</span><span class="valor"><ng-content /></span></div>`,
  styles: `
    .campo { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
    .rotulo { font-size: 12px; color: var(--mat-sys-on-surface-variant); }
    .valor { overflow-wrap: anywhere; }
  `,
})
export class CampoComponent {
  readonly rotulo = input.required<string>();
}
