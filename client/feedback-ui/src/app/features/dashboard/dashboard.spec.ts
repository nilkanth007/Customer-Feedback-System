import { describeDelta } from './dashboard';

describe('describeDelta', () => {
  it('marks increases as good when higher is better', () => {
    expect(describeDelta(5.5, '%', true)).toEqual({ delta: '+5.5%', trend: 'good', arrow: '▲' });
  });

  it('marks increases as bad when lower is better', () => {
    expect(describeDelta(3, ' pts', false)).toEqual({ delta: '+3 pts', trend: 'bad', arrow: '▲' });
  });

  it('handles decreases, no change and missing baselines', () => {
    expect(describeDelta(-0.4, '', true)).toEqual({ delta: '−0.4', trend: 'bad', arrow: '▼' });
    expect(describeDelta(0, '%', true).trend).toBe('flat');
    expect(describeDelta(null, '%', true).delta).toBeNull();
  });
});
