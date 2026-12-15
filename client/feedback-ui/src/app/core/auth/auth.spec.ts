import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { MatSnackBar } from '@angular/material/snack-bar';
import { AuthResponse, Role } from '../models';
import { correlationIdInterceptor, errorInterceptor } from '../http/interceptors';
import { ApiError } from '../http/api-error';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { authGuard, guestGuard, roleGuard } from './guards';

function authResponse(role: Role = 'Customer', token = 'access-1'): AuthResponse {
  const future = new Date(Date.now() + 3_600_000).toISOString();
  return {
    accessToken: token,
    accessTokenExpiresAtUtc: future,
    refreshToken: 'refresh-1',
    refreshTokenExpiresAtUtc: future,
    user: { id: 'u1', fullName: 'Jane', email: 'jane@example.com', role, isActive: true, createdAtUtc: future },
  };
}

describe('Auth', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;
  let auth: AuthService;
  const snackBar = { open: vi.fn() };

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([correlationIdInterceptor, errorInterceptor, authInterceptor])),
        provideHttpClientTesting(),
        { provide: MatSnackBar, useValue: snackBar },
      ],
    });
    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
  });

  afterEach(() => httpMock.verify());

  function login(role: Role = 'Customer'): void {
    auth.login({ email: 'jane@example.com', password: 'Secret@123' }).subscribe();
    httpMock.expectOne('/api/auth/login').flush(authResponse(role));
  }

  it('stores the session after login and exposes role helpers', () => {
    login('StoreManager');

    expect(auth.isAuthenticated()).toBe(true);
    expect(auth.isManager()).toBe(true);
    expect(auth.homeRoute()).toBe('/dashboard');
    expect(sessionStorage.getItem('cfs.session')).toContain('access-1');
  });

  it('attaches the bearer token and a correlation id to API calls', () => {
    login();
    http.get('/api/feedback/mine').subscribe();

    const request = httpMock.expectOne('/api/feedback/mine');
    expect(request.request.headers.get('Authorization')).toBe('Bearer access-1');
    expect(request.request.headers.get('X-Correlation-ID')).toBeTruthy();
    request.flush({});
  });

  it('does not attach tokens to anonymous auth endpoints', () => {
    login();
    auth.register({ fullName: 'A', email: 'a@b.com', password: 'x', confirmPassword: 'x' }).subscribe();

    const request = httpMock.expectOne('/api/auth/register');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush(authResponse());
  });

  it('refreshes the token once on 401 and retries the request', () => {
    login();
    let result: unknown;
    http.get('/api/feedback/mine').subscribe((r) => (result = r));

    httpMock.expectOne('/api/feedback/mine').flush(null, { status: 401, statusText: 'Unauthorized' });
    httpMock.expectOne('/api/auth/refresh').flush(authResponse('Customer', 'access-2'));
    const retried = httpMock.expectOne('/api/feedback/mine');
    expect(retried.request.headers.get('Authorization')).toBe('Bearer access-2');
    retried.flush({ ok: true });

    expect(result).toEqual({ ok: true });
  });

  it('clears the session when the refresh fails', () => {
    login();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    let failed = false;
    http.get('/api/feedback/mine').subscribe({ error: () => (failed = true) });

    httpMock.expectOne('/api/feedback/mine').flush(null, { status: 401, statusText: 'Unauthorized' });
    httpMock.expectOne('/api/auth/refresh').flush({ errorCode: 'INVALID_REFRESH_TOKEN' }, { status: 401, statusText: 'Unauthorized' });

    expect(failed).toBe(true);
    expect(auth.isAuthenticated()).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/login'], expect.anything());
  });

  it('converts errors to ApiError and notifies on server failures', () => {
    let error: unknown;
    http.get('/api/stores').subscribe({ error: (e) => (error = e) });
    httpMock.expectOne('/api/stores').flush({ detail: 'Boom', correlationId: 'c-1' }, { status: 500, statusText: 'Server Error' });

    expect(error).toBeInstanceOf(ApiError);
    expect(snackBar.open).toHaveBeenCalled();
  });

  it('logout revokes the refresh token and clears the session', () => {
    login();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    auth.logout();

    httpMock.expectOne('/api/auth/logout').flush(null, { status: 204, statusText: 'No Content' });
    expect(auth.isAuthenticated()).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/login']);
  });

  describe('guards', () => {
    const route = {} as ActivatedRouteSnapshot;
    const state = { url: '/dashboard' } as RouterStateSnapshot;
    const run = (guard: typeof authGuard) => TestBed.runInInjectionContext(() => guard(route, state));

    it('authGuard redirects anonymous users to login with a return url', () => {
      const result = run(authGuard) as UrlTree;
      expect(result.toString()).toBe('/login?returnUrl=%2Fdashboard');
    });

    it('roleGuard allows matching roles and forbids others', () => {
      login('Customer');
      expect((run(roleGuard('StoreManager', 'Admin')) as UrlTree).toString()).toBe('/forbidden');
      expect(run(roleGuard('Customer'))).toBe(true);
    });

    it('guestGuard sends signed-in users home', () => {
      expect(run(guestGuard)).toBe(true);
      login('Admin');
      expect((run(guestGuard) as UrlTree).toString()).toBe('/dashboard');
    });
  });
});
