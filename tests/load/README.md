# Load testing (k6)

`load-test.js` simulates two groups of users through the API gateway:

| Scenario | Users | What it does |
|---|---|---|
| `customers_submit_feedback` | `VUS` (ramp 15 s → hold `DURATION` → ramp down) | Submit feedback (validation, categorization, outbox write) |
| `managers_view_dashboard` | `VUS / 4` | Dashboard (Redis-cached aggregates) + negative-feedback list |

Thresholds (the run fails if any is missed): error rate < 1 %, overall p95 < 300 ms, submit p95 < 300 ms, dashboard p95 < 250 ms.

## Running

```bash
# 1. Raise the gateway's per-IP limit (all virtual users share one IP), e.g. in .env:
#    GATEWAY_RATE_LIMIT=100000      then: docker compose up -d gateway
# 2. Run (k6: https://grafana.com/docs/k6/latest/set-up/install-k6/)
k6 run tests/load/load-test.js
k6 run -e BASE_URL=http://localhost:18100 -e VUS=50 -e DURATION=2m tests/load/load-test.js
```

## Baseline result

Run on 2026-12-15 against a single-machine development stack (4 vCPU, services in Development mode with
Debug logging, SQL Server 2022 in Docker, Redis 7, RabbitMQ), `VUS=20`, `DURATION=45s`:

| Metric | Result | Threshold |
|---|---|---|
| Requests | 1,378 (0 failed) | error rate < 1 % |
| `http_req_duration` p95 | 17.2 ms | < 300 ms |
| `feedback_submit_duration` p95 | 14.3 ms | < 300 ms |
| `dashboard_duration` p95 | 34.4 ms | < 250 ms |

After the run, every submitted entry had been propagated through the outbox and RabbitMQ: 1,347 feedback rows,
1,347 events aggregated by the Analytics service, 0 pending outbox messages and 0 dead-lettered messages.

These numbers are a baseline for spotting regressions, not a capacity guarantee; re-run on production-like
hardware with Production logging before sizing an environment.
