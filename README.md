# Customer Feedback System

> **User story:** As a store manager, I want to collect and analyze customer feedback to improve store operations and customer satisfaction.

Customers self-register and submit feedback about a store visit. Each entry is **categorized** (product quality, staff, cleanliness, pricing, checkout/wait time, availability) and given a **sentiment** score automatically. Store managers land on a **dashboard** that shows satisfaction KPIs and trends, a category breakdown, a store ranking and recent negative feedback, and they can review and re-categorize every entry.

| Layer | Technology |
|---|---|
| Backend | .NET 10 (LTS), C#, ASP.NET Core, Entity Framework Core 10, FluentValidation, Serilog |
| Messaging | RabbitMQ (topic exchange, transactional outbox, dead-letter queue) |
| Caching | Redis (cache-aside, region invalidation) |
| Database | Microsoft SQL Server 2022 (one database per service) |
| Gateway | YARP reverse proxy (JWT check, rate limiting, CORS) |
| Frontend | Angular 22, Angular Material, Chart.js |
| Quality | xUnit, Moq, Vitest, coverlet, SonarAnalyzer + SonarQube, k6 |

> **Documents (Word, in `docs/`):**
> * [Run Guide](docs/Run-Guide.docx) - install, start, use, test and troubleshoot, step by step with screenshots
> * [KT and Demo Guide](docs/KT-and-Demo-Guide.docx) - every concept explained in plain language, each user journey step by step, a timed demo script and likely questions
> * [Architecture Document](docs/Architecture.docx) - components, data model, flows, messaging, caching, security, deployment and decisions
> * [Implementation Plan](docs/Customer-Feedback-System-Plan.docx) - scope, phases and how each technical expectation is met

> .NET 8 reached end of support in November 2026, so the solution targets **.NET 10 LTS**, which satisfies the ".NET Core 6+" requirement.

---

## Contents

