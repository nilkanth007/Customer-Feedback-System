import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { RouterLink } from '@angular/router';
import { ChartData, ChartOptions } from 'chart.js';
import { BaseChartDirective } from 'ng2-charts';
import { AnalyticsApi, LookupApi } from '../../core/api/api.services';
import { Dashboard as DashboardModel, TrendGranularity } from '../../core/models';
import { label } from '../feedback/labels';
import { baseOptions, chartTheme } from './chart-theme';

export interface KpiTile {
  title: string;
  value: string;
  delta: string | null;
  /** 'good' | 'bad' | 'flat' - always rendered with an arrow and words, never color alone. */
  trend: 'good' | 'bad' | 'flat';
  arrow: string;
}

/** Formats a KPI delta; `higherIsBetter` decides whether an increase is good news. */
export function describeDelta(change: number | null | undefined, unit: string, higherIsBetter: boolean): Pick<KpiTile, 'delta' | 'trend' | 'arrow'> {
  if (change === null || change === undefined) {
    return { delta: null, trend: 'flat', arrow: '' };
  }
  if (change === 0) {
    return { delta: 'No change', trend: 'flat', arrow: '→' };
  }
  const up = change > 0;
  return {
    delta: `${up ? '+' : '−'}${Math.abs(change)}${unit}`,
    trend: up === higherIsBetter ? 'good' : 'bad',
    arrow: up ? '▲' : '▼',
  };
}

type TableKey = 'csat' | 'volume' | 'categories' | 'ratings';

