# Customer Feedback System

> **User story:** As a store manager, I want to collect and analyze customer feedback to improve store operations and customer satisfaction.

Customers self-register and submit feedback about a store visit. Each entry is **categorized** (product quality, staff, cleanliness, pricing, checkout/wait time, availability) and given a **sentiment** score automatically. Store managers land on a **dashboard** that shows satisfaction KPIs and trends, a category breakdown, a store ranking and recent negative feedback, and they can review and re-categorize every entry.

| Layer | Technology |
|---|---|
| Backend | .NET 10 (LTS), C#, ASP.NET Core, Entity Framework Core 10, FluentValidation, Serilog |
| Database | Microsoft SQL Server (Express, Developer or LocalDB): one database per service |
| Messaging | A message queue stored in SQL Server (transactional outbox, retries, dead-lettering) |
| API gateway | YARP reverse proxy: one entry point, JWT check, rate limiting, CORS |
| Caching | Redis 7 in Docker (the only thing that runs in Docker) with an in-memory fallback; cache-aside, region invalidation |
| Reporting API | Read-only GraphQL endpoint on the gateway (HotChocolate) for other systems |
| Frontend | Angular 22, Angular Material, Chart.js |
| Quality | xUnit, Moq, Vitest, coverlet, SonarAnalyzer + SonarQube, k6 |

**What you need on your PC:** .NET 10 SDK, Node.js, SQL Server Express and Docker Desktop (only for Redis). `install-tools.bat` installs them all. Without Docker the system still runs, with an in-memory cache instead of Redis.

