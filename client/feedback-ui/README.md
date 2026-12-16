# Customer Feedback - Angular client

Angular 22 (standalone components, signals, zoneless change detection) with Angular Material and Chart.js.

```bash
npm ci
npm start            # http://localhost:18200, /api is proxied to the gateway on :18100 (proxy.conf.mjs, GATEWAY_PORT)
npm run test:ci      # Vitest unit tests with coverage
npm run build:prod   # production bundle in dist/feedback-ui/browser
```

Structure:

- `src/app/core` - models, `AuthService` (session + token refresh), HTTP interceptors (auth, correlation id, error normalization), route guards (role-based), API clients
- `src/app/shared` - validators that mirror the server rules, accessible star-rating form control
- `src/app/features` - auth (login/register), feedback (submit/history), dashboard (manager landing page), manage (feedback list with re-categorization)
