import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, shareReplay } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  AnalyticsFilter,
  Dashboard,
  Feedback,
  FeedbackCategory,
  FeedbackQuery,
  Lookups,
  PagedResult,
  Store,
  SubmitFeedbackRequest,
} from '../models';

/** Builds query parameters, skipping null/undefined/empty values. */
export function toParams(values: object): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== null && value !== undefined && value !== '') {
      params = params.set(key, String(value));
    }
  }
  return params;
}

@Injectable({ providedIn: 'root' })
export class FeedbackApi {
  private readonly http = inject(HttpClient);
  private readonly url = `${environment.apiBaseUrl}/api/feedback`;

  submit(request: SubmitFeedbackRequest): Observable<Feedback> {
    return this.http.post<Feedback>(this.url, request);
  }

  mine(page: number, pageSize: number): Observable<PagedResult<Feedback>> {
    return this.http.get<PagedResult<Feedback>>(`${this.url}/mine`, { params: toParams({ page, pageSize }) });
  }

  search(query: FeedbackQuery): Observable<PagedResult<Feedback>> {
    return this.http.get<PagedResult<Feedback>>(this.url, { params: toParams(query) });
  }

  recategorize(id: string, category: FeedbackCategory): Observable<Feedback> {
    return this.http.patch<Feedback>(`${this.url}/${id}/category`, { category });
  }
}

@Injectable({ providedIn: 'root' })
export class LookupApi {
  private readonly http = inject(HttpClient);

  /** Reference data is cached for the lifetime of the app (server-side it is also cached in Redis). */
  readonly stores$: Observable<Store[]> = this.http.get<Store[]>(`${environment.apiBaseUrl}/api/stores`).pipe(shareReplay({ bufferSize: 1, refCount: false }));
  readonly lookups$: Observable<Lookups> = this.http.get<Lookups>(`${environment.apiBaseUrl}/api/lookups`).pipe(shareReplay({ bufferSize: 1, refCount: false }));
}

@Injectable({ providedIn: 'root' })
export class AnalyticsApi {
  private readonly http = inject(HttpClient);
  private readonly url = `${environment.apiBaseUrl}/api/analytics`;

  dashboard(filter: AnalyticsFilter): Observable<Dashboard> {
    return this.http.get<Dashboard>(`${this.url}/dashboard`, { params: toParams(filter) });
  }
}
