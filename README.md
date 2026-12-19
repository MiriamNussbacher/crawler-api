# Crawler

A job-based web crawler: a Crawl API creates crawl jobs and a Worker processes them asynchronously over Kafka. Jobs, pages and links are stored in SQL Server.

See [SPEC.md](SPEC.md) for what is built and [PLAN.md](PLAN.md) for how.

## Prerequisites

- Docker Desktop
- .NET 10 SDK (only to run the API outside Docker, run the tests, or add migrations)
- Node.js 20+ (for the React UI)

## How to run

All commands run from the repository root.

### Option A: everything in Docker

```powershell
docker compose up -d --build
```

| Service | Port | Notes |
|---------|------|-------|
| SQL Server 2022 (Developer edition) | `localhost,1433` | user `sa`, password `Crawler_Dev_Pa55!` |
| Kafka (KRaft, single node) | `localhost:9092` (host), `kafka:29092` (containers) | topic auto-creation is off |
| kafka-init (one-shot) | | creates `crawl-jobs.requested` and `crawl-jobs.requested.dlt` (3 partitions each), then exits |
| crawler-migrator (one-shot) | | waits for SQL Server, applies the EF Core migrations (migrations bundle), then exits |
| crawler-api | http://localhost:8080 | Swagger: http://localhost:8080/swagger; starts after the migrator and kafka-init finish |
| Seq (log viewer) | UI: http://localhost:8081, ingestion: 5341 | |

The SA password and the connection strings in `docker-compose.yml` are **local development values only**. Never use them outside your machine.

The API image is built from [src/Crawler.Api/Dockerfile](src/Crawler.Api/Dockerfile). It is a multi-stage build: the SDK image publishes the API, and the runtime image runs it as a non-root user. The `migrator` stage of the same file builds the migrations bundle.

### Option B: infrastructure in Docker, API on the host

This is the fastest debugging loop.

1. Start everything except the API:

   ```powershell
   docker compose up -d sqlserver kafka kafka-init seq
   ```

2. Configure the connection string with user-secrets. They live in your user profile, outside the repository:

   ```powershell
   dotnet user-secrets set "ConnectionStrings:CrawlerDb" "Server=localhost,1433;Database=Crawler;User Id=sa;Password=Crawler_Dev_Pa55!;TrustServerCertificate=True" --project src/Crawler.Api
   ```

3. Create the database. The schema is code-first, with migrations in `src/Crawler.Repositories/Migrations`:

   ```powershell
   dotnet tool restore
   dotnet ef database update --project src/Crawler.Repositories --startup-project src/Crawler.Api
   ```

4. Run the API:

   ```powershell
   dotnet run --project src/Crawler.Api --launch-profile http
   ```

   Swagger UI: http://localhost:5016/swagger. OpenAPI document: http://localhost:5016/openapi/v1.json. Sample requests: `src/Crawler.Api/Crawler.Api.http`.

To see the messages the API publishes:

```powershell
docker compose exec kafka /opt/kafka/bin/kafka-console-consumer.sh --bootstrap-server localhost:29092 --topic crawl-jobs.requested --from-beginning --property print.key=true
```

### Run the React UI

The UI is in a sibling repository, `../AltevaRCM.Web` (React + Vite + TypeScript). Start the API first, with option A or B.

```powershell
cd ../AltevaRCM.Web
npm install
npm run dev
```

Open http://localhost:5173. In development, the Vite dev server proxies `/api/*` to the API, so no CORS setup is needed. The proxy target is `http://localhost:5016` (option B) by default. If the API runs in Docker (option A), point the proxy at port 8080:

```powershell
$env:API_PROXY_TARGET = "http://localhost:8080"; npm run dev
```

You can also put `API_PROXY_TARGET=http://localhost:8080` in `../AltevaRCM.Web/.env` (see its `.env.example`). `npm run build` type-checks and builds the UI into `dist/`.

