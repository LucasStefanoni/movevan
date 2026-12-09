import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ChaveRotasComponent } from './chave-rotas';

const CHAVE = 'AIzaSyA1234567890abcdefghijklmnopqrstuv';
const ROTA = '/api/v1/admin/usuarios/7/chave-rotas';

describe('ChaveRotasComponent (chave Google do motorista no painel)', () => {
  let backend: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [ChaveRotasComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => backend.verify());

  function montar() {
    const fixture = TestBed.createComponent(ChaveRotasComponent);
    fixture.componentRef.setInput('usuarioId', 7);
    fixture.detectChanges();
    return fixture;
  }

  function botao(el: HTMLElement, texto: string): HTMLButtonElement {
    const b = [...el.querySelectorAll('button')].find((x) => x.textContent?.trim() === texto);
    if (!b) throw new Error(`botão "${texto}" não encontrado`);
    return b;
  }

  it('sem chave oferece cadastrar; salva a chave sem espaços e mostra só o final', async () => {
    const fixture = montar();
    const el: HTMLElement = fixture.nativeElement;
    backend.expectOne(ROTA).flush({ configurada: false, final: null, dataAtualizacao: null });
    fixture.detectChanges();
    expect(el.textContent).toContain('Sem chave');

    botao(el, 'Cadastrar chave').click();
    fixture.detectChanges();
    await fixture.whenStable();
    const campo = el.querySelector('input') as HTMLInputElement;
    expect(campo.type).toBe('password');
    expect(botao(el, 'Salvar chave').disabled).toBe(true);

    campo.value = `  ${CHAVE} `;
    campo.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(botao(el, 'Salvar chave').disabled).toBe(false);
    botao(el, 'Salvar chave').click();

    const put = backend.expectOne(ROTA);
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({ chave: CHAVE });
    put.flush({ configurada: true, final: 'stuv', dataAtualizacao: '2026-12-08T20:00:00Z' });
    fixture.detectChanges();

    expect(el.textContent).toContain('final stuv');
    expect(el.textContent).not.toContain(CHAVE);
    expect(el.querySelector('input')).toBeNull();
  });

  it('chave fora do formato não habilita o salvar', async () => {
    const fixture = montar();
    const el: HTMLElement = fixture.nativeElement;
    backend.expectOne(ROTA).flush({ configurada: true, final: 'stuv', dataAtualizacao: '2026-12-08T20:00:00Z' });
    fixture.detectChanges();

    botao(el, 'Trocar chave').click();
    fixture.detectChanges();
    await fixture.whenStable();
    const campo = el.querySelector('input') as HTMLInputElement;
    campo.value = 'minha-chave';
    campo.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(botao(el, 'Salvar chave').disabled).toBe(true);
  });
});
