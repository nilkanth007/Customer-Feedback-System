import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { RouterLink } from '@angular/router';
import { FeedbackApi, LookupApi } from '../../../core/api/api.services';
import { ApiError } from '../../../core/http/api-error';
import { Feedback, FeedbackCategory, FeedbackChannel } from '../../../core/models';
import { StarRating } from '../../../shared/star-rating/star-rating';
import { AppValidators, applyServerErrors, errorMessage } from '../../../shared/validators';
import { label, sentimentBadge } from '../labels';

export const MAX_COMMENT_LENGTH = 2000;
export const LOW_RATING = 2;
export const MIN_LOW_RATING_COMMENT = 10;

@Component({
  selector: 'app-submit-feedback',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, MatCardModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatButtonModule, MatProgressSpinnerModule, StarRating],
  templateUrl: './submit-feedback.html',
  styleUrl: './submit-feedback.scss',
})
export class SubmitFeedback {
  private readonly feedbackApi = inject(FeedbackApi);
  private readonly lookupApi = inject(LookupApi);

  protected readonly stores = toSignal(this.lookupApi.stores$, { initialValue: [] });
  protected readonly lookups = toSignal(this.lookupApi.lookups$);
  protected readonly submitting = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly submitted = signal<Feedback | null>(null);
  protected readonly errorMessage = errorMessage;
  protected readonly label = label;
  protected readonly sentimentBadge = sentimentBadge;
  protected readonly maxCommentLength = MAX_COMMENT_LENGTH;
  protected readonly today = new Date().toISOString().slice(0, 10);

  protected readonly form = inject(FormBuilder).group({
    storeId: ['', Validators.required],
    rating: [null as number | null, [Validators.required, Validators.min(1), Validators.max(5)]],
    channel: ['InStore' as FeedbackChannel, Validators.required],
    visitDate: [this.today as string | null, AppValidators.dateWithin(90)],
    categoryHint: [null as FeedbackCategory | null],
    comment: ['', [Validators.maxLength(MAX_COMMENT_LENGTH)]],
  });

  constructor() {
    // Low ratings require an explanation (same business rule as the server).
    this.form.controls.rating.valueChanges.pipe(takeUntilDestroyed(inject(DestroyRef))).subscribe((rating) => {
      const comment = this.form.controls.comment;
      const base = [Validators.maxLength(MAX_COMMENT_LENGTH)];
      comment.setValidators(rating !== null && rating <= LOW_RATING ? [...base, Validators.required, Validators.minLength(MIN_LOW_RATING_COMMENT)] : base);
      comment.updateValueAndValidity();
    });
  }

  protected get commentRequired(): boolean {
    const rating = this.form.controls.rating.value;
    return rating !== null && rating <= LOW_RATING;
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const value = this.form.getRawValue();
    this.submitting.set(true);
    this.formError.set(null);
    this.feedbackApi
      .submit({
        storeId: value.storeId!,
        rating: value.rating!,
        channel: value.channel!,
        visitDate: value.visitDate || null,
        categoryHint: value.categoryHint,
        comment: value.comment?.trim() || null,
      })
      .subscribe({
        next: (feedback) => {
          this.submitting.set(false);
          this.submitted.set(feedback);
        },
        error: (error: unknown) => {
          this.submitting.set(false);
          if (!applyServerErrors(this.form, error) && error instanceof ApiError && error.status < 500) {
            this.formError.set(error.message);
          }
        },
      });
  }

  protected startOver(): void {
    this.submitted.set(null);
    this.form.reset({ storeId: '', rating: null, channel: 'InStore', visitDate: this.today, categoryHint: null, comment: '' });
  }
}
