import { Sentiment } from '../../core/models';

const LABELS: Record<string, string> = {
  ProductQuality: 'Product quality',
  StaffBehaviour: 'Staff behaviour',
  Cleanliness: 'Cleanliness',
  Pricing: 'Pricing',
  CheckoutWaitTime: 'Checkout / wait time',
  ProductAvailability: 'Product availability',
  Other: 'Other',
  InStore: 'In store',
  Online: 'Online',
  MobileApp: 'Mobile app',
  Phone: 'Phone',
};

export function label(value: string | null | undefined): string {
  return value ? (LABELS[value] ?? value) : '';
}

/** Sentiment shown as text + symbol so it never relies on color alone. */
export function sentimentBadge(sentiment: Sentiment): { symbol: string; text: string; css: string } {
  switch (sentiment) {
    case 'Positive':
      return { symbol: '▲', text: 'Positive', css: 'positive' };
    case 'Negative':
      return { symbol: '▼', text: 'Negative', css: 'negative' };
    default:
      return { symbol: '●', text: 'Neutral', css: 'neutral' };
  }
}
