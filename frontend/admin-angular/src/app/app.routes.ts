import { Routes } from '@angular/router';
import { adminGuard } from './core/auth';

export const routes: Routes = [
  { path: 'login', title: 'Entrar · RotaVan Admin', loadComponent: () => import('./paginas/login').then((m) => m.LoginPage) },
  {
    path: '',
    canActivate: [adminGuard],
    loadComponent: () => import('./layout/shell').then((m) => m.ShellComponent),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'painel' },
      { path: 'painel', title: 'Painel · RotaVan Admin', loadComponent: () => import('./paginas/painel').then((m) => m.PainelPage) },
      {
        path: 'cadastros',
        title: 'Cadastros pendentes · RotaVan Admin',
        loadComponent: () => import('./paginas/cadastros').then((m) => m.CadastrosPendentesPage),
      },
      { path: 'usuarios', title: 'Contas · RotaVan Admin', loadComponent: () => import('./paginas/usuarios').then((m) => m.UsuariosPage) },
      {
        path: 'usuarios/:id',
        title: 'Conta · RotaVan Admin',
        loadComponent: () => import('./paginas/usuario-detalhe').then((m) => m.UsuarioDetalhePage),
      },
      { path: 'vinculos', title: 'Vínculos · RotaVan Admin', loadComponent: () => import('./paginas/vinculos').then((m) => m.VinculosPage) },
      {
        path: 'vinculos/:id',
        title: 'Vínculo · RotaVan Admin',
        loadComponent: () => import('./paginas/vinculo-detalhe').then((m) => m.VinculoDetalhePage),
      },
      {
        path: 'parametros',
        title: 'Parâmetros · RotaVan Admin',
        loadComponent: () => import('./paginas/parametros').then((m) => m.ParametrosPage),
      },
      { path: 'lgpd', title: 'Solicitações LGPD · RotaVan Admin', loadComponent: () => import('./paginas/lgpd').then((m) => m.LgpdPage) },
      { path: 'auditoria', title: 'Auditoria · RotaVan Admin', loadComponent: () => import('./paginas/auditoria').then((m) => m.AuditoriaPage) },
    ],
  },
  { path: '**', redirectTo: '' },
];
