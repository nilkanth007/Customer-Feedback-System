import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

const ANONYMOUS_ENDPOINTS = ['/api/auth/login', '/api/auth/register', '/api/auth/refresh'];

function withToken(request: HttpRequest<unknown>, token: string): HttpRequest<unknown> {
  return request.clone({ setHeaders: { Authorization: `Bearer ${token}` } });
}

/**
 * Attaches the bearer token to API calls. On a 401 it refreshes the token once and retries;
 * if the refresh fails the session is cleared and the user is sent to the login page.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (!request.url.includes('/api/') || ANONYMOUS_ENDPOINTS.some((endpoint) => request.url.includes(endpoint))) {
    return next(request);
  }

  const token = auth.accessToken();
  return next(token ? withToken(request, token) : request).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401 || !auth.hasRefreshToken()) {
        return throwError(() => error);
      }

      return auth.refresh().pipe(
        switchMap((response) => next(withToken(request, response.accessToken))),
        catchError((refreshError: unknown) => {
          auth.clearSession();
          void router.navigate(['/login'], { queryParams: { returnUrl: router.url } });
          return throwError(() => refreshError);
        }),
      );
    }),
  );
};
