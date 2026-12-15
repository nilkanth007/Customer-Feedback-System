export type Role = 'Customer' | 'StoreManager' | 'Admin';

export type FeedbackCategory =
  | 'Other'
  | 'ProductQuality'
  | 'StaffBehaviour'
  | 'Cleanliness'
  | 'Pricing'
  | 'CheckoutWaitTime'
  | 'ProductAvailability';

export type Sentiment = 'Negative' | 'Neutral' | 'Positive';
export type FeedbackChannel = 'InStore' | 'Online' | 'MobileApp' | 'Phone';
export type TrendGranularity = 'Daily' | 'Weekly' | 'Monthly';

export interface User {
  id: string;
  fullName: string;
  email: string;
  role: Role;
  isActive: boolean;
  createdAtUtc: string;
  lastLoginAtUtc?: string;
}

export interface AuthResponse {
  accessToken: string;
  accessTokenExpiresAtUtc: string;
  refreshToken: string;
  refreshTokenExpiresAtUtc: string;
  user: User;
}

export interface RegisterRequest {
  fullName: string;
  email: string;
  password: string;
  confirmPassword: string;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface Store {
  id: string;
  code: string;
  name: string;
  city: string;
}

export interface LookupItem {
  value: string;
  label: string;
}

export interface Lookups {
  categories: LookupItem[];
  channels: LookupItem[];
  sentiments: LookupItem[];
}

export interface SubmitFeedbackRequest {
  storeId: string;
  rating: number;
  comment: string | null;
  channel: FeedbackChannel;
  visitDate: string | null;
  categoryHint: FeedbackCategory | null;
}

export interface Feedback {
  id: string;
  customerId: string;
  storeId: string;
  storeName: string;
  rating: number;
  comment?: string;
  channel: FeedbackChannel;
  visitDate?: string;
  category: FeedbackCategory;
  categorySource: 'Automatic' | 'Manual';
  sentiment: Sentiment;
  sentimentScore: number;
  createdAtUtc: string;
  updatedAtUtc?: string;
}

export interface FeedbackQuery {
  page: number;
  pageSize: number;
  storeId?: string | null;
  category?: FeedbackCategory | null;
  sentiment?: Sentiment | null;
  minRating?: number | null;
  maxRating?: number | null;
  fromUtc?: string | null;
  toUtc?: string | null;
  search?: string | null;
  sortBy?: 'createdAt' | 'rating';
  sortDirection?: 'asc' | 'desc';
}

export interface AnalyticsFilter {
  from?: string | null;
  to?: string | null;
  storeId?: string | null;
  granularity?: TrendGranularity;
}

export interface RatingCount {
  rating: number;
  count: number;
}

export interface KpiSummary {
  totalFeedback: number;
  averageRating: number;
  csatPercent: number;
  positivePercent: number;
  neutralPercent: number;
  negativePercent: number;
  ratingDistribution: RatingCount[];
}

export interface KpiChange {
  totalFeedbackChangePercent?: number | null;
  averageRatingChange?: number | null;
  csatChange?: number | null;
  negativePercentChange?: number | null;
}

export interface DashboardSummary {
  period: { from: string; to: string; days: number };
  current: KpiSummary;
  previous: KpiSummary;
  change: KpiChange;
}

export interface TrendPoint {
  periodStart: string;
  count: number;
  averageRating: number;
  csatPercent: number;
  positive: number;
  neutral: number;
  negative: number;
}

export interface CategoryBreakdown {
  category: string;
  count: number;
  percent: number;
  averageRating: number;
  negativePercent: number;
  changePercent?: number | null;
}

export interface StorePerformance {
  storeId: string;
  storeName: string;
  count: number;
  averageRating: number;
  csatPercent: number;
  negativePercent: number;
}

export interface RecentFeedback {
  feedbackId: string;
  storeId: string;
  storeName: string;
  rating: number;
  category: string;
  sentiment: Sentiment;
  commentExcerpt?: string;
  submittedAtUtc: string;
}

export interface Dashboard {
  summary: DashboardSummary;
  trend: TrendPoint[];
  categories: CategoryBreakdown[];
  stores: StorePerformance[];
  recentNegative: RecentFeedback[];
  generatedAtUtc: string;
}
