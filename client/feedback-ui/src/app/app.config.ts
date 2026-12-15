import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, withComponentInputBinding, withInMemoryScrolling, TitleStrategy } from '@angular/router';
import { provideCharts, withDefaultRegisterables } from 'ng2-charts';
import { routes } from './app.routes';
import { authInterceptor } from './core/auth/auth.interceptor';
import { correlationIdInterceptor, errorInterceptor } from './core/http/interceptors';
import { AppTitleStrategy } from './core/title-strategy';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding(), withInMemoryScrolling({ scrollPositionRestoration: 'top' })),
    // Order matters: the auth interceptor (innermost) sees raw 401s and can refresh before errors are normalized.
    provideHttpClient(withFetch(), withInterceptors([correlationIdInterceptor, errorInterceptor, authInterceptor])),
    provideCharts(withDefaultRegisterables()),
    { provide: TitleStrategy, useClass: AppTitleStrategy },
  ],
};
