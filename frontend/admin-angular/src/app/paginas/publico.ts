import { HttpClient } from '@angular/common/http';
import { Component, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DocumentoLegalVigente, TipoDocumentoLegal } from '../core/modelos';
import { DataHoraPipe } from '../shared/formatacao';

/**
 * Páginas públicas (sem login) exigidas pela Google Play: política de privacidade, termos de uso e como pedir a
 * exclusão da conta. O texto dos documentos vem da versão vigente publicada no painel.
 */

/** E-mail público de contato para pedidos de privacidade/exclusão. Vazio = a página só orienta pelo app. */
// Os dois componentes não podem ter styles idênticos: o build do Angular conclui mas o processo não termina.
export const EMAIL_CONTATO: string = '';



@Component({
  selector: 'rv-rodape-publico',
  imports: [RouterLink],
  template: `
    <nav>
      <a routerLink="/privacidade">Política de Privacidade</a>
      <a routerLink="/termos">Termos de Uso</a>
      <a routerLink="/excluir-conta">Excluir conta</a>
    </nav>
  `,
  styles: `nav { margin-top: 40px; display: flex; flex-wrap: wrap; gap: 16px; font-size: 14px; }`,
})
export class RodapePublicoComponent {}

const TITULOS: Record<TipoDocumentoLegal, string> = {
  POLITICA_PRIVACIDADE: 'Política de Privacidade',
  TERMOS_USO: 'Termos de Uso',
};

@Component({
  selector: 'rv-documento-publico',
  imports: [RouterLink, DataHoraPipe, RodapePublicoComponent],
  template: `
    <main class="pagina">
      <div class="marca"><a routerLink="/privacidade">MoveVan</a></div>
      <h1>{{ titulo() }}</h1>
      @if (documento(); as d) {
        <p class="meta">Versão {{ d.versao }} · em vigor desde {{ d.dataPublicacao | dataHora }}</p>
        <div class="texto">{{ d.conteudo }}</div>
      } @else if (erro()) {
        <p class="aviso">Não foi possível carregar o documento agora. Tente novamente em alguns minutos.</p>
      } @else if (carregado()) {
        <p class="aviso">Este documento ainda não foi publicado.</p>
      }
      <rv-rodape-publico />
    </main>
  `,
  styles: `
  :host { display: block; min-height: 100vh; background: var(--mat-sys-surface-container-low); }
  .pagina { max-width: 760px; margin: 0 auto; padding: 32px 16px 48px; }
  .marca { font: var(--mat-sys-title-medium); color: var(--mat-sys-primary); margin-bottom: 24px; }
  .marca a { color: inherit; text-decoration: none; }
  .meta { color: var(--mat-sys-on-surface-variant); margin-top: -8px; }
  .texto { white-space: pre-wrap; overflow-wrap: anywhere; line-height: 1.6; }
  .aviso { color: var(--mat-sys-on-surface-variant); }
`,
})
export class DocumentoPublicoPage {
  /** Vem de `data` da rota. */
  readonly tipo = input.required<TipoDocumentoLegal>();

  protected readonly documentos = signal<DocumentoLegalVigente[]>([]);
  protected readonly carregado = signal(false);
  protected readonly erro = signal(false);
  protected readonly titulo = computed(() => TITULOS[this.tipo()]);
  protected readonly documento = computed(() => this.documentos().find((d) => d.tipoDocumento === this.tipo()));

  constructor() {
    inject(HttpClient)
      .get<DocumentoLegalVigente[]>('/api/v1/legal/documentos-vigentes')
      .subscribe({
        next: (d) => {
          this.documentos.set(d);
          this.carregado.set(true);
        },
        error: () => this.erro.set(true),
      });
  }
}

@Component({
  selector: 'rv-excluir-conta',
  imports: [RouterLink, RodapePublicoComponent],
  template: `
    <main class="pagina">
      <div class="marca"><a routerLink="/privacidade">MoveVan</a></div>
      <h1>Como excluir sua conta e seus dados</h1>
      <p>Responsáveis e motoristas podem pedir a exclusão da conta do MoveVan e dos dados pessoais associados
        a ela a qualquer momento, sem custo.</p>

      <h2>Pelo aplicativo</h2>
      <ol>
        <li>Abra o app MoveVan e entre na sua conta.</li>
        <li>Toque no ícone de conta, no topo da tela (<strong>Minha conta</strong>), e depois em
          <strong>Privacidade e meus dados</strong>.</li>
        <li>Em <strong>Solicitações</strong>, toque em <strong>Nova</strong> e escolha <strong>Excluir meus dados</strong>.</li>
        <li>Toque em <strong>Enviar</strong>. A resposta chega nas notificações do app.</li>
      </ol>

      @if (email) {
        <h2>Sem acesso ao aplicativo</h2>
        <p>Envie um e-mail para <a [href]="'mailto:' + email">{{ email }}</a> a partir do endereço cadastrado na sua conta,
          com o assunto <strong>Excluir minha conta</strong>. Para sua segurança, podemos pedir uma confirmação de identidade.</p>
      }

      <h2>O que acontece depois</h2>
      <p>O pedido é analisado e respondido em até 15 dias, conforme a Lei Geral de Proteção de Dados (LGPD, art. 19).
        Ao ser atendido, a conta é encerrada na hora e os dados pessoais — nome, e-mail, CPF, telefone, passageiros,
        endereços, veículo e histórico de localização — são excluídos ou anonimizados. A conta não pode ser reativada.</p>
      <p>Ficam guardados, ligados à conta já anonimizada, apenas os registros exigidos em lei: aceites dos termos e
        registros de acesso (IP, data e aparelho), por 5 anos (Marco Civil da Internet, art. 15; Código de Defesa do
        Consumidor, art. 27), e os registros de auditoria do sistema. O histórico de localização do motorista já é
        apagado automaticamente após 7 dias.</p>
      <p>Mais detalhes na <a routerLink="/privacidade">Política de Privacidade</a>.</p>
      <rv-rodape-publico />
    </main>
  `,
  styles: `
  :host { display: block; min-height: 100vh; background: var(--mat-sys-surface-container-low); }
  .pagina { max-width: 760px; margin: 0 auto; padding: 32px 16px 48px; }
  .marca { font: var(--mat-sys-title-medium); color: var(--mat-sys-primary); margin-bottom: 24px; }
  .marca a { color: inherit; text-decoration: none; }
  ol li { margin-bottom: 8px; line-height: 1.5; }
`,
})
export class ExcluirContaPage {
  protected readonly email = EMAIL_CONTATO;
}
