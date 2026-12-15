import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-not-found',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonModule],
  template: `<section class="error-page"><h1>Page not found</h1><p>The page you are looking for does not exist.</p><a mat-flat-button [routerLink]="auth.homeRoute()">Go home</a></section>`,
  styles: `.error-page { text-align: center; padding: 64px 16px; } h1 { font: var(--mat-sys-headline-medium); }`,
})
export class NotFound {
  protected readonly auth = inject(AuthService);
}

@Component({
  selector: 'app-forbidden',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonModule],
  template: `<section class="error-page"><h1>Access denied</h1><p>Your account does not have permission to view this page.</p><a mat-flat-button [routerLink]="auth.homeRoute()">Go home</a></section>`,
  styles: `.error-page { text-align: center; padding: 64px 16px; } h1 { font: var(--mat-sys-headline-medium); }`,
})
export class Forbidden {
  protected readonly auth = inject(AuthService);
}
