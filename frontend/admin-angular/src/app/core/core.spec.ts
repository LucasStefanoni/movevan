import { HttpClient, HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { AcessoNegadoPainelError, AuthService, authInterceptor } from './auth';
import { mensagemDeErro } from './feedback';
import { TokensResponse } from './modelos';

function tokens(tipo: TokensResponse['tipoUsuario'] = 'ADMINISTRADOR', sufixo = '1'): TokensResponse {
  return {
    accessToken: `access-${sufixo}`,
    accessTokenExpiraEm: '2026-11-26T15:15:00Z',
    refreshToken: `refresh-${sufixo}`,
    refreshTokenExpiraEm: '2026-12-26T15:00:00Z',
    tipoUsuario: tipo,
    statusCadastro: 'APROVADO',
  };
}

describe('mensagemDeErro', () => {
  it('junta os erros de validação do ProblemDetails', () => {
    const erro = new HttpErrorResponse({ status: 400, error: { errors: { motivo: ['Motivo obrigatório.'], cpf: ['CPF inválido.'] } } });
    expect(mensagemDeErro(erro)).toBe('Motivo obrigatório. CPF inválido.');
  });

  it('identifica o parâmetro do sistema com valor inválido', () => {
    const erro = new HttpErrorResponse({ status: 400, error: { errors: { MAX_PASSAGEIROS_POR_MOTORISTA: ['Valor deve estar entre 1 e 60.'] } } });
    expect(mensagemDeErro(erro)).toBe('MAX_PASSAGEIROS_POR_MOTORISTA: Valor deve estar entre 1 e 60.');
  });

  it('usa o detail de conflitos de negócio', () => {
    const erro = new HttpErrorResponse({ status: 409, error: { detail: 'Capacidade do motorista esgotada (20/20).' } });
    expect(mensagemDeErro(erro)).toBe('Capacidade do motorista esgotada (20/20).');
  });

  it('tem mensagens padrão por status', () => {
    expect(mensagemDeErro(new HttpErrorResponse({ status: 0 }))).toContain('conectar');
    expect(mensagemDeErro(new HttpErrorResponse({ status: 403 }))).toContain('permissão');
    expect(mensagemDeErro(new AcessoNegadoPainelError())).toContain('administradores');
  });
});

describe('AuthService e authInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let auth: AuthService;
  let router: Router;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
    router = TestBed.inject(Router);
    vi.spyOn(router, 'navigate').mockResolvedValue(true);
  });

  afterEach(() => backend.verify());

  function entrarComoAdmin(): void {
    auth.login('admin@rotavan.test', 'Senha12345').subscribe();
    backend.expectOne('/api/v1/auth/login').flush(tokens());
    backend.expectOne('/api/v1/me').flush({ id: 1, nomeCompleto: 'Admin' });
  }

  it('login de administrador guarda o access em memória e o refresh só na aba', () => {
    entrarComoAdmin();
    expect(auth.accessToken()).toBe('access-1');
    expect(auth.perfil()?.nomeCompleto).toBe('Admin');
    expect(sessionStorage.getItem('rotavan.admin.refresh')).toBe('refresh-1');
    expect(localStorage.length).toBe(0);
  });

  it('recusa quem não é administrador e encerra a sessão criada no servidor', () => {
    let erro: unknown;
    auth.login('pai@rotavan.test', 'Senha12345').subscribe({ error: (e: unknown) => (erro = e) });
    backend.expectOne('/api/v1/auth/login').flush(tokens('RESPONSAVEL'));
    const logout = backend.expectOne('/api/v1/auth/logout');
    expect(logout.request.headers.get('Authorization')).toBe('Bearer access-1');
    logout.flush(null, { status: 204, statusText: 'No Content' });

    expect(erro).toBeInstanceOf(AcessoNegadoPainelError);
    expect(auth.accessToken()).toBeNull();
    expect(sessionStorage.getItem('rotavan.admin.refresh')).toBeNull();
  });

  it('anexa o Bearer só às chamadas da API', () => {
    entrarComoAdmin();
    http.get('/api/v1/admin/parametros').subscribe();
    http.get('/assets/x.json').subscribe();
    expect(backend.expectOne('/api/v1/admin/parametros').request.headers.get('Authorization')).toBe('Bearer access-1');
    expect(backend.expectOne('/assets/x.json').request.headers.has('Authorization')).toBe(false);
  });

  it('num 401, renova uma única vez para chamadas simultâneas e repete com o token novo', () => {
    entrarComoAdmin();
    const respostas: unknown[] = [];
    http.get('/api/v1/admin/usuarios').subscribe((r) => respostas.push(r));
    http.get('/api/v1/admin/vinculos').subscribe((r) => respostas.push(r));

    backend.expectOne('/api/v1/admin/usuarios').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/v1/admin/vinculos').flush(null, { status: 401, statusText: 'Unauthorized' });

    const refresh = backend.expectOne('/api/v1/auth/refresh');
    expect(refresh.request.body).toEqual(expect.objectContaining({ refreshToken: 'refresh-1' }));
    refresh.flush(tokens('ADMINISTRADOR', '2'));

    const repetidas = backend.match((r) => r.url.startsWith('/api/v1/admin/'));
    expect(repetidas).toHaveLength(2);
    repetidas.forEach((r) => {
      expect(r.request.headers.get('Authorization')).toBe('Bearer access-2');
      r.flush({ ok: true });
    });
    expect(respostas).toHaveLength(2);
    expect(sessionStorage.getItem('rotavan.admin.refresh')).toBe('refresh-2');
  });

  it('se a renovação falha, limpa a sessão e volta ao login', () => {
    entrarComoAdmin();
    let status = 0;
    http.get('/api/v1/admin/usuarios').subscribe({ error: (e: HttpErrorResponse) => (status = e.status) });
    backend.expectOne('/api/v1/admin/usuarios').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/v1/auth/refresh').flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(status).toBe(401);
    expect(auth.accessToken()).toBeNull();
    expect(sessionStorage.getItem('rotavan.admin.refresh')).toBeNull();
    expect(router.navigate).toHaveBeenCalledWith(['/login'], { queryParams: { expirada: 1 } });
  });

  it('não tenta renovar quando o próprio login falha', () => {
    let status = 0;
    auth.login('admin@rotavan.test', 'errada').subscribe({ error: (e: HttpErrorResponse) => (status = e.status) });
    backend.expectOne('/api/v1/auth/login').flush({ detail: 'Credenciais inválidas.' }, { status: 401, statusText: 'Unauthorized' });
    backend.expectNone('/api/v1/auth/refresh');
    expect(status).toBe(401);
  });

  it('restaura a sessão a partir do refresh da aba (recarregar a página)', async () => {
    sessionStorage.setItem('rotavan.admin.refresh', 'refresh-salvo');
    const promessa = auth.garantirSessao();
    backend.expectOne('/api/v1/auth/refresh').flush(tokens('ADMINISTRADOR', '3'));
    await Promise.resolve();
    backend.expectOne('/api/v1/me').flush({ id: 1, nomeCompleto: 'Admin' });
    expect(await promessa).toBe(true);
    expect(auth.accessToken()).toBe('access-3');
  });
});
