import { ChangeDetectionStrategy, Component, forwardRef, input, signal } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';

/**
 * Accessible 1-5 star rating input implemented as a radio group, usable with reactive forms.
 * Supports arrow-key navigation and exposes a text label for screen readers.
 */
@Component({
  selector: 'app-star-rating',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => StarRating), multi: true }],
  template: `
    <div class="stars" role="radiogroup" [attr.aria-label]="label()" (keydown)="onKeydown($event)">
      @for (star of stars; track star) {
        <button
          type="button"
          role="radio"
          class="star"
          [class.filled]="star <= (hovered() ?? value() ?? 0)"
          [attr.aria-checked]="value() === star"
          [attr.aria-label]="star + (star === 1 ? ' star - ' : ' stars - ') + labels[star - 1]"
          [attr.tabindex]="(value() ?? 1) === star ? 0 : -1"
          [disabled]="disabled()"
          (click)="select(star)"
          (mouseenter)="hovered.set(star)"
          (mouseleave)="hovered.set(null)"
        >★</button>
      }
      <span class="caption" aria-live="polite">{{ value() ? labels[value()! - 1] : 'Select a rating' }}</span>
    </div>
  `,
  styles: `
    .stars { display: flex; align-items: center; gap: 4px; }
    .star { font-size: 32px; line-height: 1; background: none; border: 0; padding: 4px; cursor: pointer;
      color: var(--mat-sys-outline-variant); border-radius: 8px; }
    .star.filled { color: #f2a600; }
    .star:focus-visible { outline: 2px solid var(--mat-sys-primary); }
    .star:disabled { cursor: default; opacity: .6; }
    .caption { margin-left: 12px; color: var(--mat-sys-on-surface-variant); font: var(--mat-sys-body-medium); }
  `,
})
export class StarRating implements ControlValueAccessor {
  readonly label = input('Rating');
  protected readonly stars = [1, 2, 3, 4, 5];
  protected readonly labels = ['Very poor', 'Poor', 'Average', 'Good', 'Excellent'];
  protected readonly value = signal<number | null>(null);
  protected readonly hovered = signal<number | null>(null);
  protected readonly disabled = signal(false);

  private onChange: (value: number | null) => void = () => undefined;
  private onTouched: () => void = () => undefined;

  writeValue(value: number | null): void {
    this.value.set(value);
  }

  registerOnChange(fn: (value: number | null) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(isDisabled: boolean): void {
    this.disabled.set(isDisabled);
  }

  select(star: number): void {
    if (this.disabled()) {
      return;
    }
    this.value.set(star);
    this.onChange(star);
    this.onTouched();
  }

  protected onKeydown(event: KeyboardEvent): void {
    const current = this.value() ?? 0;
    if (event.key === 'ArrowRight' || event.key === 'ArrowUp') {
      this.select(Math.min(5, current + 1));
      event.preventDefault();
    } else if (event.key === 'ArrowLeft' || event.key === 'ArrowDown') {
      this.select(Math.max(1, current - 1));
      event.preventDefault();
    }
  }
}
