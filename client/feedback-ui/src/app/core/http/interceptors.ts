import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { NotificationService } from '../notification.service';
import { ApiError } from './api-error';

/** Tags every API call with a correlation id so client errors can be matched with server logs. */
export const correlationIdInterceptor: HttpInterceptorFn = (request, next) =>
  request.url.includes('/api/') && !request.headers.has('X-Correlation-ID')
    ? next(request.clone({ setHeaders: { 'X-Correlation-ID': crypto.randomUUID() } }))
    : next(request);

/**
 * Converts HTTP failures into {@link ApiError}. Errors the user cannot fix in the current form
 * (network, server, throttling, permission) are also shown as a notification; validation and
 * business errors are left to the calling component.
 */
export const errorInterceptor: HttpInterceptorFn = (request, next) => {
  const notifications = inject(NotificationService);
  return next(request).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse)) {
        return throwError(() => error);
      }

      const apiError = ApiError.fromHttpError(error);
      if (apiError.status === 0 || apiError.status >= 500) {
        const reference = apiError.correlationId ? ` (ref: ${apiError.correlationId})` : '';
        notifications.error(`${apiError.message}${reference}`);
      } else if (apiError.status === 429 || apiError.status === 403) {
        notifications.error(apiError.status === 403 ? 'You do not have permission to do that.' : apiError.message);
      }

      return throwError(() => apiError);
    }),
  );
};