@Component({
  selector: 'app-dashboard',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    DatePipe, DecimalPipe, FormsModule, RouterLink, BaseChartDirective, MatCardModule, MatButtonModule, MatButtonToggleModule,
    MatFormFieldModule, MatSelectModule, MatProgressBarModule,
  ],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class Dashboard {
  private readonly analytics = inject(AnalyticsApi);
  protected readonly stores = toSignal(inject(LookupApi).stores$, { initialValue: [] });

  protected readonly periodDays = signal(30);
  protected readonly storeId = signal<string | null>(null);
  protected readonly granularity = signal<TrendGranularity>('Daily');
  protected readonly data = signal<DashboardModel | null>(null);
  protected readonly loading = signal(false);
  protected readonly failed = signal(false);
  protected readonly tables = signal<Record<TableKey, boolean>>({ csat: false, volume: false, categories: false, ratings: false });
  protected readonly label = label;

  private readonly theme = chartTheme();

  protected readonly kpis = computed<KpiTile[]>(() => {
    const summary = this.data()?.summary;
    if (!summary) {
      return [];
    }
    const { current, change } = summary;
    return [
      { title: 'Feedback received', value: current.totalFeedback.toLocaleString(), ...describeDelta(change.totalFeedbackChangePercent, '%', true) },
      { title: 'Average rating', value: current.totalFeedback ? `${current.averageRating.toFixed(2)} / 5` : '–', ...describeDelta(change.averageRatingChange, '', true) },
      { title: 'Customer satisfaction (CSAT)', value: current.totalFeedback ? `${current.csatPercent}%` : '–', ...describeDelta(change.csatChange, ' pts', true) },
      { title: 'Negative feedback', value: current.totalFeedback ? `${current.negativePercent}%` : '–', ...describeDelta(change.negativePercentChange, ' pts', false) },
    ];
  });

  protected readonly csatChart = computed<ChartData<'line'>>(() => {
    const trend = this.data()?.trend ?? [];
    return {
      labels: trend.map((p) => this.periodLabel(p.periodStart)),
      datasets: [
        {
          label: 'CSAT %',
          data: trend.map((p) => (p.count ? p.csatPercent : null)),
          borderColor: this.theme.primary,
          backgroundColor: this.theme.primary,
          borderWidth: 2,
          pointRadius: trend.length > 45 ? 0 : 4,
          pointHoverRadius: 6,
          pointBorderColor: this.theme.surface,
          pointBorderWidth: 2,
          spanGaps: true,
          cubicInterpolationMode: 'monotone',
        },
      ],
    };
  });

  protected readonly volumeChart = computed<ChartData<'bar'>>(() => {
    const trend = this.data()?.trend ?? [];
    const series = (name: string, color: string, values: number[]) => ({
      label: name,
      data: values,
      backgroundColor: color,
      borderColor: this.theme.surface,
      borderWidth: 1,
      borderRadius: 4,
      maxBarThickness: 28,
    });
    return {
      labels: trend.map((p) => this.periodLabel(p.periodStart)),
      datasets: [
        series('Positive', this.theme.positive, trend.map((p) => p.positive)),
        series('Neutral', this.theme.neutral, trend.map((p) => p.neutral)),
        series('Negative', this.theme.negative, trend.map((p) => p.negative)),
      ],
    };
  });

  protected readonly categoryChart = computed<ChartData<'bar'>>(() => {
    const categories = this.data()?.categories ?? [];
    return {
      labels: categories.map((c) => label(c.category)),
      datasets: [{ label: 'Feedback', data: categories.map((c) => c.count), backgroundColor: this.theme.primary, borderRadius: 4, maxBarThickness: 22 }],
    };
  });

  protected readonly ratingChart = computed<ChartData<'bar'>>(() => {
    const distribution = this.data()?.summary.current.ratingDistribution ?? [];
    return {
      labels: distribution.map((r) => `${r.rating} ★`),
      datasets: [{ label: 'Feedback', data: distribution.map((r) => r.count), backgroundColor: this.theme.primary, borderRadius: 4, maxBarThickness: 40 }],
    };
  });

  protected readonly csatOptions: ChartOptions<'line'> = baseOptions(this.theme, { yMax: 100 }) as ChartOptions<'line'>;
  protected readonly volumeOptions: ChartOptions<'bar'> = baseOptions(this.theme, { stacked: true, legend: true }) as ChartOptions<'bar'>;
  protected readonly ratingOptions: ChartOptions<'bar'> = baseOptions(this.theme) as ChartOptions<'bar'>;
  protected readonly categoryOptions: ChartOptions<'bar'> = (() => {
    const options = baseOptions(this.theme, { horizontal: true }) as ChartOptions<'bar'>;
    options.plugins!.tooltip!.callbacks = {
      afterLabel: (item) => {
        const category = this.data()?.categories[item.dataIndex];
        return category ? [`Share: ${category.percent}%`, `Avg rating: ${category.averageRating}`, `Negative: ${category.negativePercent}%`] : [];
      },
    };
    return options;
  })();

  constructor() {
    this.load();
  }

  protected setPeriod(days: number): void {
    this.periodDays.set(days);
    if (days > 60 && this.granularity() === 'Daily') {
      this.granularity.set('Weekly');
    }
    this.load();
  }

  protected setStore(storeId: string | null): void {
    this.storeId.set(storeId);
    this.load();
  }

  protected setGranularity(granularity: TrendGranularity): void {
    this.granularity.set(granularity);
    this.load();
  }

  protected toggleTable(key: TableKey): void {
    this.tables.update((t) => ({ ...t, [key]: !t[key] }));
  }

  protected load(): void {
    const to = new Date();
    const from = new Date(to);
    from.setUTCDate(from.getUTCDate() - (this.periodDays() - 1));
    this.loading.set(true);
    this.failed.set(false);
    this.analytics
      .dashboard({ from: from.toISOString().slice(0, 10), to: to.toISOString().slice(0, 10), storeId: this.storeId(), granularity: this.granularity() })
      .subscribe({
        next: (dashboard) => {
          this.data.set(dashboard);
          this.loading.set(false);
        },
        error: () => {
          this.loading.set(false);
          this.failed.set(true);
        },
      });
  }

  protected periodLabel(isoDate: string): string {
    const date = new Date(`${isoDate}T00:00:00`);
    return this.granularity() === 'Monthly'
      ? date.toLocaleDateString(undefined, { month: 'short', year: 'numeric' })
      : date.toLocaleDateString(undefined, { day: 'numeric', month: 'short' });
  }
}
