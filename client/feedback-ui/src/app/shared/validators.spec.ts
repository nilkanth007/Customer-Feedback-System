import { HttpErrorResponse } from '@angular/common/http';
import { FormControl, FormGroup } from '@angular/forms';
import { ApiError } from '../core/http/api-error';
import { AppValidators, applyServerErrors, errorMessage } from './validators';

describe('AppValidators', () => {
  it('strongPassword lists every missing requirement', () => {
    const control = new FormControl('abc', AppValidators.strongPassword());
    expect(control.errors?.['passwordStrength'].missing).toEqual([
      'at least 8 characters',
      'an uppercase letter',
      'a digit',
      'a special character',
    ]);
    control.setValue('Secret@123');
    expect(control.valid).toBe(true);
  });

  it('strongPassword ignores empty values (handled by required)', () => {
    expect(new FormControl('', AppValidators.strongPassword()).valid).toBe(true);
  });

  it('matchFields flags the confirmation control', () => {
    const form = new FormGroup(
      { password: new FormControl('Secret@123'), confirm: new FormControl('Other@123') },
      { validators: AppValidators.matchFields('password', 'confirm') },
    );
    expect(form.controls.confirm.hasError('mismatch')).toBe(true);
    form.controls.confirm.setValue('Secret@123');
    expect(form.controls.confirm.errors).toBeNull();
  });

  it('noMarkup rejects angle brackets', () => {
    expect(new FormControl('<script>', AppValidators.noMarkup()).hasError('markup')).toBe(true);
    expect(new FormControl('fine text', AppValidators.noMarkup()).valid).toBe(true);
  });

  it('personName accepts letters, apostrophes and hyphens only', () => {
    expect(new FormControl("Anne-Marie O'Neil", AppValidators.personName()).valid).toBe(true);
    expect(new FormControl('R2D2', AppValidators.personName()).hasError('personName')).toBe(true);
  });

  it('dateWithin rejects future and too-old dates', () => {
    const today = () => new Date(2026, 11, 15);
    const validator = AppValidators.dateWithin(90, today);
    expect(validator(new FormControl('2026-12-16'))).toEqual({ futureDate: true });
    expect(validator(new FormControl('2026-08-01'))).toEqual({ tooOld: { maxAgeDays: 90 } });
    expect(validator(new FormControl('2026-12-01'))).toBeNull();
    expect(validator(new FormControl(''))).toBeNull();
  });
});

describe('errorMessage', () => {
  it('maps validation errors to readable messages', () => {
    expect(errorMessage(new FormControl(null, { validators: () => ({ required: true }) }), 'Email')).toBe('Email is required.');
    expect(errorMessage(new FormControl('x', { validators: () => ({ minlength: { requiredLength: 10 } }) }), 'Comment')).toBe('Comment must be at least 10 characters.');
    expect(errorMessage(new FormControl('x', { validators: () => ({ server: 'From server' }) }), 'X')).toBe('From server');
    expect(errorMessage(new FormControl('ok'), 'X')).toBe('');
  });
});

describe('applyServerErrors', () => {
  it('copies ProblemDetails field errors onto matching controls', () => {
    const form = new FormGroup({ email: new FormControl('a@b.com'), password: new FormControl('x') });
    const error = ApiError.fromHttpError(
      new HttpErrorResponse({ status: 400, error: { errorCode: 'VALIDATION_FAILED', detail: 'Invalid', errors: { Email: ['Taken'] } } }),
    );

    expect(applyServerErrors(form, error)).toBe(true);
    expect(form.controls.email.errors?.['server']).toBe('Taken');
    expect(applyServerErrors(form, new Error('other'))).toBe(false);
  });
});