> **Documents (in `docs/`, as Word files and as web pages - double-click `docs/index.html` to browse them offline):**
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
5. [GraphQL API for other systems](#graphql-api-for-other-systems)
6. [How each technical requirement is met](#how-each-technical-requirement-is-met)
7. [Configuration and secrets](#configuration-and-secrets)
8. [Testing, coverage and load testing](#testing-coverage-and-load-testing)
9. [Code quality and SonarQube](#code-quality-and-sonarqube)
10. [Project structure](#project-structure)
11. [Design decisions and trade-offs](#design-decisions-and-trade-offs)

---

## Architecture

```mermaid
flowchart LR
    UI["Angular website<br/>localhost:18080"] -->|"/api/..."| GW["API gateway :18100<br/>JWT check · rate limiting · routing"]
    GW -->|"/api/auth, /api/users"| ID["Identity API :18101<br/>register · login · refresh · roles"]
    GW -->|"/api/feedback, /api/stores"| FB["Feedback API :18102<br/>submit · list · categorize"]
    GW -->|"/api/analytics"| AN["Analytics API :18103<br/>KPIs · trends · breakdowns"]
    ID --- IDDB[("CFS_Identity")]
    FB --- FBDB[("CFS_Feedback<br/>+ outbox")]
    AN --- ANDB[("CFS_Analytics<br/>(pre-aggregated)")]
    FB -->|"publish feedback.*<br/>(from the outbox)"| MQ[("CFS_Messaging<br/>message queue")]
    MQ -->|"receive<br/>(idempotent)"| AN
    ID & FB & AN -.->|cache| RD[("Redis in Docker<br/>:18379")]
```

All four databases live in one SQL Server instance on your PC. The services share one Redis cache (a Docker container) and write structured logs to the console and to `logs/` files.

* **Independent, loosely coupled services.** Each service owns its database and can be deployed on its own. Services never read each other's tables.
* **Synchronous REST** from the website through the **API gateway** to each service. The Angular dev server forwards every `/api/...` call to the gateway (`client/feedback-ui/proxy.conf.mjs`), so the browser only ever talks to one address. The gateway (YARP, `src/Gateway/ApiGateway`):
  * rejects calls without a valid login token before they reach a service (sign-in and lookups are open);
  * limits each client to **300 calls a minute**, and **20 a minute** on the sign-in routes (429 Too Many Requests with the standard error body);
  * sends each path to the service that owns it and reports ready only when all three services answer.
  Each service still checks the token and role itself (defence in depth).
* **Asynchronous messaging** between services, through a queue stored in SQL Server (`CFS_Messaging`):
  1. When feedback is submitted, the Feedback service writes the entry **and** a `FeedbackSubmittedEvent` to its outbox table **in one transaction**.
  2. A background dispatcher copies outbox rows into the queue table `messaging.Messages`, one row per subscribed queue (like RabbitMQ bindings). If nobody has subscribed yet (for example Analytics has never started), the publish fails and the outbox retries with exponential back-off, so the event is never dropped.
  3. The Analytics service polls its queue every second. It leases one message at a time (`UPDLOCK, READPAST`), so two copies of the service never process the same message. A `ProcessedEvents` table makes handling idempotent. A failed message is retried with growing delays and, after 5 attempts, kept as *dead-lettered* for a person to inspect.
  4. The consumer updates small **pre-aggregated tables** (per store per day, per category per day), so dashboard queries never scan raw feedback. It then invalidates the dashboard cache.
* If Analytics is stopped, new events simply wait in the queue and are delivered when it starts again.
* Manager re-categorization publishes `FeedbackRecategorizedEvent`, which moves counts between category aggregates.

Each service follows **Clean Architecture**: `Domain` (entities, invariants) → `Application` (use cases, DTOs, validators, ports) → `Infrastructure` (EF Core, repositories, messaging adapters) → `Api` (controllers, composition root). Cross-cutting concerns live once in `src/BuildingBlocks`.

---

## Run it locally

### Windows (double-click)

| File | What it does |
|---|---|
| `install-tools.bat` | Run once. Installs whatever is missing with winget: Git, .NET 10 SDK, Node.js LTS, **SQL Server 2022 Express** and, optionally, k6. Then restores the .NET packages and installs the Angular packages. If it asks you to reopen the window, run it again. |
| `start.bat` | Checks that SQL Server is reachable, builds the solution, starts Redis in Docker (starting Docker Desktop if needed), the three services and the gateway, waits until they are ready and opens http://localhost:18080. The first start creates the databases and 200 demo feedback entries. **Ctrl+C stops everything.** It configures nothing itself: ports and connection strings come from each service's own config files (below). |
| `stop.bat` | Only needed if the `start.bat` window was closed without Ctrl+C: stops any services still running. `stop.bat --reset` also deletes the four `CFS_` databases named in the services' config, so the next start begins with fresh demo data. |
| `queue-status.bat` | Shows what is waiting in the message queue (normally nothing) and any dead-lettered messages. Handy for the resilience demo. |
| `run-tests.bat` | Runs all .NET and Angular tests with coverage. The backend report is in `coverage\index.html`. |

**Where the settings live.** Each microservice's own config files are the only source; `start.bat`, the website and the helper scripts read them from there:

| Setting | File | Default |
|---|---|---|
| Database connection | `src\Services\<Service>\<Service>.Api\appsettings.Development.json` → `ConnectionStrings` (Identity: `IdentityDb`, Feedback: `FeedbackDb`, Analytics: `AnalyticsDb`) | `Server=localhost\SQLEXPRESS;...;Trusted_Connection=True` (your Windows login) |
| Message queue connection | `Feedback.Api` and `Analytics.Api` `appsettings.Development.json` → `Messaging:ConnectionString` (keep both the same) | database `CFS_Messaging` on the same server |
| Service port | `src\Services\<Service>\<Service>.Api\Properties\launchSettings.json` → `applicationUrl` | Identity 18101, Feedback 18102, Analytics 18103 |
| Gateway port | `src\Gateway\ApiGateway\Properties\launchSettings.json` → `applicationUrl` | 18100 |
| Where the gateway sends each path | `src\Gateway\ApiGateway\appsettings.Development.json` → `ReverseProxy:Clusters` (must match the service ports; `start.bat` checks) | 18101, 18102, 18103 |
| Gateway rate limits | `src\Gateway\ApiGateway\appsettings.json` → `RateLimiting` | 300 calls/min per client, 20/min for sign-in |
| Redis | each service's `appsettings.Development.json` → `Redis` (`Enabled`, `ConnectionString`) | `localhost:18379`; `start.bat` runs the Redis container (`docker-compose.yml`) on that port |
| Website port | `client\feedback-ui\angular.json` → `serve` → `options` → `port` | 18080 |
| Demo logins, sample data, dev keys | `appsettings.Development.json` (`Seed`, `Jwt`, `Encryption`) | see *Using the application* |

* **Another SQL Server** (for example LocalDB): change `Server=` in the five connection strings, e.g. `Server=(localdb)\\MSSQLLocalDB` (in JSON a backslash is written twice). For a SQL login, replace `Trusted_Connection=True` with `User Id=...;Password=...`.
* The ports are deliberately non-default, so they don't clash with IIS or another Angular app. If one is taken, `start.bat` names the file to change.
* Running a service from Visual Studio (F5) uses exactly the same files, so it gets the same port and database as `start.bat`.
* **If Redis is not running**, nothing breaks: a service that can't reach it at startup uses its own in-memory cache, and one that loses it later reads from the database. `/health/ready` then shows `redis: Degraded`.
* The `Jwt:SigningKey` must be the same in all three services, or sign-ins are rejected.
* The databases `CFS_Identity`, `CFS_Feedback`, `CFS_Analytics` and `CFS_Messaging` are created automatically on first start.

**Logs.** Each service and the gateway write to `logs\<Name>.log` (readable lines; Redis: `docker logs cfs-redis`) and to `src\Services\<Service>\<Service>.Api\logs\*.json` (structured JSON, one file per day). Every line carries the correlation id of the user action, so searching for it follows one click from the Feedback service into the Analytics service.

### macOS / Linux

Install the .NET 10 SDK and Node.js and make a SQL Server reachable (for example a SQL Server on another machine). Windows login doesn't work there, so put `Server=...;User Id=...;Password=...` in the five connection strings in the `appsettings.Development.json` files, then:

```bash
./scripts/run-local.sh
```

### By hand

Each service can also be started on its own with `dotnet run --project src/Services/Identity/Identity.Api` (and the Feedback and Analytics APIs), then `npm start` in `client/feedback-ui`. The default connection strings in each `appsettings.Development.json` point to `localhost\SQLEXPRESS`.

---

## Using the application

| Role | Demo login | What they can do |
|---|---|---|
| Customer | register yourself, or `customer@cfs.local` / `Customer@12345` (Development only) | Submit feedback, see their own history |
| Store manager | `manager@cfs.local` / `Manager@12345` | Dashboard, all feedback, re-categorize |
| Admin | `admin@cfs.local` / `Admin@12345` | Everything managers can do, plus user/role management through the API |

Self-registration always creates a **Customer**. Staff roles are granted by an admin (`PUT /api/users/{id}/role`). The demo accounts and their passwords are in the Identity service's `appsettings.Development.json` (`Seed:Users`); change them before sharing the environment.

---

## API overview

The website calls these through its own address (`http://localhost:18080/api/...`), which forwards them to the API gateway (`http://localhost:18100`); each service also answers directly on its port and shows its endpoints at `/swagger`. Errors use RFC 7807 `application/problem+json` with `errorCode`, `traceId`, `correlationId` and, for validation, a per-field `errors` object.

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
| `GET /health/live`, `GET /health/ready` | anonymous | Liveness / readiness (database and message queue) |

---

## GraphQL API for other systems

A **read-only** GraphQL endpoint on the gateway lets other systems fetch feedback and dashboard data in one call, choosing exactly the fields they need.

* **Address:** `POST http://localhost:18100/api/graphql` (also reachable as `http://localhost:18080/api/graphql`).
* **Login:** send `Authorization: Bearer <accessToken>` from `POST /api/auth/login`. Feedback and dashboard data need a **StoreManager** or **Admin** account. Use a dedicated staff account for each system that integrates.
* **Queries:**
  * `stores`: the active stores.
  * `feedback(storeId, category, sentiment, minRating, maxRating, fromUtc, toUtc, page, pageSize)`: entries, newest first (`pageSize` up to 100). The customer's identity is not exposed.
  * `dashboard(from, to, storeId, granularity)`: KPIs with the change versus the previous period, trend, categories, store ranking and recent negative feedback.
* **Limits:** the gateway's rate limit applies (300 calls a minute per client). There are no mutations.
* **Errors** come back in the GraphQL `errors` list with `extensions.code`: `FORBIDDEN` (role not allowed), `BAD_REQUEST`, `AUTH_NOT_AUTHENTICATED`, `SERVICE_UNAVAILABLE`. A call without a token gets HTTP 401.

```powershell
$login = Invoke-RestMethod -Method Post http://localhost:18100/api/auth/login -ContentType 'application/json' `
  -Body '{"email":"manager@cfs.local","password":"Manager@12345"}'
$query = '{ dashboard(granularity: WEEKLY) { summary { current { totalFeedback averageRating csatPercent } } stores { storeName csatPercent } }
            feedback(sentiment: NEGATIVE, pageSize: 5) { totalCount items { storeName rating category comment createdAtUtc } } }'
Invoke-RestMethod -Method Post http://localhost:18100/api/graphql -ContentType 'application/json' `
  -Headers @{ Authorization = "Bearer $($login.accessToken)" } -Body (@{ query = $query } | ConvertTo-Json) |
  ConvertTo-Json -Depth 8
```

The code is in `src/Gateway/ApiGateway/GraphQL` (`Query.cs` lists the fields; `ServiceClient.cs` calls the services).

---

## How each technical requirement is met

### Microservices
Three services, each with its own database. Synchronous REST between the website and each service. Asynchronous events go through a message queue stored in SQL Server, using a **transactional outbox**, **leased, ordered consumption** (`UPDLOCK, READPAST`), **idempotent consumers**, retries with back-off and **dead-lettering**. The queue sits behind an `IEventBus` interface, so it can be swapped for RabbitMQ or Azure Service Bus later without touching the services. See `src/BuildingBlocks/BuildingBlocks.Common/Messaging`, `src/Services/Feedback/Feedback.Infrastructure/Outbox` and `src/Services/Analytics/Analytics.Application/Consumers`.

### Logging
* **Serilog** structured logging, configured per environment from `appsettings*.json`:
  * Production: compact JSON to stdout, ready for any log collector.
  * Development: readable console output plus rolling JSON files (`logs/*.json`).
* Every entry is enriched with `Service`, `CorrelationId`, `UserId`, `MachineName`, `EnvironmentName` and exception details.
* `CorrelationIdMiddleware` accepts or creates an `X-Correlation-ID`. The outbox carries it into queue messages, so a request can be followed from Feedback into Analytics. The Angular client sends one with every call.
* Log levels:

  | Level | Used for |
  |---|---|
  | Debug | Cache hits and misses, message processing details |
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
* **Caching** (Redis in Docker, behind `ICacheService`):
  * Dashboard results, the store list and keyword rules use a cache-aside pattern, with keys prefixed per service (`cfs:feedback:`, `cfs:analytics:`, ...).
  * A *region version* key lets one event invalidate every cached report.
  * Several copies of a service share the same cache. If Redis is unreachable, the service falls back to an in-memory cache or the database instead of failing.
* **Load test**: k6 with p95 thresholds. Results are in [tests/load/README.md](tests/load/README.md) (p95 15 ms, 0 errors at 20 concurrent customers + 5 managers on a single 4-vCPU development machine).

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
* **Backend**: 296 automated tests in xUnit, with Moq for mocks, EF Core InMemory for repositories and `WebApplicationFactory` for API integration tests.
  * **96.5% line and 84.2% branch coverage** (generated EF migrations and composition roots excluded).
  * Message-queue tests (publish, fan-out, retry, dead-letter, health) run against a real SQL Server when `CFS_TEST_SQLSERVER` is set. `run-tests.bat` sets it when it finds SQL Server Express or LocalDB, and CI sets it.
* **Frontend**: 29 Vitest tests covering the auth service, interceptors (token refresh), guards, validators, the star-rating control, the feedback form and KPI logic.

### Security
* **JWT** (HS256) access tokens valid for 15 minutes, with rotating refresh tokens. Only SHA-256 hashes of refresh tokens are stored, and reuse detection revokes every session for that user.
* **Role-based access control** with roles Customer, StoreManager and Admin, enforced by named policies in every service and by Angular route guards.
* **Passwords**: PBKDF2 hashing (ASP.NET Core Identity hasher). Accounts lock for 15 minutes after 5 failed logins. Unknown emails take the same time as known ones, so response timing doesn't reveal which emails exist.
* **Rate limiting** in two layers:
  * Gateway: 300 calls per minute per client IP overall, 20 per minute on the sign-in routes.
  * Identity service: 10 sign-in calls per minute per client IP, against password guessing.
* **Personal data encrypted at rest**: email and full name are encrypted with ASP.NET Core Data Protection (AES-256 + HMAC), with the key ring stored in the database. Lookups use a keyed HMAC-SHA256 email hash.
* **Headers**: security headers (CSP, `X-Frame-Options`, `nosniff`, `Referrer-Policy`) on every API response and no `Server` header. The website and the APIs share one origin, so no CORS opening is needed.

### Code quality
* **Build settings**: `TreatWarningsAsErrors`, nullable reference types, `AnalysisLevel=latest-recommended`, **SonarAnalyzer.CSharp** in every production project, and a shared `.editorconfig` with naming and style rules. Central package management (`Directory.Packages.props`) also pins vulnerable transitive packages.
* **Patterns**:

  | Pattern | Where |
  |---|---|
  | Clean Architecture layers | Every service |
  | Repository + Unit of Work | Persistence |
  | Strategy | `IFeedbackCategorizer`, `ISentimentAnalyzer` |
  | Transactional Outbox | Feedback → Analytics events |
  | Cache-aside | Caching |
  | Options pattern with startup validation | Configuration |
  | Factory methods enforcing invariants | Domain entities |
  | Decorator-style cross-cutting filters | Validation, exception handling |

### Configuration
* Layering: `appsettings.json` → `appsettings.{Environment}.json` → user-secrets → **environment variables** (for example `CFS_CONFIG_KEY`). Sections are bound to strongly typed options classes; the security- and connectivity-related ones (JWT, encryption, messaging, outbox, account lockout) are validated with `ValidateOnStart`, so a misconfigured service fails fast.
* Database-stored configuration: **keyword categorization rules** live in the `CategoryKeywordRules` table (cached in memory), so categorization can be tuned without a redeploy.
* Angular uses `environment.ts` / `environment.development.ts` and `proxy.conf.mjs` (which service answers which `/api` path; each service's port is read from its `launchSettings.json`).
* **Encrypted values**: see the next section.

---

## Configuration and secrets

No real secret belongs in source control. The Development values in `appsettings.Development.json` are clearly marked as dev-only.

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
* Generate new `Jwt:SigningKey` and `Encryption:EmailHashKey` values (for example as environment variables `Jwt__SigningKey`, `Encryption__EmailHashKey`). Never reuse the dev ones, and never change the email hash key once users exist.
* Use a SQL login with least privilege for each service.
* Serve everything over HTTPS.
* Protect the Data Protection key ring with a certificate or a cloud KMS.

---

## Testing, coverage and load testing

```bash
dotnet test CustomerFeedbackSystem.sln                  # all backend tests
./scripts/test-with-coverage.sh                          # + HTML coverage report in ./coverage
CFS_TEST_SQLSERVER="Server=localhost\\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True" dotnet test   # include message-queue tests

cd client/feedback-ui && npm run test:ci                 # Angular unit tests + coverage

k6 run tests/load/load-test.js                           # load test against the running services (see tests/load/README.md)
```

| Test project | Scope |
|---|---|
| `BuildingBlocks.UnitTests` | Config encryption, sanitizer, cache service, Redis cache and fallback (real Redis when `CFS_TEST_REDIS` is set, e.g. `localhost:18379` after `docker compose up -d redis`), exception mapping, middleware, validation filter, SQL Server message queue (real database) |
| `Identity.UnitTests` | Auth flows (lockout, refresh rotation, reuse detection), user admin, validators, JWT, hashing, field encryption, repositories, seeding |
| `Feedback.UnitTests` | Categorizer, sentiment analyzer, domain rules, service logic, outbox dispatcher, repository filters, seeding, validators |
| `Analytics.UnitTests` | KPI math, trend bucketing, consumers (idempotency, re-categorization), query service + cache invalidation |
| `*.IntegrationTests` | Real HTTP pipeline per service: auth/roles (401/403), validation (400 ProblemDetails), rate limiting (429), happy paths |
| `Gateway.IntegrationTests` | Gateway: login required on protected routes, forged tokens rejected, open sign-in and lookups, sign-in and overall rate limits (429), readiness; GraphQL: login required, token and filters passed on, data mapped, errors (FORBIDDEN, BAD_REQUEST, SERVICE_UNAVAILABLE) |

---

## Code quality and SonarQube

* Analyzers run on every build, and warnings fail the build.
* SonarQube or SonarCloud:
  ```bash
  SONAR_TOKEN=<token> SONAR_HOST_URL=http://your-sonarqube:9000 ./scripts/sonar-scan.sh   # analysis + coverage upload
  ```
* CI (`.github/workflows/ci.yml`):
  1. Builds and tests the backend with coverage (including the message-queue tests against a temporary SQL Server) and enforces an **80% line-coverage gate**.
  2. Runs the Angular tests and production build.
  3. Runs SonarQube/SonarCloud analysis when a `SONAR_TOKEN` secret is configured.

---

## Project structure

```
├── src
│   ├── BuildingBlocks
│   │   ├── BuildingBlocks.Domain        Entity base, DomainException
│   │   ├── BuildingBlocks.Contracts     Integration events shared through the message queue
│   │   └── BuildingBlocks.Common        Logging, errors, JWT/RBAC, Redis cache, SQL Server message queue, validation, sanitization, config encryption
│   ├── Gateway/ApiGateway               YARP API gateway (routing, JWT check, rate limiting)
│   └── Services
│       ├── Identity/{Domain,Application,Infrastructure,Api}
│       ├── Feedback/{Domain,Application,Infrastructure,Api}
│       └── Analytics/{Domain,Application,Infrastructure,Api}
├── client/feedback-ui                   Angular 22 website
├── tests                                xUnit unit + integration tests, k6 load test
├── tools/ConfigEncryptor                CLI for ENC(...) configuration values
├── scripts                              run-local (used by start.bat), stop, coverage, SonarQube helpers
├── docs                                 Run Guide, KT and Demo Guide, Architecture, Plan (Word)
└── *.bat                                install-tools, start, stop, run-tests
```

---

## Design decisions and trade-offs

* **Docker only for Redis; no RabbitMQ.** Everything else runs directly on a Windows PC:
  * **Queue in SQL Server instead of RabbitMQ.** Same guarantees for this load (durable, retried, dead-lettered, survives a service being down); about 1 second of delay because the consumer polls. RabbitMQ or Azure Service Bus would replace `SqlServerEventBus` and `SqlServerQueueConsumerService`.
  * **Redis in Docker.** Redis has no official Windows version, so the official `redis:7-alpine` image runs in Docker Desktop (`docker-compose.yml`, cache only: nothing written to disk, 256 MB limit). In production any Redis (for example Azure Cache for Redis) works with only a connection-string change.
  * **GraphQL on the gateway, not in the services.** Other systems get one flexible read API; the gateway fetches from the services' REST APIs with the caller's token, so database ownership and role checks stay with the services.
  * **API gateway (YARP)** gives one entry point with the login check and rate limits in one place; each service still checks the token and role itself.
* **No MediatR / MassTransit.** Both moved to commercial licenses in 2025-2026. Use cases are plain application services (still CQRS-style: commands and queries are separate methods with separate DTOs). Messaging uses a small, well-tested outbox and consumer instead of a framework.
* **Rule-based categorization and lexicon sentiment.** They are deterministic, explainable and configurable from the database. Both sit behind strategy interfaces (`IFeedbackCategorizer`, `ISentimentAnalyzer`), so an ML or LLM classifier can replace them without touching callers. Managers can override any category; the override is published as an event and the reports follow.
* **Analytics reads only its own pre-aggregated data.** It stays fast and keeps working when the Feedback service is down. The cost is eventual consistency: the dashboard updates a second or two after a submission.
* **Dates are aggregated by UTC day.** Per-store time zones would be the next step for multi-region chains.
* **Tokens live in sessionStorage** for simplicity. HttpOnly cookies with a BFF would remove XSS token theft entirely. The strict CSP, output encoding and input sanitization mitigate it in this design.
* **Single outbox dispatcher per Feedback instance.** Running several instances would need row locking (`UPDLOCK, READPAST`) or a leader election.
* **Hosting beyond a laptop.** `dotnet publish` each service to IIS or Azure App Service, build the website with `npm run build:prod`, and serve it from a web server that forwards each `/api/...` path to its service (the same table as `proxy.conf.mjs`).
