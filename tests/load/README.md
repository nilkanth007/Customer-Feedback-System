# Load testing (k6)

`load-test.js` simulates two groups of users calling the three services directly:

| Scenario | Users | What it does |
|---|---|---|
| `customers_submit_feedback` | `VUS` (ramp 15 s → hold `DURATION` → ramp down) | Submit feedback (validation, categorization, outbox write) |
| `managers_view_dashboard` | `VUS / 4` | Dashboard (cached aggregates) + negative-feedback list |

Thresholds (the run fails if any is missed): error rate < 1 %, overall p95 < 300 ms, submit p95 < 300 ms, dashboard p95 < 250 ms.

## Running

```bash
# 1. Start the system (start.bat, or ./scripts/run-local.sh)
# 2. Run (k6: https://grafana.com/docs/k6/latest/set-up/install-k6/ - install-tools.bat can install it)
k6 run tests/load/load-test.js
k6 run -e VUS=50 -e DURATION=2m tests/load/load-test.js
# Other ports: -e IDENTITY_URL=http://localhost:18101 -e FEEDBACK_URL=http://localhost:18102 -e ANALYTICS_URL=http://localhost:18103
```

The test signs in only twice (one customer, one manager), so the login rate limit of 10 per minute is not hit.

## Baseline result

Run on 2026-12-16 against a single-machine development setup (4 vCPU, services in Development mode with
Debug logging, SQL Server 2022, in-memory cache, message queue in SQL Server), `VUS=20`, `DURATION=45s`:

| Metric | Result | Threshold |
|---|---|---|
| Requests | 1,367 (0 failed) | error rate < 1 % |
| `http_req_duration` p95 | 19.9 ms | < 300 ms |
| `feedback_submit_duration` p95 | 18.0 ms | < 300 ms |
| `dashboard_duration` p95 | 37.7 ms | < 250 ms |

After the run, every submitted entry had gone through the outbox and the SQL Server message queue: 1,144 new
feedback rows, all 1,144 events aggregated by the Analytics service, 0 pending outbox messages, 0 messages waiting
in the queue and 0 dead-lettered.

These numbers are a baseline for spotting regressions, not a capacity guarantee; re-run on production-like
hardware with Production logging before sizing an environment.
