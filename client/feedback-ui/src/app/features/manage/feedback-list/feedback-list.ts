import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { FeedbackApi, LookupApi } from '../../../core/api/api.services';
import { NotificationService } from '../../../core/notification.service';
import { Feedback, FeedbackCategory, FeedbackQuery, Sentiment } from '../../../core/models';
import { AppValidators, errorMessage } from '../../../shared/validators';
import { label, sentimentBadge } from '../../feedback/labels';

@Component({
  selector: 'app-feedback-list',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe, ReactiveFormsModule, MatCardModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatButtonModule,
    MatTableModule, MatPaginatorModule, MatProgressBarModule,
  ],
  templateUrl: './feedback-list.html',
  styleUrl: './feedback-list.scss',
})
export class FeedbackList implements OnInit {
  private readonly api = inject(FeedbackApi);
  private readonly notifications = inject(NotificationService);
  private readonly lookupApi = inject(LookupApi);

  /** Optional ?sentiment= query parameter (e.g. from the dashboard "View all" link). */
  readonly sentiment = input<Sentiment>();

  protected readonly stores = toSignal(this.lookupApi.stores$, { initialValue: [] });
  protected readonly lookups = toSignal(this.lookupApi.lookups$);
  protected readonly columns = ['createdAtUtc', 'storeName', 'rating', 'sentiment', 'comment', 'category'];
  protected readonly rows = signal<Feedback[]>([]);
  protected readonly total = signal(0);
  protected readonly loading = signal(false);
  protected readonly page = signal(1);
  protected readonly pageSize = signal(20);
  protected readonly label = label;
  protected readonly sentimentBadge = sentimentBadge;
  protected readonly errorMessage = errorMessage;

  protected readonly filters = inject(FormBuilder).group({
    storeId: [null as string | null],
    category: [null as FeedbackCategory | null],
    sentiment: [null as Sentiment | null],
    minRating: [null as number | null],
    maxRating: [null as number | null],
    search: ['', [AppValidators.noMarkup()]],
    sortBy: ['createdAt' as 'createdAt' | 'rating'],
  });

  ngOnInit(): void {
    if (this.sentiment()) {
      this.filters.patchValue({ sentiment: this.sentiment()! });
    }
    this.load();
  }

  protected applyFilters(): void {
    if (this.filters.invalid) {
      this.filters.markAllAsTouched();
      return;
    }
    this.page.set(1);
    this.load();
  }

  protected resetFilters(): void {
    this.filters.reset({ storeId: null, category: null, sentiment: null, minRating: null, maxRating: null, search: '', sortBy: 'createdAt' });
    this.applyFilters();
  }

  protected onPage(event: PageEvent): void {
    this.page.set(event.pageIndex + 1);
    this.pageSize.set(event.pageSize);
    this.load();
  }

  protected recategorize(row: Feedback, category: FeedbackCategory): void {
    if (category === row.category) {
      return;
    }
    this.api.recategorize(row.id, category).subscribe({
      next: (updated) => {
        this.rows.update((rows) => rows.map((r) => (r.id === updated.id ? updated : r)));
        this.notifications.success(`Category changed to ${label(category)}.`);
      },
      error: () => this.notifications.error('The category could not be changed. Please try again.'),
    });
  }

  private load(): void {
    const value = this.filters.getRawValue();
    const query: FeedbackQuery = {
      page: this.page(),
      pageSize: this.pageSize(),
      storeId: value.storeId,
      category: value.category,
      sentiment: value.sentiment,
      minRating: value.minRating,
      maxRating: value.maxRating,
      search: value.search?.trim() || null,
      sortBy: value.sortBy ?? 'createdAt',
      sortDirection: 'desc',
    };
    this.loading.set(true);
    this.api.search(query).subscribe({
      next: (result) => {
        this.rows.set(result.items);
        this.total.set(result.totalCount);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }
}
