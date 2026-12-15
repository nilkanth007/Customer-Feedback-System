import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { ApiError } from './api-error';

describe('ApiError', () => {
  it('parses ProblemDetails responses', () => {
    const error = ApiError.fromHttpError(
      new HttpErrorResponse({
        status: 409,
        error: { errorCode: 'EMAIL_ALREADY_REGISTERED', detail: 'Already exists', correlationId: 'abc', errors: { '$.storeId': ['Bad'] } },
      }),
    );

    expect(error.status).toBe(409);
    expect(error.errorCode).toBe('EMAIL_ALREADY_REGISTERED');
    expect(error.message).toBe('Already exists');
    expect(error.correlationId).toBe('abc');
    expect(error.fieldErrors['storeId']).toEqual(['Bad']);
  });

  it('describes network failures', () => {
    const error = ApiError.fromHttpError(new HttpErrorResponse({ status: 0 }));
    expect(error.errorCode).toBe('NETWORK_ERROR');
  });

  it('falls back to defaults and the correlation header', () => {
    const error = ApiError.fromHttpError(
      new HttpErrorResponse({ status: 500, error: 'boom', headers: new HttpHeaders({ 'X-Correlation-ID': 'hdr-1' }) }),
    );
    expect(error.errorCode).toBe('UNKNOWN_ERROR');
    expect(error.correlationId).toBe('hdr-1');
  });
});
