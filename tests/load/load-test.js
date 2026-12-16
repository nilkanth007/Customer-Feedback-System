// k6 load test for the Customer Feedback System. Calls the three microservices directly
// (start them first with start.bat).
//
//   k6 run tests/load/load-test.js
//   k6 run -e VUS=50 -e DURATION=2m tests/load/load-test.js
//   k6 run -e IDENTITY_URL=http://localhost:18101 -e FEEDBACK_URL=http://localhost:18102 -e ANALYTICS_URL=http://localhost:18103 tests/load/load-test.js
import http from 'k6/http';
import { check, group, sleep } from 'k6';
import { Trend } from 'k6/metrics';

const IDENTITY_URL = __ENV.IDENTITY_URL || 'http://localhost:18101';
const FEEDBACK_URL = __ENV.FEEDBACK_URL || 'http://localhost:18102';
const ANALYTICS_URL = __ENV.ANALYTICS_URL || 'http://localhost:18103';
const VUS = Number(__ENV.VUS || 20);
const DURATION = __ENV.DURATION || '1m';
const MANAGER_EMAIL = __ENV.MANAGER_EMAIL || 'manager@cfs.local';
const MANAGER_PASSWORD = __ENV.MANAGER_PASSWORD || 'Manager@12345';

const submitDuration = new Trend('feedback_submit_duration', true);
const dashboardDuration = new Trend('dashboard_duration', true);

export const options = {
  scenarios: {
    customers_submit_feedback: {
      executor: 'ramping-vus',
      exec: 'submitFeedback',
      startVUs: 0,
      stages: [
        { duration: '15s', target: VUS },
        { duration: DURATION, target: VUS },
        { duration: '10s', target: 0 },
      ],
    },
    managers_view_dashboard: {
      executor: 'constant-vus',
      exec: 'viewDashboard',
      vus: Math.max(1, Math.round(VUS / 4)),
      duration: DURATION,
      startTime: '15s',
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<300'],
    feedback_submit_duration: ['p(95)<300'],
    dashboard_duration: ['p(95)<250'],
  },
};

const json = (token) => ({ headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) } });

export function setup() {
  const email = `load.${Date.now()}@example.com`;
  const register = http.post(`${IDENTITY_URL}/api/auth/register`, JSON.stringify({
    fullName: 'Load Tester', email, password: 'Load@12345', confirmPassword: 'Load@12345',
  }), json());
  check(register, { 'customer registered': (r) => r.status === 201 });

  const manager = http.post(`${IDENTITY_URL}/api/auth/login`, JSON.stringify({ email: MANAGER_EMAIL, password: MANAGER_PASSWORD }), json());
  check(manager, { 'manager logged in': (r) => r.status === 200 });

  const customerToken = register.json('accessToken');
  const stores = http.get(`${FEEDBACK_URL}/api/stores`, json(customerToken)).json().map((s) => s.id);
  return { customerToken, managerToken: manager.json('accessToken'), stores };
}

const comments = [
  'Staff were friendly and helpful.',
  'The checkout queue was very long today.',
  'Fresh vegetables and great prices.',
  'Floor near the dairy section was dirty.',
  'Could not find my favourite brand, out of stock again.',
];

export function submitFeedback(data) {
  group('submit feedback', () => {
    const rating = 1 + Math.floor(Math.random() * 5);
    const response = http.post(`${FEEDBACK_URL}/api/feedback`, JSON.stringify({
      storeId: data.stores[Math.floor(Math.random() * data.stores.length)],
      rating,
      comment: comments[Math.floor(Math.random() * comments.length)],
      channel: 'InStore',
    }), json(data.customerToken));
    submitDuration.add(response.timings.duration);
    check(response, { 'feedback created': (r) => r.status === 201 });
  });
  sleep(1);
}

export function viewDashboard(data) {
  group('manager dashboard', () => {
    const response = http.get(`${ANALYTICS_URL}/api/analytics/dashboard?granularity=Daily`, json(data.managerToken));
    dashboardDuration.add(response.timings.duration);
    check(response, { 'dashboard ok': (r) => r.status === 200 });
    const list = http.get(`${FEEDBACK_URL}/api/feedback?pageSize=20&sentiment=Negative`, json(data.managerToken));
    check(list, { 'list ok': (r) => r.status === 200 });
  });
  sleep(2);
}
