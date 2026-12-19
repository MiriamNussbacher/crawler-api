# Crawler

A job-based web crawler: a Crawl API creates crawl jobs and a Worker processes them asynchronously over Kafka. Jobs, pages and links are stored in SQL Server.

See [SPEC.md](SPEC.md) for what is built and [PLAN.md](PLAN.md) for how.

## Prerequisites

- Docker Desktop (running)
- Git
- Optional: .NET 10 SDK (to run the tests) and Node.js 20+ (only for the UI dev server, see [Local Development](#local-development-optional))

## Quick Start (Recommended)

### 1. Clone the three repositories into the same parent folder

```bash
git clone https://github.com/MiriamNussbacher/crawler-api.git
git clone https://github.com/MiriamNussbacher/crawler-worker.git
git clone https://github.com/MiriamNussbacher/crawler-web.git
```

Keep the default folder names: `docker-compose.yml` builds the worker from `../crawler-worker` and the UI from `../crawler-web`.

### 2. Build and start everything (API, Worker, UI)

```bash
cd crawler-api
docker compose up -d --build
```

The first build takes a few minutes. Compose handles the startup order: SQL Server and Kafka first, then two one-shot jobs (database migrations and Kafka topic creation), then the API, the Worker and the UI. Check with `docker compose ps -a`: `crawler-migrator` and `kafka-init` show `Exited (0)` and the rest are `Up`.

### 3. Open the UI

Open **http://localhost:3000**.

1. Start a crawl, for example `https://quotes.toscrape.com` (a site made for crawler testing) with max depth 1.
2. Watch the status go `Pending` → `Running` → `Completed` while the page count grows.
3. Open the job to see its page tree, with the domain link ratio for each page.
4. The History page lists all jobs, with filters and paging.

| Service | URL / port |
|---------|------------|
| React UI | **http://localhost:3000** |
| Crawler API | http://localhost:8080 (Swagger: `/swagger`, health: `/health`) |
| Crawler Worker | http://localhost:8082/health |
| Seq (logs of the API and the Worker) | http://localhost:8081 |
| SQL Server | `localhost,1433` (user `sa`, password `Crawler_Dev_Pa55!`, database `Crawler`) |
| Kafka | `localhost:9092` (inside Docker: `kafka:29092`) |

The SA password and connection strings in `docker-compose.yml` are **local development values only**.

### 4. Run the tests (optional, needs the .NET 10 SDK)

From the parent folder:

```bash
cd crawler-api && dotnet test Crawler.slnx && cd ..
cd crawler-worker && dotnet test Crawler.Worker.slnx && cd ..
```

### Stop

```bash
docker compose down      # stop; data is kept
docker compose down -v   # stop and delete the database and Seq data
```

**Troubleshooting:**
- If `docker compose up` hangs on `kafka-init`: run `docker compose restart kafka`, wait until `docker compose ps` shows it `(healthy)`, then run `docker compose up -d` again.
- If a port (1433, 9092, 8080, 8081, 8082 or 3000) is in use: change the left-hand side of its `ports` entry in `docker-compose.yml`.
- If a crawl fails with `Name or service not known`: the worker could not resolve that host from your network. Try another site, such as `https://quotes.toscrape.com`.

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

## Local Development (Optional)

### Run the API on the host

1. Start the infrastructure only: `docker compose up -d sqlserver kafka kafka-init seq`
2. Store the connection string in user-secrets (kept in your user profile, outside the repository):

   ```bash
   dotnet user-secrets set "ConnectionStrings:CrawlerDb" "Server=localhost,1433;Database=Crawler;User Id=sa;Password=Crawler_Dev_Pa55!;TrustServerCertificate=True" --project src/Crawler.Api
   ```

3. Create the database: `dotnet tool restore`, then `dotnet ef database update --project src/Crawler.Repositories --startup-project src/Crawler.Api`
4. Run: `dotnet run --project src/Crawler.Api --launch-profile http`. Swagger is at http://localhost:5016/swagger, and sample requests are in `src/Crawler.Api/Crawler.Api.http`.

### Run the UI dev server (hot reload)

Needs Node.js 20+. The Docker UI on port 3000 is enough to review the system; use this only to change the UI.

```bash
cd ../crawler-web
npm install
npm run dev
```

Open http://localhost:5173. The dev server proxies `/api/*` to `http://localhost:5016` (the API on the host, see above). To use the API in Docker instead, create `../crawler-web/.env` with the single line `API_PROXY_TARGET=http://localhost:8080`.

### Add a migration

```bash
dotnet ef migrations add <Name> --project src/Crawler.Repositories --startup-project src/Crawler.Api --output-dir Migrations
```

### Watch the Kafka messages

```bash
docker compose exec kafka /opt/kafka/bin/kafka-console-consumer.sh --bootstrap-server localhost:29092 --topic crawl-jobs.requested --from-beginning --property print.key=true
```

### Images

- API and migrator: [src/Crawler.Api/Dockerfile](src/Crawler.Api/Dockerfile). This multi-stage build runs as a non-root user, and its `migrator` stage builds the EF Core migrations bundle.
- Worker: `../crawler-worker/Dockerfile`.
- UI: `../crawler-web/Dockerfile`. Node builds the UI, and nginx serves it and proxies `/api` to `crawler-api`.

### CORS

The UI calls the API through a proxy (the Vite dev server or nginx), so CORS is not needed. For direct browser calls, the API allows the origins in `Cors:AllowedOrigins`. In Development that is `http://localhost:5173`; in other environments the list is empty. Add an origin in `appsettings.{Environment}.json` or with an environment variable such as `Cors__AllowedOrigins__0`.
