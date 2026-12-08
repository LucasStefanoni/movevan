import { Routes } from '@angular/router';
import { adminGuard } from './core/auth';

export const routes: Routes = [
  { path: 'login', title: 'Entrar · MoveVan Admin', loadComponent: () => import('./paginas/login').then((m) => m.LoginPage) },
  // Páginas públicas, sem login (exigidas pela Google Play).
  {
    path: 'privacidade',
    title: 'Política de Privacidade · MoveVan',
    data: { tipo: 'POLITICA_PRIVACIDADE' },
    loadComponent: () => import('./paginas/publico').then((m) => m.DocumentoPublicoPage),
  },
  {
    path: 'termos',
    title: 'Termos de Uso · MoveVan',
    data: { tipo: 'TERMOS_USO' },
    loadComponent: () => import('./paginas/publico').then((m) => m.DocumentoPublicoPage),
  },
  {
    path: 'excluir-conta',
    title: 'Excluir conta · MoveVan',
    loadComponent: () => import('./paginas/publico').then((m) => m.ExcluirContaPage),
  },
  {
    path: '',
    canActivate: [adminGuard],
    loadComponent: () => import('./layout/shell').then((m) => m.ShellComponent),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'painel' },
      { path: 'painel', title: 'Painel · MoveVan Admin', loadComponent: () => import('./paginas/painel').then((m) => m.PainelPage) },
      {
        path: 'cadastros',
        title: 'Cadastros pendentes · MoveVan Admin',
        loadComponent: () => import('./paginas/cadastros').then((m) => m.CadastrosPendentesPage),
      },
      { path: 'usuarios', title: 'Contas · MoveVan Admin', loadComponent: () => import('./paginas/usuarios').then((m) => m.UsuariosPage) },
      {
        path: 'usuarios/:id',
        title: 'Conta · MoveVan Admin',
        loadComponent: () => import('./paginas/usuario-detalhe').then((m) => m.UsuarioDetalhePage),
      },
      { path: 'vinculos', title: 'Vínculos · MoveVan Admin', loadComponent: () => import('./paginas/vinculos').then((m) => m.VinculosPage) },
      {
        path: 'vinculos/:id',
        title: 'Vínculo · MoveVan Admin',
        loadComponent: () => import('./paginas/vinculo-detalhe').then((m) => m.VinculoDetalhePage),
      },
      {
        path: 'parametros',
        title: 'Parâmetros · MoveVan Admin',
        loadComponent: () => import('./paginas/parametros').then((m) => m.ParametrosPage),
      },
      { path: 'lgpd', title: 'Solicitações LGPD · MoveVan Admin', loadComponent: () => import('./paginas/lgpd').then((m) => m.LgpdPage) },
      {
        path: 'documentos-legais',
        title: 'Documentos legais · MoveVan Admin',
        loadComponent: () => import('./paginas/documentos-legais').then((m) => m.DocumentosLegaisPage),
      },
      { path: 'auditoria', title: 'Auditoria · MoveVan Admin', loadComponent: () => import('./paginas/auditoria').then((m) => m.AuditoriaPage) },
    ],
  },
  { path: '**', redirectTo: '' },
];
