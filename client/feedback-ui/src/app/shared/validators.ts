import { AbstractControl, FormGroup, ValidationErrors, ValidatorFn } from '@angular/forms';
import { ApiError } from '../core/http/api-error';

/**
 * Client-side validators. They mirror the server-side FluentValidation rules so users get
 * instant feedback; the server remains the source of truth and re-validates everything.
 */
export class AppValidators {
  /** 8-128 chars with upper, lower, digit and symbol (same policy as the Identity service). */
  static strongPassword(): ValidatorFn {
    return (control: AbstractControl): ValidationErrors | null => {
      const value = String(control.value ?? '');
      if (!value) {
        return null;
      }
      const missing: string[] = [];
      if (value.length < 8) missing.push('at least 8 characters');
      if (!/[A-Z]/.test(value)) missing.push('an uppercase letter');
      if (!/[a-z]/.test(value)) missing.push('a lowercase letter');
      if (!/\d/.test(value)) missing.push('a digit');
      if (!/[^A-Za-z0-9]/.test(value)) missing.push('a special character');
      return missing.length ? { passwordStrength: { missing } } : null;
    };
  }

  /** Group validator: the two controls must hold the same value (error is set on the second control). */
  static matchFields(field: string, confirmField: string): ValidatorFn {
    return (group: AbstractControl): ValidationErrors | null => {
      const form = group as FormGroup;
      const confirm = form.get(confirmField);
      if (!confirm) {
        return null;
      }
      const mismatch = !!confirm.value && form.get(field)?.value !== confirm.value;
      const { mismatch: _ignored, ...others } = confirm.errors ?? {};
      confirm.setErrors(mismatch ? { ...others, mismatch: true } : Object.keys(others).length ? others : null);
      return null;
    };
  }

  /** Rejects HTML/script markup characters. */
  static noMarkup(): ValidatorFn {
    return (control) => (/[<>]/.test(String(control.value ?? '')) ? { markup: true } : null);
  }

  /** Letters, spaces, apostrophes, dots and hyphens. */
  static personName(): ValidatorFn {
    return (control) => {
      const value = String(control.value ?? '').trim();
      return value && !/^\p{L}[\p{L} .'-]*$/u.test(value) ? { personName: true } : null;
    };
  }

  /** ISO date (yyyy-MM-dd) must be within [today - maxAgeDays, today]. */
  static dateWithin(maxAgeDays: number, today: () => Date = () => new Date()): ValidatorFn {
    return (control) => {
      if (!control.value) {
        return null;
      }
      const value = new Date(`${control.value}T00:00:00`);
      const now = today();
      const end = new Date(now.getFullYear(), now.getMonth(), now.getDate());
      const start = new Date(end);
      start.setDate(start.getDate() - maxAgeDays);
      if (value > end) return { futureDate: true };
      if (value < start) return { tooOld: { maxAgeDays } };
      return null;
    };
  }
}

/** Human-readable message for the first error on a control. */
export function errorMessage(control: AbstractControl | null, label: string): string {
  const errors = control?.errors;
  if (!errors) {
    return '';
  }
  if (errors['required']) return `${label} is required.`;
  if (errors['email']) return 'Enter a valid email address.';
  if (errors['minlength']) return `${label} must be at least ${errors['minlength'].requiredLength} characters.`;
  if (errors['maxlength']) return `${label} cannot exceed ${errors['maxlength'].requiredLength} characters.`;
  if (errors['min']) return `${label} must be at least ${errors['min'].min}.`;
  if (errors['max']) return `${label} must be at most ${errors['max'].max}.`;
  if (errors['passwordStrength']) return `Password needs ${errors['passwordStrength'].missing.join(', ')}.`;
  if (errors['mismatch']) return 'Passwords do not match.';
  if (errors['markup']) return `${label} cannot contain < or > characters.`;
  if (errors['personName']) return 'Use letters, spaces, apostrophes, dots and hyphens only.';
  if (errors['futureDate']) return 'The date cannot be in the future.';
  if (errors['tooOld']) return `The date cannot be more than ${errors['tooOld'].maxAgeDays} days ago.`;
  if (errors['server']) return errors['server'];
  return `${label} is invalid.`;
}

/**
 * Copies server-side field errors (ProblemDetails "errors") onto matching form controls.
 * Returns true when at least one error was attached to a control.
 */
export function applyServerErrors(form: FormGroup, error: unknown): boolean {
  if (!(error instanceof ApiError)) {
    return false;
  }
  let applied = false;
  for (const [field, messages] of Object.entries(error.fieldErrors)) {
    const control = form.get(field);
    if (control && messages.length) {
      control.setErrors({ ...(control.errors ?? {}), server: messages[0] });
      control.markAsTouched();
      applied = true;
    }
  }
  return applied;
}
