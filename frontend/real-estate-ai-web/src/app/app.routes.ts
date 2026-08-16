import { Routes } from '@angular/router';
import { authGuard } from './core/guards/auth.guard';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'login' },
  {
    path: 'login',
    loadComponent: () => import('./features/auth/login/login.component').then((m) => m.LoginComponent),
  },
  {
    path: 'register',
    loadComponent: () => import('./features/auth/register/register.component').then((m) => m.RegisterComponent),
  },
  {
    path: 'dashboard',
    canActivate: [authGuard],
    loadComponent: () => import('./features/dashboard/dashboard.component').then((m) => m.DashboardComponent),
  },
  {
    path: 'properties',
    canActivate: [authGuard],
    loadComponent: () => import('./features/properties/property-list/property-list.component').then((m) => m.PropertyListComponent),
  },
  {
    path: 'properties/new',
    canActivate: [authGuard],
    loadComponent: () => import('./features/properties/property-form/property-form.component').then((m) => m.PropertyFormComponent),
  },
  {
    path: 'properties/:id/edit',
    canActivate: [authGuard],
    loadComponent: () => import('./features/properties/property-form/property-form.component').then((m) => m.PropertyFormComponent),
  },
  {
    path: 'properties/:id',
    canActivate: [authGuard],
    loadComponent: () => import('./features/properties/property-detail/property-detail.component').then((m) => m.PropertyDetailComponent),
  },
  { path: '**', redirectTo: 'login' },
];
