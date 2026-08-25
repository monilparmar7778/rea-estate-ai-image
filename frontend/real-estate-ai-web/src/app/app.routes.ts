import { Routes } from '@angular/router';
import { authGuard } from './core/guards/auth.guard';
import { adminGuard } from './core/guards/admin.guard';
import { guestGuard } from './core/guards/guest.guard';

// Phase 36 ("UI/UX Final Polish"): a `title` on each route - Angular
// Router's default TitleStrategy applies these to document.title
// automatically (no extra provider needed, see app.config.ts's plain
// `provideRouter(routes)`) - previously every page shared the raw
// Angular-CLI-generated "RealEstateAiWeb" from index.html, never
// customized. The one exception is /property/:slug, which sets its own
// dynamic per-property title at runtime (Phase 27 - see
// PropertyLandingComponent); the static title here is just what briefly
// shows before that component loads.
const BRAND = 'RealEstateAI India';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'login' },
  {
    path: 'login',
    title: `Log In - ${BRAND}`,
    canActivate: [guestGuard],
    loadComponent: () => import('./features/auth/login/login.component').then((m) => m.LoginComponent),
  },
  {
    path: 'register',
    title: `Create Your Workspace - ${BRAND}`,
    canActivate: [guestGuard],
    loadComponent: () => import('./features/auth/register/register.component').then((m) => m.RegisterComponent),
  },
  {
    path: 'dashboard',
    title: `Dashboard - ${BRAND}`,
    canActivate: [authGuard],
    loadComponent: () => import('./features/dashboard/dashboard.component').then((m) => m.DashboardComponent),
  },
  {
    path: 'properties',
    title: `Properties - ${BRAND}`,
    canActivate: [authGuard],
    loadComponent: () => import('./features/properties/property-list/property-list.component').then((m) => m.PropertyListComponent),
  },
  {
    path: 'properties/new',
    title: `Add Property - ${BRAND}`,
    canActivate: [authGuard],
    loadComponent: () => import('./features/properties/property-form/property-form.component').then((m) => m.PropertyFormComponent),
  },
  {
    path: 'properties/:id/edit',
    title: `Edit Property - ${BRAND}`,
    canActivate: [authGuard],
    loadComponent: () => import('./features/properties/property-form/property-form.component').then((m) => m.PropertyFormComponent),
  },
  {
    path: 'properties/:id',
    title: `Property Details - ${BRAND}`,
    canActivate: [authGuard],
    loadComponent: () => import('./features/properties/property-detail/property-detail.component').then((m) => m.PropertyDetailComponent),
  },
  {
    path: 'analytics',
    title: `Analytics - ${BRAND}`,
    canActivate: [authGuard],
    loadComponent: () => import('./features/analytics/analytics-dashboard.component').then((m) => m.AnalyticsDashboardComponent),
  },
  {
    path: 'website-analyzer',
    title: `AI Content Idea Generator - ${BRAND}`,
    canActivate: [authGuard],
    loadComponent: () => import('./features/website-analyzer/website-analyzer.component').then((m) => m.WebsiteAnalyzerComponent),
  },
  {
    path: 'admin',
    title: `Admin - ${BRAND}`,
    canActivate: [authGuard, adminGuard],
    loadComponent: () => import('./features/admin/admin-dashboard.component').then((m) => m.AdminDashboardComponent),
  },
  {
    // Phase 18: the public property landing page - deliberately no
    // authGuard and outside the authenticated app shell (no app-header).
    // Singular "property" (not "properties") so it can never collide with
    // the authenticated /properties/:id route above.
    path: 'property/:slug',
    title: BRAND,
    loadComponent: () => import('./features/public/property-landing/property-landing.component').then((m) => m.PropertyLandingComponent),
  },
  {
    path: '**',
    title: `Page Not Found - ${BRAND}`,
    loadComponent: () => import('./shared/not-found/not-found.component').then((m) => m.NotFoundComponent),
  },
];
