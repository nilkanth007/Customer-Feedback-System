import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatToolbarModule } from '@angular/material/toolbar';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../core/auth/auth.service';

@Component({
  selector: 'app-shell',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, MatToolbarModule, MatButtonModule],
  template: `
    <a class="skip-link" href="#main">Skip to content</a>
    <mat-toolbar class="toolbar">
      <a routerLink="/" class="brand" aria-label="Customer Feedback home">Customer Feedback</a>
      @if (auth.isAuthenticated()) {
        <nav class="nav" aria-label="Main">
          @if (auth.isManager()) {
            <a mat-button routerLink="/dashboard" routerLinkActive="active">Dashboard</a>
            <a mat-button routerLink="/manage/feedback" routerLinkActive="active">All feedback</a>
          } @else {
            <a mat-button routerLink="/feedback/new" routerLinkActive="active">Give feedback</a>
            <a mat-button routerLink="/feedback/mine" routerLinkActive="active">My feedback</a>
          }
        </nav>
        <span class="spacer"></span>
        <span class="user" data-testid="current-user">{{ auth.user()?.fullName }} · {{ roleLabel() }}</span>
        <button mat-stroked-button type="button" (click)="auth.logout()">Sign out</button>
      } @else {
        <span class="spacer"></span>
        <a mat-button routerLink="/login">Sign in</a>
        <a mat-flat-button routerLink="/register">Create account</a>
      }
    </mat-toolbar>
    <main id="main" class="content" tabindex="-1">
      <router-outlet />
    </main>
  `,
  styles: `
    .toolbar { position: sticky; top: 0; z-index: 10; gap: 8px; background: var(--mat-sys-surface-container); border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .brand { font: var(--mat-sys-title-large); color: var(--mat-sys-on-surface); text-decoration: none; margin-right: 16px; }
    .nav { display: flex; gap: 4px; }
    .nav .active { background: var(--mat-sys-secondary-container); }
    .spacer { flex: 1; }
    .user { font: var(--mat-sys-body-medium); color: var(--mat-sys-on-surface-variant); margin-right: 8px; }
    .content { max-width: 1280px; margin: 0 auto; padding: 24px 16px 48px; outline: none; }
    .skip-link { position: absolute; left: -999px; }
    .skip-link:focus { left: 8px; top: 8px; z-index: 100; background: var(--mat-sys-surface); padding: 8px; }
    @media (max-width: 720px) { .user { display: none; } .brand { font: var(--mat-sys-title-medium); } }
  `,
})
export class Shell {
  protected readonly auth = inject(AuthService);

  protected roleLabel(): string {
    return { Customer: 'Customer', StoreManager: 'Store manager', Admin: 'Administrator' }[this.auth.role() ?? 'Customer'];
  }
}