**CORS:** the API also accepts direct browser calls from the origins in `Cors:AllowedOrigins`. In Development (`dotnet run` and the compose `crawler-api`) that is `http://localhost:5173`. In other environments the list is empty, so cross-origin calls are blocked. To skip the proxy, set `VITE_API_BASE_URL=http://localhost:5016` (or `:8080`) in the UI's `.env`. To allow another origin, add it to `Cors:AllowedOrigins` in `appsettings.{Environment}.json` or with an environment variable such as `Cors__AllowedOrigins__0`.

### Run the tests

```powershell
dotnet test Crawler.slnx
```

Unit tests live in `tests/Crawler.Tests` (xUnit v3, Moq). They need no database or Docker.

### Add a migration

After changing the model:

```powershell
dotnet ef migrations add <Name> --project src/Crawler.Repositories --startup-project src/Crawler.Api --output-dir Migrations
```

## Endpoints

| Method | Route | Result |
|--------|-------|--------|
| POST | `/api/crawl-jobs` | Create a job → 201 + `Location`; 400 invalid; 503 Kafka down |
| GET | `/api/crawl-jobs/{jobId}` | Job status and summary → 200; 404 |
| GET | `/api/crawl-jobs/{jobId}/tree` | Page tree (partial while running; `root` null before any page) → 200; 404 |
| GET | `/api/crawl-jobs?page=&pageSize=&status=&url=&createdFrom=&createdTo=&orderBy=&desc=` | History → `{ items, page, pageSize, totalCount }`; 400 invalid |
| QUERY | `/api/crawl-jobs` (same fields as a JSON body) | History, same as GET. Swagger can't send QUERY: use the `.http` file or curl |
| POST | `/api/crawl-jobs/{jobId}/cancel` | Cancel a `Pending`/`Running` job → 204; 404; 409 already finished |
| GET | `/health` | Database + Kafka → 200 Healthy; 503 Unhealthy |

History defaults: `page=1`, `pageSize=20` (max 100), `orderBy=CreatedAt` (also `CompletedAt`, `Status`, `Url`), `desc=true`. Enum values are strings, e.g. `"status": "Running"`.

The tree lists each page once, under the first parent that found it (breadth-first). Pages that were found but not crawled, such as external links, appear as leaves with `crawled: false`.

```powershell
curl.exe -X QUERY http://localhost:8080/api/crawl-jobs -H "Content-Type: application/json" -d '{\"status\":\"Pending\",\"pageSize\":5}'
```

## Architecture & Key Decisions

- **Two-process design:** `Crawler.Api` (orchestrator, job creation, tree/history queries) and `Crawler.Worker` (Kafka consumer, HTML fetching, link parsing, metric calculation) run as separate processes/containers. They communicate via Kafka and share a SQL Server database.
- **SQL Server schema (`CrawlJobs`, `Pages`, `Edges`):**
  - `Pages` enforces uniqueness per job via a persisted computed `UrlHash` (`SHA2_256`, `binary(32)`) with `UNIQUE (CrawlJobId, UrlHash)`. This avoids SQL Server's 1700-byte index key limit while keeping full 2048-char URLs.
  - `DomainLinkRatio` is stored as `decimal(5,4)` alongside `TotalOutgoingLinks` and `InternalOutgoingLinks`. This avoids floating-point rounding issues and keeps metric calculation in the Worker.
  - Uncrawled links (external links, links beyond `maxDepth` or `maxPages`) are persisted as `Pages` rows with `CrawledAt = NULL` and `DomainLinkRatio = NULL`, so the tree view displays complete leaf nodes without a 4th table.
  - `Edges` uses `DeleteBehavior.NoAction` on `ParentPageId`/`ChildPageId` to avoid SQL Server's multiple cascade paths; deleting a job still cascades to both `Pages` and `Edges`.
  - The hierarchical tree is built in memory in the API from 2 `AsNoTracking` queries (`Pages` + `Edges` by `CrawlJobId`). It uses BFS with a visited set to prevent cycles, avoiding recursive SQL.
