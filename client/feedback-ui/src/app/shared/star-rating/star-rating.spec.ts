import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { StarRating } from './star-rating';

@Component({
  imports: [StarRating, ReactiveFormsModule],
  template: `<app-star-rating [formControl]="control" />`,
})
class Host {
  control = new FormControl<number | null>(null);
}

describe('StarRating', () => {
  it('updates the form control when a star is clicked and supports arrow keys', async () => {
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    const buttons = fixture.nativeElement.querySelectorAll('button[role="radio"]') as NodeListOf<HTMLButtonElement>;

    expect(buttons.length).toBe(5);
    buttons[3].click();
    expect(fixture.componentInstance.control.value).toBe(4);

    fixture.nativeElement.querySelector('[role="radiogroup"]').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight' }));
    expect(fixture.componentInstance.control.value).toBe(5);
    await fixture.whenStable();
    expect(buttons[4].getAttribute('aria-checked')).toBe('true');
  });

  it('reflects values written by the form and respects disabled state', async () => {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.control.setValue(2);
    fixture.componentInstance.control.disable();
    await fixture.whenStable();

    const buttons = fixture.nativeElement.querySelectorAll('button[role="radio"]') as NodeListOf<HTMLButtonElement>;
    expect(buttons[1].getAttribute('aria-checked')).toBe('true');
    expect(buttons[0].disabled).toBe(true);
    expect(fixture.nativeElement.textContent).toContain('Poor');
  });
});
