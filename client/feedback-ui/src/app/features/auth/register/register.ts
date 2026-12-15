import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { ApiError } from '../../../core/http/api-error';
import { NotificationService } from '../../../core/notification.service';
import { AppValidators, applyServerErrors, errorMessage } from '../../../shared/validators';

@Component({
  selector: 'app-register',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, MatCardModule, MatFormFieldModule, MatInputModule, MatButtonModule, MatProgressSpinnerModule],
  templateUrl: './register.html',
  styleUrl: '../auth.scss',
})
export class Register {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly notifications = inject(NotificationService);

  protected readonly submitting = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly errorMessage = errorMessage;
  protected readonly form = inject(FormBuilder).nonNullable.group(
    {
      fullName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(100), AppValidators.personName()]],
      email: ['', [Validators.required, Validators.email, Validators.maxLength(256), AppValidators.noMarkup()]],
      password: ['', [Validators.required, Validators.maxLength(128), AppValidators.strongPassword()]],
      confirmPassword: ['', [Validators.required]],
    },
    { validators: AppValidators.matchFields('password', 'confirmPassword') },
  );

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.submitting.set(true);
    this.formError.set(null);
    const value = this.form.getRawValue();
    this.auth.register({ ...value, fullName: value.fullName.trim(), email: value.email.trim() }).subscribe({
      next: (response) => {
        this.notifications.success(`Welcome, ${response.user.fullName}!`);
        void this.router.navigateByUrl(this.auth.homeRoute());
      },
      error: (error: unknown) => {
        this.submitting.set(false);
        if (!applyServerErrors(this.form, error) && error instanceof ApiError && error.status < 500) {
          this.formError.set(error.message);
        }
      },
    });
  }
}
