import { HttpErrorResponse } from '@angular/common/http';

/** Normalized form of the backend's RFC 7807 ProblemDetails responses. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly errorCode: string,
    message: string,
    readonly fieldErrors: Record<string, string[]> = {},
    readonly correlationId?: string,
  ) {
    super(message);
    this.name = 'ApiError';
  }

  static fromHttpError(error: HttpErrorResponse): ApiError {
    if (error.status === 0) {
      return new ApiError(0, 'NETWORK_ERROR', 'Cannot reach the server. Please check your connection and try again.');
    }

    const body = (typeof error.error === 'object' && error.error) || {};
    const errors: Record<string, string[]> = {};
    for (const [key, messages] of Object.entries((body.errors as Record<string, string[]>) ?? {})) {
      // Normalize "Comment", "comment" and "$.comment" to the form control name "comment".
      const name = key.replace(/^\$\.?/, '');
      errors[name.charAt(0).toLowerCase() + name.slice(1)] = messages;
    }

    return new ApiError(
      error.status,
      (body.errorCode as string) ?? 'UNKNOWN_ERROR',
      (body.detail as string) ?? (body.title as string) ?? 'An unexpected error occurred.',
      errors,
      (body.correlationId as string) ?? error.headers?.get('X-Correlation-ID') ?? undefined,
    );
  }
}
