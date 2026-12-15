import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { FeedbackApi } from '../../../core/api/api.services';
import { Feedback } from '../../../core/models';
import { label, sentimentBadge } from '../labels';

@Component({
  selector: 'app-my-feedback',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, MatCardModule, MatPaginatorModule, MatButtonModule, MatProgressBarModule],
  template: `
    <header class="page-header">
      <h1>My feedback</h1>
      <a mat-flat-button routerLink="/feedback/new">Give feedback</a>
    </header>
    @if (loading()) { <mat-progress-bar mode="indeterminate" aria-label="Loading feedback" /> }
    @if (!loading() && items().length === 0) {
      <mat-card appearance="outlined" class="empty"><p>You have not shared any feedback yet.</p></mat-card>
    }
    <ul class="list">
      @for (item of items(); track item.id) {
        <li>
          <mat-card appearance="outlined">
            <mat-card-content>
              <div class="meta">
                <strong>{{ item.storeName }}</strong>
                <span class="stars" [attr.aria-label]="item.rating + ' out of 5 stars'">{{ '★'.repeat(item.rating) }}{{ '☆'.repeat(5 - item.rating) }}</span>
                <span class="badge" [class]="sentimentBadge(item.sentiment).css">{{ sentimentBadge(item.sentiment).symbol }} {{ sentimentBadge(item.sentiment).text }}</span>
                <span class="chip">{{ label(item.category) }}</span>
                <time class="date" [attr.datetime]="item.createdAtUtc">{{ item.createdAtUtc | date: 'medium' }}</time>
              </div>
              @if (item.comment) { <p class="comment">{{ item.comment }}</p> }
            </mat-card-content>
          </mat-card>
        </li>
      }
    </ul>
    @if (total() > pageSize) {
      <mat-paginator [length]="total()" [pageSize]="pageSize" [pageIndex]="page() - 1" [hidePageSize]="true" (page)="onPage($event)" aria-label="Feedback pages" />
    }
  `,
  styles: `
    .page-header { display: flex; align-items: center; justify-content: space-between; margin-bottom: 16px; }
    h1 { font: var(--mat-sys-headline-small); margin: 0; }
    .list { list-style: none; padding: 0; margin: 0; display: grid; gap: 12px; }
    .meta { display: flex; flex-wrap: wrap; align-items: center; gap: 12px; }
    .stars { color: #b37a00; letter-spacing: 2px; }
    .date { margin-left: auto; color: var(--mat-sys-on-surface-variant); font: var(--mat-sys-body-small); }
    .comment { margin: 12px 0 0; white-space: pre-line; }
    .empty p { padding: 16px; margin: 0; }
  `,
})
export class MyFeedback {
  private readonly api = inject(FeedbackApi);
  protected readonly pageSize = 10;
  protected readonly items = signal<Feedback[]>([]);
  protected readonly total = signal(0);
  protected readonly page = signal(1);
  protected readonly loading = signal(true);
  protected readonly label = label;
  protected readonly sentimentBadge = sentimentBadge;

  constructor() {
    this.load();
  }

  protected onPage(event: PageEvent): void {
    this.page.set(event.pageIndex + 1);
    this.load();
  }

  private load(): void {
    this.loading.set(true);
    this.api.mine(this.page(), this.pageSize).subscribe({
      next: (result) => {
        this.items.set(result.items);
        this.total.set(result.totalCount);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }
}
