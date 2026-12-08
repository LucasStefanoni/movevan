import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatExpansionModule } from '@angular/material/expansion';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { filter, finalize, switchMap } from 'rxjs';
import { AdminApi } from '../core/api';
import { Feedback } from '../core/feedback';
import { DocumentoLegalAdmin, TipoDocumentoLegal } from '../core/modelos';
import { CampoComponent, confirmar } from '../shared/componentes';
import { DataHoraPipe } from '../shared/formatacao';

export const TIPOS_DOCUMENTO: Record<TipoDocumentoLegal, { nome: string; rota: string }> = {
  POLITICA_PRIVACIDADE: { nome: 'Política de Privacidade', rota: '/privacidade' },
  TERMOS_USO: { nome: 'Termos de Uso', rota: '/termos' },
};

const MINIMO = 50;

/**
 * Termos de Uso e Política de Privacidade (spec seção 10). Cada publicação é uma nova versão: ela passa a valer,
 * a anterior sai de vigência e novos cadastros precisam aceitar a vigente. Nada é editado nem apagado.
 */
@Component({
  selector: 'rv-documentos-legais',
  imports: [MatCardModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatExpansionModule,
    MatProgressBarModule, FormsModule, CampoComponent, DataHoraPipe],
  template: `
    <h1>Documentos legais</h1>
    <p class="ajuda">Sem os dois documentos publicados, o app não aceita novos cadastros. Publicar uma versão nova
      substitui a vigente; as anteriores ficam guardadas porque os aceites dos usuários apontam para elas.</p>

    @if (carregando()) { <mat-progress-bar mode="indeterminate" /> }

    <div class="vigentes">
      @for (tipo of tipos; track tipo) {
        <mat-card appearance="outlined">
          <mat-card-header>
            <mat-card-title>{{ nome(tipo) }}</mat-card-title>
            <mat-card-subtitle>
              @if (vigente(tipo); as v) { Versão {{ v.versao }} · publicada em {{ v.dataPublicacao | dataHora }} }
              @else { <span class="pendente">Não publicado</span> }
            </mat-card-subtitle>
          </mat-card-header>
          <mat-card-content>
            <rv-campo rotulo="Página pública"><a [href]="rota(tipo)" target="_blank" rel="noopener">movevan.tech{{ rota(tipo) }}</a></rv-campo>
          </mat-card-content>
        </mat-card>
      }
    </div>

    <h2>Publicar nova versão</h2>
    <mat-card appearance="outlined">
      <mat-card-content class="formulario">
        <div class="linha">
          <mat-form-field appearance="outline">
            <mat-label>Documento</mat-label>
            <mat-select [ngModel]="tipo()" (ngModelChange)="tipo.set($event)">
              @for (t of tipos; track t) { <mat-option [value]="t">{{ nome(t) }}</mat-option> }
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>Versão</mat-label>
            <input matInput maxlength="20" placeholder="ex.: 1.0" [ngModel]="versao()" (ngModelChange)="versao.set($event)" />
          </mat-form-field>
        </div>
        <mat-form-field appearance="outline" class="largura-total">
          <mat-label>Texto completo</mat-label>
          <textarea matInput rows="16" [ngModel]="conteudo()" (ngModelChange)="conteudo.set($event)"></textarea>
          <mat-hint>Texto simples; as quebras de linha são mantidas na página pública. Mínimo de {{ MINIMO }} caracteres.</mat-hint>
          <mat-hint align="end">{{ conteudo().length }}</mat-hint>
        </mat-form-field>
      </mat-card-content>
      <mat-card-actions align="end">
        <button mat-flat-button [disabled]="!podePublicar()" (click)="publicar()">Publicar</button>
      </mat-card-actions>
    </mat-card>

    <h2>Histórico</h2>
    <mat-accordion>
      @for (d of documentos(); track d.id) {
        <mat-expansion-panel>
          <mat-expansion-panel-header>
            <mat-panel-title>{{ nome(d.tipoDocumento) }} · {{ d.versao }}</mat-panel-title>
            <mat-panel-description>{{ d.ativo ? 'Vigente' : 'Substituída' }} · {{ d.dataPublicacao | dataHora }}</mat-panel-description>
          </mat-expansion-panel-header>
          <pre class="texto">{{ d.conteudo }}</pre>
        </mat-expansion-panel>
      } @empty {
        @if (!carregando()) { <p class="vazio">Nenhum documento publicado.</p> }
      }
    </mat-accordion>
  `,
  styles: `
    .ajuda { color: var(--mat-sys-on-surface-variant); max-width: 760px; }
    .vigentes { display: grid; grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); gap: 12px; }
    .pendente { color: var(--mat-sys-error); }
    .formulario { display: flex; flex-direction: column; gap: 4px; padding-top: 12px; }
    .linha { display: flex; flex-wrap: wrap; gap: 12px; }
    .largura-total { width: 100%; }
    .texto { white-space: pre-wrap; font: inherit; margin: 0; max-height: 400px; overflow: auto; }
  `,
})
export class DocumentosLegaisPage {
  private readonly api = inject(AdminApi);
  private readonly feedback = inject(Feedback);
  private readonly dialog = inject(MatDialog);

  protected readonly MINIMO = MINIMO;
  protected readonly tipos: TipoDocumentoLegal[] = ['POLITICA_PRIVACIDADE', 'TERMOS_USO'];
  protected readonly documentos = signal<DocumentoLegalAdmin[]>([]);
  protected readonly carregando = signal(false);
  protected readonly tipo = signal<TipoDocumentoLegal>('POLITICA_PRIVACIDADE');
  protected readonly versao = signal('');
  protected readonly conteudo = signal('');
  protected readonly podePublicar = computed(
    () => !this.carregando() && this.versao().trim().length > 0 && this.conteudo().trim().length >= MINIMO,
  );

  protected readonly nome = (t: TipoDocumentoLegal) => TIPOS_DOCUMENTO[t].nome;
  protected readonly rota = (t: TipoDocumentoLegal) => TIPOS_DOCUMENTO[t].rota;
  protected readonly vigente = (t: TipoDocumentoLegal) => this.documentos().find((d) => d.tipoDocumento === t && d.ativo);

  constructor() {
    this.carregar();
  }

  protected publicar(): void {
    const tipo = this.tipo();
    const versao = this.versao().trim();
    const atual = this.vigente(tipo);
    confirmar(this.dialog, {
      titulo: `Publicar ${this.nome(tipo)} ${versao}`,
      mensagem:
        (atual ? `A versão ${atual.versao} deixará de valer. ` : '') +
        'A nova versão aparece na página pública e passa a ser exigida em novos cadastros. Não é possível editar depois.',
      textoConfirmar: 'Publicar',
    })
      .pipe(
        filter((r) => r !== undefined),
        switchMap(() => {
          this.carregando.set(true);
          return this.api.publicarDocumentoLegal(tipo, versao, this.conteudo()).pipe(finalize(() => this.carregando.set(false)));
        }),
      )
      .subscribe({
        next: () => {
          this.feedback.sucesso('Documento publicado.');
          this.versao.set('');
          this.conteudo.set('');
          this.carregar();
        },
        error: (e: unknown) => this.feedback.erro(e),
      });
  }

  private carregar(): void {
    this.carregando.set(true);
    this.api
      .documentosLegais()
      .pipe(finalize(() => this.carregando.set(false)))
      .subscribe({ next: (d) => this.documentos.set(d), error: (e: unknown) => this.feedback.erro(e) });
  }
}
