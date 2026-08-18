import { Routes } from '@angular/router';
import { authGuard } from './core/guards/auth.guard';
import { adminGuard } from './core/guards/admin.guard';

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
  {
    path: 'analytics',
    canActivate: [authGuard],
    loadComponent: () => import('./features/analytics/analytics-dashboard.component').then((m) => m.AnalyticsDashboardComponent),
  },
  {
    path: 'admin',
    canActivate: [authGuard, adminGuard],
    loadComponent: () => import('./features/admin/admin-dashboard.component').then((m) => m.AdminDashboardComponent),
  },
  {
    // Phase 18: the public property landing page - deliberately no
    // authGuard and outside the authenticated app shell (no app-header).
    // Singular "property" (not "properties") so it can never collide with
    // the authenticated /properties/:id route above.
    path: 'property/:slug',
    loadComponent: () => import('./features/public/property-landing/property-landing.component').then((m) => m.PropertyLandingComponent),
  },
  { path: '**', redirectTo: 'login' },
];
