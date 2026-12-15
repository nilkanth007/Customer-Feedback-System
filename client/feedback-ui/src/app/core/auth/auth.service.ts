import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, finalize, shareReplay, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthResponse, LoginRequest, RegisterRequest, Role, User } from '../models';

interface Session {
  accessToken: string;
  accessTokenExpiresAtUtc: string;
  refreshToken: string;
  refreshTokenExpiresAtUtc: string;
  user: User;
}

const STORAGE_KEY = 'cfs.session';

/**
 * Holds the signed-in session. Tokens live in sessionStorage (cleared when the tab closes) so a
 * page refresh keeps the user signed in; access tokens are short-lived (15 min) and refreshed
 * transparently by the auth interceptor.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly baseUrl = `${environment.apiBaseUrl}/api/auth`;
  private readonly session = signal<Session | null>(AuthService.restore());
  private refreshInFlight$: Observable<AuthResponse> | null = null;

  readonly user = computed(() => this.session()?.user ?? null);
  readonly role = computed<Role | null>(() => this.session()?.user.role ?? null);
  readonly isAuthenticated = computed(() => this.session() !== null);
  readonly isManager = computed(() => this.role() === 'StoreManager' || this.role() === 'Admin');

  accessToken(): string | null {
    return this.session()?.accessToken ?? null;
  }

  hasRefreshToken(): boolean {
    const session = this.session();
    return !!session && new Date(session.refreshTokenExpiresAtUtc).getTime() > Date.now();
  }

  register(request: RegisterRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.baseUrl}/register`, request).pipe(tap((r) => this.store(r)));
  }

  login(request: LoginRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.baseUrl}/login`, request).pipe(tap((r) => this.store(r)));
  }

  /** Exchanges the refresh token; concurrent callers share one request. */
  refresh(): Observable<AuthResponse> {
    if (!this.refreshInFlight$) {
      const refreshToken = this.session()?.refreshToken ?? '';
      this.refreshInFlight$ = this.http.post<AuthResponse>(`${this.baseUrl}/refresh`, { refreshToken }).pipe(
        tap((r) => this.store(r)),
        finalize(() => (this.refreshInFlight$ = null)),
        shareReplay(1),
      );
    }
    return this.refreshInFlight$;
  }

  logout(): void {
    const refreshToken = this.session()?.refreshToken;
    if (refreshToken && this.accessToken()) {
      // Best effort: revoke the refresh token server-side.
      this.http.post(`${this.baseUrl}/logout`, { refreshToken }).subscribe({ error: () => undefined });
    }
    this.clearSession();
    void this.router.navigate(['/login']);
  }

  clearSession(): void {
    sessionStorage.removeItem(STORAGE_KEY);
    this.session.set(null);
  }

  /** Landing page for the signed-in user's role. */
  homeRoute(): string {
    if (!this.isAuthenticated()) {
      return '/login';
    }
    return this.isManager() ? '/dashboard' : '/feedback/new';
  }

  private store(response: AuthResponse): void {
    const session: Session = { ...response };
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    this.session.set(session);
  }

  private static restore(): Session | null {
    try {
      const raw = sessionStorage.getItem(STORAGE_KEY);
      if (!raw) {
        return null;
      }
      const session = JSON.parse(raw) as Session;
      return new Date(session.refreshTokenExpiresAtUtc).getTime() > Date.now() ? session : null;
    } catch {
      return null;
    }
  }
}
