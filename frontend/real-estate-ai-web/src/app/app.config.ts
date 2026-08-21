import { ApplicationConfig, ErrorHandler, inject, provideAppInitializer, provideZoneChangeDetection } from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { routes } from './app.routes';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { errorLoggingInterceptor } from './core/interceptors/error-logging.interceptor';
import { GlobalErrorHandler } from './core/error/global-error-handler';
import { AuthService } from './core/services/auth.service';

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideRouter(routes),
    provideHttpClient(withInterceptors([authInterceptor, errorLoggingInterceptor])),
    { provide: ErrorHandler, useClass: GlobalErrorHandler },
    // Restores any persisted session BEFORE the router's first navigation
    // runs (Angular blocks bootstrap/the initial navigation on every
    // app initializer resolving) - this is what lets a returning user land
    // straight on /dashboard with no Login flash. See AuthService.initialize()
    // and guestGuard.
    provideAppInitializer(() => inject(AuthService).initialize()),
  ],
};