- **Security (defense in depth):** The API rejects URLs with embedded credentials (`userinfo`) and loopback/private/link-local IP literals (SSRF); the Worker re-validates resolved IPs after DNS lookup.

## Event-Driven Design (Kafka)

- **Topic & key:** `crawl-jobs.requested` (3 partitions), keyed by `jobId` so messages for the same job land on the same partition.
- **Message schema (JSON, camelCase):**

  ```json
  {
    "jobId": "0194...",
    "url": "https://example.com/",
    "maxDepth": 2,
    "requestedAt": "2026-12-20T00:00:00Z"
  }
  ```

- **Producer:** `Acks=All` with idempotence enabled, and a 5 s delivery timeout (`Kafka:MessageTimeoutMs`). If Kafka can't be reached, the job is marked `Failed` ("Failed to enqueue the crawl job.") and the API returns **503** `ProblemDetails`.
- **Idempotency strategy (at-least-once):**
  - Database unique constraints are the single source of truth: `UNIQUE (CrawlJobId, UrlHash)` on `Pages` and `UNIQUE (CrawlJobId, ParentPageId, ChildPageId)` on `Edges`. The Worker inserts via EF Core and handles SQL Server duplicate-key errors (2601/2627) gracefully.
  - On redelivery, jobs already in a final state (`Completed`, `Failed`, `Canceled`) are logged and skipped. Jobs in `Running` indicate a mid-crawl crash: the Worker restarts the BFS and reuses existing rows idempotently.
- **Retry policy:**
  - Transient failures (HTTP 5xx, 408, network timeouts, transient SQL/broker errors) are retried with exponential backoff up to a configured max retry count.
  - Non-transient failures (malformed JSON, missing `jobId`, HTTP 4xx, SSRF block) are not retried.
- **Dead-letter topic (DLQ):** Poison messages (deserialization errors, unrecoverable failures, or messages exceeding max retries) are published to `crawl-jobs.requested.dlt` with error metadata, so the consumer loop is never blocked.

## Time-Boxed Trade-Offs

**Built first (prioritized):** End-to-end async flow (API → Kafka → Worker → SQL Server), strict SQL modeling with idempotency constraints, URL normalization & Domain Link Ratio unit tests + local HTML fixture integration test, SSRF validation, job cancellation, and a functional React UI.

**Cut for scope:**

- **Authentication & per-user filtering:** All crawl jobs and history are currently global. No user identity, authorization, or tenant-scoped filtering (`WHERE UserId = ...`) was implemented.
- **Transactional Outbox:** Save-then-publish was chosen over an outbox to stay within the 4-hour scope.
- **Real-time push (SSE / SignalR):** Polling is used for live job progress in the UI.
- **API integration tests (Testcontainers) & CI pipeline:** Deferred in favor of core unit tests and the Worker HTML fixture integration test.

**What I would do next:**

- Add authentication (JWT / OIDC) and user-level isolation & filtering, so users only view, filter, and cancel their own crawl jobs.
- Introduce a Transactional Outbox table + relay to eliminate the dual-write gap between SQL Server and Kafka.
- Replace UI polling with Server-Sent Events (SSE) for live progress updates.
- Add full API integration tests using Testcontainers for SQL Server and Kafka.

## Known Limitations

- **No user-level filtering / multi-tenancy:** Any client can view the full job history and cancel any active job.
- **Dual write (API → DB + Kafka):** Saving the job and publishing to Kafka are two separate operations. If the API crashes between them, the job remains `Pending` indefinitely (solvable with a Transactional Outbox).
- **Safety limit semantics:** `MaxPagesPerJob` (default 200) caps total HTTP fetches per job (including non-HTML responses and failed requests) to bound network time and resources.
- **Outgoing link counting:** `DomainLinkRatio` counts unique normalized outgoing URLs per page (matching the `Edges` table) rather than every raw `<a>` tag.
- **Crawler politeness:** Does not currently parse `robots.txt` or enforce per-domain rate limiting.