1. [Architecture](#architecture)
2. [Run it locally](#run-it-locally)
3. [Using the application](#using-the-application)
4. [API overview](#api-overview)
5. [How each technical requirement is met](#how-each-technical-requirement-is-met)
6. [Configuration and secrets](#configuration-and-secrets)
7. [Testing, coverage and load testing](#testing-coverage-and-load-testing)
8. [Code quality and SonarQube](#code-quality-and-sonarqube)
9. [Project structure](#project-structure)
10. [Design decisions and trade-offs](#design-decisions-and-trade-offs)

---

## Architecture

```mermaid
flowchart LR
    UI["Angular SPA<br/>(nginx :18080 / ng serve :18200)"] -->|HTTPS + JWT| GW["API Gateway (YARP)<br/>:18100<br/>JWT · rate limit · CORS"]
    GW -->|REST| ID["Identity API<br/>register · login · refresh · roles"]
    GW -->|REST| FB["Feedback API<br/>submit · list · categorize"]
    GW -->|REST| AN["Analytics API<br/>KPIs · trends · breakdowns"]
    ID --- IDDB[("SQL Server<br/>CFS_Identity")]
    FB --- FBDB[("SQL Server<br/>CFS_Feedback<br/>+ outbox")]
    AN --- ANDB[("SQL Server<br/>CFS_Analytics<br/>(pre-aggregated)")]
    FB -->|"publish feedback.*<br/>(outbox)"| MQ{{"RabbitMQ<br/>cfs.events"}}
    MQ -->|"consume<br/>(idempotent)"| AN
    ID -.-> R[("Redis")]
    FB -.->|stores, keyword rules| R
    AN -.->|dashboard results| R
    ID & FB & AN & GW -.->|structured logs| SEQ["Seq"]
```

* **Independent, loosely coupled services.** Each service owns its database and can be deployed on its own. Services never read each other's tables.
* **Synchronous REST** from the SPA through the gateway; **asynchronous messaging** between services:
  1. When feedback is submitted, the Feedback service writes the entry **and** a `FeedbackSubmittedEvent` to its outbox table **in one transaction**.
  2. A background dispatcher publishes outbox rows to RabbitMQ with publisher confirms. Messages are published as *mandatory*, so if no consumer queue exists yet (for example Analytics has not started) the broker returns them and the outbox retries with exponential back-off instead of the event being dropped.
  3. The Analytics service consumes the events in order from a durable queue. A `ProcessedEvents` table makes handling idempotent; failures are retried with back-off and then dead-lettered to `analytics.feedback-events.dlq`.
  4. The consumer updates small **pre-aggregated tables** (per store per day, per category per day), so dashboard queries never scan raw feedback. It then invalidates the Redis cache region.
* Manager re-categorization publishes `FeedbackRecategorizedEvent`, which moves counts between category aggregates.

Each service follows **Clean Architecture**: `Domain` (entities, invariants) → `Application` (use cases, DTOs, validators, ports) → `Infrastructure` (EF Core, repositories, messaging adapters) → `Api` (controllers, composition root). Cross-cutting concerns live once in `src/BuildingBlocks`.

---

## Run it locally

### Windows quick start (double-click)

| File | What it does |
|---|---|
| `install-tools.bat` | Installs whatever is missing with winget: Git, .NET 10 SDK, Node.js LTS, Docker Desktop and, optionally, k6. Then restores the .NET tools and packages, installs the Angular packages and creates `.env`. Run it again after a first-time install if it asks you to reopen the window. |
| `start.bat` | Starts everything in Docker, waits until it is ready and opens http://localhost:18080. Add `--rebuild` to force fresh images. |
| `start-dev.bat` | Development mode: infrastructure in Docker, the .NET services and the Angular dev server on your machine, opening http://localhost:18200. Ctrl+C stops the services. |
| `stop.bat` | Stops the Docker containers and keeps the data. `stop.bat --clean` also deletes the databases, queues and logs. |
| `run-tests.bat` | Runs all .NET and Angular tests with coverage; the backend report is in `coverage\index.html`. |

**Ports.** Every port on your computer is set in `.env` and they are deliberately non-default, so they don't clash with a local SQL Server, Redis, RabbitMQ, IIS or Angular install:

| Setting in `.env` | Default | Used for |
|---|---|---|
| `WEB_PORT` | 18080 | Web app in Docker (`start.bat`) |
| `DEV_WEB_PORT` | 18200 | Web app in development mode (`start-dev.bat`) |
| `GATEWAY_PORT` | 18100 | API gateway |
| `IDENTITY_PORT`, `FEEDBACK_PORT`, `ANALYTICS_PORT` | 18101, 18102, 18103 | Services in development mode |
| `SQL_PORT` | 18433 | SQL Server |
| `REDIS_PORT` | 18379 | Redis |
| `RABBITMQ_PORT`, `RABBITMQ_UI_PORT` | 18672, 18673 | RabbitMQ and its management page |
| `SEQ_PORT` | 18341 | Seq log viewer |
| `SONAR_PORT` | 18900 | SonarQube (optional) |

If a port is taken, change it in `.env` and run the script again. Inside Docker the containers still talk to each other on their standard ports.

Docker Desktop must be running ("Engine running") before `start.bat` or `start-dev.bat`. A first-time Docker Desktop install may ask you to sign out or restart Windows.

The options below do the same steps by hand, and also work on macOS and Linux.

**Prerequisites:** Docker Desktop. For option B you also need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js 24 LTS or 22.22+](https://nodejs.org).

### Option A: everything in Docker (one command)

```bash
cp .env.example .env          # Windows PowerShell: Copy-Item .env.example .env
docker compose up --build
```

| What | URL |
|---|---|
| Web app | http://localhost:18080 |
| API gateway | http://localhost:18100 |
| Seq (logs) | http://localhost:18341 |
| RabbitMQ management | http://localhost:18673 (user/password from `.env`) |

The first start takes a few minutes: it builds the images, waits for SQL Server, applies EF Core migrations, and seeds stores, keyword rules, two staff accounts and 200 demo feedback entries.

### Option B: services on your machine, infrastructure in Docker (best for development)

```bash
./scripts/run-local.sh        # Windows: ./scripts/run-local.ps1
```

This starts SQL Server, Redis, RabbitMQ and Seq in Docker, then runs the four .NET hosts with `dotnet run` and the Angular dev server (`ng serve`, which proxies `/api` to the gateway).

| What | URL |
|---|---|
| Web app | http://localhost:18200 |
| Gateway | http://localhost:18100 |
| Swagger UI | http://localhost:18101/swagger (identity), http://localhost:18102/swagger (feedback), http://localhost:18103/swagger (analytics) |

You can also start the pieces by hand: `docker compose up -d sqlserver redis rabbitmq seq`, then `dotnet run --project src/Services/Identity/Identity.Api` (and the Feedback API, Analytics API and `src/Gateway/ApiGateway`), then `npm start` in `client/feedback-ui`.

### Option C: no Docker at all

Use SQL Server LocalDB/Express plus a local Redis and RabbitMQ, and point the `ConnectionStrings`, `Redis` and `RabbitMq` sections of `appsettings.Development.json` (or user-secrets) at them. `Redis:Enabled=false` falls back to an in-memory cache. `RabbitMq:Enabled=false` turns messaging off, so the dashboard will not update.

---

## Using the application

| Role | Demo login | What they can do |
|---|---|---|
| Customer | register yourself, or `customer@cfs.local` / `Customer@12345` (Development only) | Submit feedback, see their own history |
| Store manager | `manager@cfs.local` / `Manager@12345` | Dashboard, all feedback, re-categorize |
| Admin | `admin@cfs.local` / `Admin@12345` | Everything managers can do, plus user/role management through the API |

Self-registration always creates a **Customer**. Staff roles are granted by an admin (`PUT /api/users/{id}/role`). In Docker, the staff accounts come from `.env`; change those passwords.

---

## API overview

All endpoints go through the gateway (`http://localhost:18100`). Errors use RFC 7807 `application/problem+json` with `errorCode`, `traceId`, `correlationId` and, for validation, a per-field `errors` object.

| Method & path | Who | Purpose |
|---|---|---|
| `POST /api/auth/register` | anonymous | Self-registration (rate limited) |
| `POST /api/auth/login` | anonymous | Returns access token (15 min) + refresh token (7 days) |
| `POST /api/auth/refresh` | anonymous | Rotates the refresh token; reusing an old one revokes all sessions |
| `POST /api/auth/logout` | signed in | Revokes the refresh token |
| `GET /api/users/me` | signed in | Current profile |
| `GET /api/users`, `GET /api/users/{id}`, `PUT /api/users/{id}/role`, `PUT /api/users/{id}/status` | Admin | User administration |
| `POST /api/feedback` | Customer | Submit feedback (auto category + sentiment) |
| `GET /api/feedback/mine` | signed in | Own feedback, paged |
| `GET /api/feedback/{id}` | owner / staff | One entry |
| `GET /api/feedback?storeId&category&sentiment&minRating&maxRating&fromUtc&toUtc&search&sortBy&page&pageSize` | Manager, Admin | Search all feedback |
| `PATCH /api/feedback/{id}/category` | Manager, Admin | Override the category |
| `GET /api/stores`, `GET /api/lookups` | signed in / anonymous | Reference data |
| `GET /api/analytics/dashboard?from&to&storeId&granularity` | Manager, Admin | Everything for the landing page in one call |
| `GET /api/analytics/summary`, `/trends`, `/categories`, `/stores`, `/recent-negative` | Manager, Admin | Individual reports |
| `GET /health/live`, `GET /health/ready` | anonymous | Liveness / readiness (DB, Redis, RabbitMQ, downstreams) |

---

## How each technical requirement is met

### Microservices
Three services plus a gateway, with a database per service. Synchronous REST goes through YARP. Asynchronous events go over RabbitMQ using a **transactional outbox**, **ordered single-queue consumption**, **idempotent consumers**, in-process retry and a **dead-letter queue**. See `src/BuildingBlocks/BuildingBlocks.Common/Messaging`, `src/Services/Feedback/Feedback.Infrastructure/Outbox` and `src/Services/Analytics/Analytics.Application/Consumers`.

### Logging
* **Serilog** structured logging, configured per environment from `appsettings*.json`:
  * Production: compact JSON to stdout (Seq is added in Docker).
  * Development: readable console output, rolling JSON files and Seq.
* Every entry is enriched with `Service`, `CorrelationId`, `UserId`, `MachineName`, `EnvironmentName` and exception details.
* `CorrelationIdMiddleware` accepts or creates an `X-Correlation-ID`. The gateway forwards it and the outbox carries it into RabbitMQ messages, so a request can be followed across services. The Angular client sends one with every call.
* Log levels:

  | Level | Used for |
  |---|---|
  | Debug | Cache hits and misses, SQL in Development |
  | Information | Business events and request summaries |
  | Warning | Validation failures, failed logins, lockouts, retries |
  | Error | Unhandled exceptions, dead-lettered messages |

  Health probes log at Verbose.
* `SensitiveDataDestructuringPolicy` masks passwords, tokens and emails in destructured objects. Emails are never logged in full (`jo***@example.com`).

### Performance
* **Indexing** (see the EF configurations and migrations):
  * Covering and filtered indexes on feedback for store/date, category/date and customer/date lookups.
  * A filtered index on pending outbox rows.
  * Unique indexes for email hash, refresh token hash, store code and aggregate keys.
* **Queries**: `AsNoTracking` reads, projections straight to DTOs (no `SELECT *`, no N+1), `GROUP BY` in SQL for category totals, server-side paging with capped page sizes.
* **Pre-aggregation**: reporting tables are updated incrementally by events, so dashboard cost does not grow with the amount of feedback.
* **Redis**:
  * Dashboard results, the store list and keyword rules use a cache-aside pattern.
  * A *region version* key lets one event invalidate every cached report.
  * If Redis is down, requests fall back to the database instead of failing.
* **Load test**: k6 with p95 thresholds. Results are in [tests/load/README.md](tests/load/README.md) (p95 17 ms, 0 errors at 20 concurrent customers + 5 managers on a single 4-vCPU development machine).

### Data validation and sanitization
* **Server**: FluentValidation validators for every request DTO, run automatically by a global action filter. They cover lengths, ranges, enums, email format, the strong-password policy, date windows, filter consistency and a "comment required for ratings ≤ 2" rule. Domain entities also guard their own invariants (422 on violation). `[JsonRequired]` prevents under-posting of value types.
* **Sanitization**: free text goes through `HtmlInputSanitizer`, which strips tags, script content, angle brackets and control characters and normalizes whitespace before it is stored. EF Core parameterizes every query. Request bodies are capped at 1 MB.
* **Client**: Angular reactive-form validators mirror the server rules (`src/app/shared/validators.ts`). Server field errors are mapped back onto the form controls.

### Exception handling
* Specific exception types map to specific status codes:

  | Exception | Status |
  |---|---|
  | `NotFoundException` | 404 |
  | `ConflictException` | 409 |
  | `UnauthorizedException` | 401 |
  | `ForbiddenException` | 403 |
  | `RequestValidationException` | 400 |
  | `DomainException` | 422 |
  | `TooManyRequestsException` | 429 |

* A global `IExceptionHandler` converts every exception into a standardized ProblemDetails response with a stable `errorCode`. Stack traces are hidden outside Development, and a client disconnect is logged as 499, not as an error.
* Model-binding and rate-limit errors use the same format. EF concurrency conflicts become 409 `CONCURRENCY_CONFLICT`.
* Angular's error interceptor turns responses into `ApiError` and shows a notification (with the correlation reference) for network, 5xx, 403 and 429 errors.

### Unit testing
* **Backend**: 265 automated tests in xUnit, with Moq for mocks, EF Core InMemory for repositories and `WebApplicationFactory` for API integration tests.
  * **96.5% line and 85.5% branch coverage** (generated EF migrations and composition roots excluded).
  * RabbitMQ publish/consume/retry/DLQ tests run against a real broker when `CFS_TEST_RABBITMQ` is set (CI sets it).
* **Frontend**: 29 Vitest tests covering the auth service, interceptors (token refresh), guards, validators, the star-rating control, the feedback form and KPI logic.

### Security
* **JWT** (HS256) access tokens valid for 15 minutes, with rotating refresh tokens. Only SHA-256 hashes of refresh tokens are stored, and reuse detection revokes every session for that user.
* **Role-based access control** with roles Customer, StoreManager and Admin, enforced by named policies in every service, at the gateway (authenticated routes) and by Angular route guards.
* **Passwords**: PBKDF2 hashing (ASP.NET Core Identity hasher). Accounts lock for 15 minutes after 5 failed logins. Unknown emails take the same time as known ones, so response timing doesn't reveal which emails exist.
* **Rate limiting**:
  * Gateway: a global per-IP limit, plus a strict limit on `/api/auth`.
  * Identity service: its own limit as a second layer.
* **Personal data encrypted at rest**: email and full name are encrypted with ASP.NET Core Data Protection (AES-256 + HMAC), with the key ring stored in the database. Lookups use a keyed HMAC-SHA256 email hash.
* **Headers and CORS**: security headers (CSP, `X-Frame-Options`, `nosniff`, `Referrer-Policy`) on the APIs and nginx, a CORS allow-list and no `Server` header.
* **Containers**: services run as a non-root user and infrastructure ports are bound to `127.0.0.1`.

### Code quality
* **Build settings**: `TreatWarningsAsErrors`, nullable reference types, `AnalysisLevel=latest-recommended`, **SonarAnalyzer.CSharp** in every production project, and a shared `.editorconfig` with naming and style rules. Central package management (`Directory.Packages.props`) also pins vulnerable transitive packages.
* **Patterns**:

  | Pattern | Where |
  |---|---|
  | Clean Architecture layers | Every service |
  | Repository + Unit of Work | Persistence |
  | Strategy | `IFeedbackCategorizer`, `ISentimentAnalyzer` |
  | Transactional Outbox | Feedback → Analytics events |
  | Cache-aside | Redis caching |
  | Options pattern with startup validation | Configuration |
  | Factory methods enforcing invariants | Domain entities |
  | Decorator-style cross-cutting filters | Validation, exception handling |

### Configuration
* Layering: `appsettings.json` → `appsettings.{Environment}.json` → user-secrets → **environment variables** (`.env` / docker-compose). Sections are bound to strongly typed options classes; the security- and connectivity-related ones (JWT, encryption, Redis, RabbitMQ, outbox, account lockout) are validated with `ValidateOnStart`, so a misconfigured service fails fast.
* Database-stored configuration: **keyword categorization rules** live in the `CategoryKeywordRules` table (cached in Redis), so categorization can be tuned without a redeploy.
* Angular uses `environment.ts` / `environment.development.ts` and `proxy.conf.json`.
* **Encrypted values**: see the next section.

---

## Configuration and secrets

No real secret belongs in source control. The Development values in `appsettings.Development.json` and `.env.example` are clearly marked as dev-only.

**Encrypting sensitive configuration values.** Any configuration value (JSON, environment variable, user-secret) can be stored as `ENC(...)`. It is AES-256-GCM encrypted and decrypted at startup with a master key held only in the `CFS_CONFIG_KEY` environment variable.

```bash
dotnet run --project tools/ConfigEncryptor -- genkey                       # -> base64 master key
export CFS_CONFIG_KEY=<that key>
dotnet run --project tools/ConfigEncryptor -- encrypt "Server=...;Password=..."
# -> ENC(3q2+7w...)   put this in appsettings.Production.json or an env var, e.g.
#    ConnectionStrings__FeedbackDb=ENC(3q2+7w...)
```

Tampered values or a wrong key stop the service at startup. Other options:
* `dotnet user-secrets set "Jwt:SigningKey" "<value>" --project src/Services/Identity/Identity.Api` for local development.
* A vault (Azure Key Vault or similar) feeding environment variables in production.

**Production checklist**
* Generate new `JWT_SIGNING_KEY` and `EMAIL_HASH_KEY` values. Never reuse the dev ones, and never change `EMAIL_HASH_KEY` once users exist.
* Use a SQL login with least privilege instead of `sa`.
* Enable TLS between services and on the broker.
* Set a Redis password.
* Protect the Data Protection key ring with a certificate or a cloud KMS.

---

## Testing, coverage and load testing

```bash
dotnet test CustomerFeedbackSystem.sln                  # all backend tests
./scripts/test-with-coverage.sh                          # + HTML coverage report in ./coverage
CFS_TEST_RABBITMQ=localhost:18672:cfs:Dev_Rabbit!2026 dotnet test   # include real-broker tests

cd client/feedback-ui && npm run test:ci                 # Angular unit tests + coverage

k6 run tests/load/load-test.js                           # load test (see tests/load/README.md)
```

| Test project | Scope |
|---|---|
| `BuildingBlocks.UnitTests` | Config encryption, sanitizer, Redis cache service, exception mapping, middleware, validation filter, RabbitMQ (real broker) |
| `Identity.UnitTests` | Auth flows (lockout, refresh rotation, reuse detection), user admin, validators, JWT, hashing, field encryption, repositories, seeding |
| `Feedback.UnitTests` | Categorizer, sentiment analyzer, domain rules, service logic, outbox dispatcher, repository filters, seeding, validators |
| `Analytics.UnitTests` | KPI math, trend bucketing, consumers (idempotency, re-categorization), query service + cache invalidation |
| `*.IntegrationTests` | Real HTTP pipeline per service: auth/roles (401/403), validation (400 ProblemDetails), rate limiting (429), happy paths |

---

## Code quality and SonarQube

* Analyzers run on every build, and warnings fail the build.
* Local SonarQube:
  ```bash
  docker compose --profile quality up -d sonarqube        # http://localhost:18900 (admin/admin on first login)
  SONAR_TOKEN=<token> ./scripts/sonar-scan.sh             # analysis + coverage upload
  ```
* CI (`.github/workflows/ci.yml`):
  1. Builds and tests the backend with coverage and enforces an **80% line-coverage gate**.
  2. Runs the Angular tests and production build.
  3. Builds all Docker images.
  4. Runs SonarQube/SonarCloud analysis when a `SONAR_TOKEN` secret is configured.

---

## Project structure

```
├── src
│   ├── BuildingBlocks
│   │   ├── BuildingBlocks.Domain        Entity base, DomainException
│   │   ├── BuildingBlocks.Contracts     Integration events shared over RabbitMQ
│   │   └── BuildingBlocks.Common        Logging, errors, JWT/RBAC, Redis cache, RabbitMQ, validation, sanitization, config encryption
│   ├── Gateway/ApiGateway               YARP reverse proxy
│   └── Services
│       ├── Identity/{Domain,Application,Infrastructure,Api}
│       ├── Feedback/{Domain,Application,Infrastructure,Api}
│       └── Analytics/{Domain,Application,Infrastructure,Api}
├── client/feedback-ui                   Angular 22 SPA (+ nginx Dockerfile)
├── tests                                xUnit unit + integration tests, k6 load test
├── tools/ConfigEncryptor                CLI for ENC(...) configuration values
├── deploy/docker/service.Dockerfile     Shared multi-stage image for the .NET hosts
├── scripts                              run-local, coverage, SonarQube helpers
└── docker-compose.yml                   Full local environment
```

---

## Design decisions and trade-offs

* **No MediatR / MassTransit.** Both moved to commercial licenses in 2025-2026. Use cases are plain application services (still CQRS-style: commands and queries are separate methods with separate DTOs). Messaging uses `RabbitMQ.Client` with a small, well-tested outbox and consumer instead of a framework.
* **Rule-based categorization and lexicon sentiment.** They are deterministic, explainable and configurable from the database. Both sit behind strategy interfaces (`IFeedbackCategorizer`, `ISentimentAnalyzer`), so an ML or LLM classifier can replace them without touching callers. Managers can override any category; the override is published as an event and the reports follow.
* **Analytics reads only its own pre-aggregated data.** It stays fast and keeps working when the Feedback service is down. The cost is eventual consistency: the dashboard updates a second or two after a submission.
* **Dates are aggregated by UTC day.** Per-store time zones would be the next step for multi-region chains.
* **Tokens live in sessionStorage** for simplicity. HttpOnly cookies with a BFF would remove XSS token theft entirely. The strict CSP, output encoding and input sanitization mitigate it in this design.
* **Single outbox dispatcher per Feedback instance.** Running several instances would need row locking (`UPDLOCK, READPAST`) or a leader election.
