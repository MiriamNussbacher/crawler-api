# PLAN

How to build what [SPEC.md](SPEC.md) describes. Follows the rules in [CLAUDE.md](CLAUDE.md).

## Current step: create crawl job → save in SQL Server → publish to Kafka

The Crawl API's job-creation path, end to end: validate the request, save a `Pending` job in SQL Server, publish a `CrawlJobRequested` message to Kafka. It also adds a minimal get-by-id endpoint so `201 Created` has a real `Location`.

## Solution structure

One project per layer, plus a dependency-free Domain project. The Worker lives in its own repo, `../AltevaRCM.Worker`.

```
Crawler.slnx
src/
  Crawler.Domain/        CrawlJob, Page, Edge, JobStatus, Messages/CrawlJobRequested   (no deps)
  Crawler.Dtos/          CreateCrawlJobRequest, CreateCrawlJobResponse,
                         CrawlJobResponse, Validation/CrawlableUrlAttribute
  Crawler.Repositories/  CrawlerDbContext, Configurations/ (CrawlJob, Page, Edge),
                         ICrawlJobRepository, CrawlJobRepository, Migrations/
  Crawler.Services/      ICrawlJobService, CrawlJobService,
                         Messaging/IMessagePublisher, KafkaMessagePublisher, KafkaOptions,
                         JobEnqueueFailedException
  Crawler.Api/           Controllers/CrawlJobsController, GlobalExceptionHandler,
                         Program.cs, appsettings*.json, Crawler.Api.http
tests/
  Crawler.Tests/         Dtos/Validation/CrawlableUrlAttributeTests, Services/CrawlJobServiceTests
```

- References: Api → Services, Dtos · Services → Repositories, Dtos, Domain · Repositories → Domain.
- All DI registrations (`AddDbContext`, services, repositories) live directly in `Program.cs`, with no per-layer extension methods.
- DI lifetimes: DbContext, repository and service are Scoped. `KafkaMessagePublisher` and `TimeProvider.System` are Singletons.

## Data model

Code-first: plain entities in `Crawler.Domain` (public setters, `required` for mandatory strings, no navigation properties), fluent config in `Crawler.Repositories/Configurations`, migrations applied manually.

### `CrawlJobs`

| Column | Type | Notes |
|---|---|---|
| Id | bigint identity | PK |
| JobId | uniqueidentifier NOT NULL | unique index; public id, generated in code (`Guid.CreateVersion7()`) |
| Url | nvarchar(2048) NOT NULL | input URL |
| StartingDomain | nvarchar(255) NOT NULL | host of the input URL |
| MaxDepth | int NOT NULL | |
| Status | nvarchar(20) NOT NULL | enum stored as string |
| PagesCrawled | int NOT NULL DEFAULT 0 | progress |
| CreatedAt | datetime2 NOT NULL | UTC; index `CreatedAt DESC` for paginated history |
| StartedAt, CompletedAt | datetime2 NULL | UTC, set by the Worker |
| FailureReason | nvarchar(1000) NULL | |

History is a query over `CrawlJobs` (no separate table).

### `Pages`

One row per discovered URL per job, including links that are not crawled (external, beyond `maxDepth`, over the page limit). For those, the crawl columns stay NULL.

| Column | Type | Notes |
|---|---|---|
| Id | bigint identity | PK |
| CrawlJobId | bigint NOT NULL | FK → CrawlJobs, cascade delete |
| Url | nvarchar(2048) NOT NULL | normalized absolute URL |
| UrlHash | binary(32) | persisted computed `HASHBYTES('SHA2_256', Url)`. An index key is limited to 1700 bytes, so uniqueness is enforced on the hash. |
| Depth | int NOT NULL | start page = 0 |
| TotalOutgoingLinks, InternalOutgoingLinks | int NULL | NULL = not crawled |
| DomainLinkRatio | decimal(5,4) NULL | computed by the Worker |
| CrawledAt | datetime2 NULL | UTC |

Unique `(CrawlJobId, UrlHash)`: a URL is stored once per job, even when a message is redelivered.

### `Edges`

| Column | Type | Notes |
|---|---|---|
| Id | bigint identity | PK |
| CrawlJobId | bigint NOT NULL | FK → CrawlJobs, cascade delete |
| ParentPageId | bigint NOT NULL | FK → Pages, NO ACTION |
| ChildPageId | bigint NOT NULL | FK → Pages, NO ACTION |

- Unique `(CrawlJobId, ParentPageId, ChildPageId)`, plus indexes on both page FKs.
- The page FKs use NO ACTION because SQL Server rejects multiple cascade paths. Deleting a job still removes its pages and edges, through the cascades from `CrawlJobs`.
- The tree is built in memory in the API from 2 queries (`Pages` + `Edges` by `CrawlJobId`), with no recursive SQL.

Migrations: `InitialCreate`, `AddPagesAndEdges`.

## Endpoints

- `POST /api/crawl-jobs` with body `{ url, maxDepth? }` returns `201` + `Location: /api/crawl-jobs/{jobId}` + `{ jobId }`. Errors: `400` ValidationProblemDetails, `503` ProblemDetails when Kafka is unavailable.
- `GET /api/crawl-jobs/{jobId:guid}` returns `200` with `{ jobId, url, maxDepth, status, createdAt, startedAt, completedAt, failureReason }`. Error: `404` ProblemDetails.
- Validation (`[CrawlableUrl]` + Data Annotations):
  - `url` is required and absolute http/https, with no credentials;
  - its host must be public: not `localhost` and not a loopback, private, link-local, CGNAT or `0.0.0.0` IP literal (SSRF); the worker re-checks after DNS resolution;
  - the normalized URL (fragment stripped) is at most 2048 chars;
  - `maxDepth` is 0–10; `null` or missing means 2;
  - JSON numbers are strict.
- 404/405 responses without a body are returned as `ProblemDetails` (`UseStatusCodePages`).
- Swagger UI (Swashbuckle) at `/swagger` over the built-in `/openapi/v1.json`, in Development only. Swagger doesn't list the validation limits (positional records; by choice).
- CORS: one default policy built from `CorsSettings.AllowedOrigins` (`"Cors"` section, Options pattern). Methods GET, POST and QUERY, header `Content-Type`, exposes `Location`. The list is empty in `appsettings.json` and holds `http://localhost:5173` (the React UI, `../AltevaRCM.Web`) in Development. `UseCors()` runs after `UseExceptionHandler()`, so error responses carry the CORS headers too.

### History, tree, cancel, health

- **History:** `GET /api/crawl-jobs` (`[FromQuery]`) and `QUERY /api/crawl-jobs` (`[AcceptVerbs("QUERY")]`, `[FromBody]`). Both bind the same `CrawlJobQuery` record and call the same service method.
  - Paging: `page` ≥ 1 (default 1); `pageSize` 1–100 (default 20).
  - Filters: `status`, `url` (contains), `createdFrom` / `createdTo` (UTC; `createdFrom` ≤ `createdTo` is checked via `IValidatableObject`).
  - Ordering: `orderBy` ∈ `CrawlJobSortField` (CreatedAt default, CompletedAt, Status, Url), so the enum is the whitelist. `desc` defaults to true. `Id` is the tie-breaker, so paging stays stable.
  - Response: `PagedResponse<CrawlJobResponse>` `{ items, page, pageSize, totalCount }`.
  - The service maps the query to `CrawlJobListCriteria` (Repositories stays independent of Dtos). The repository applies `Where` → `CountAsync` → `OrderBy` → `Skip/Take`, all in SQL.
  - Enums in JSON are strings only (`JsonStringEnumConverter(allowIntegerValues: false)`).
  - OpenAPI 3.1 has no `query` operation, so Swagger shows only GET. QUERY is tested with curl / the `.http` file.
- **Tree:** `GET /api/crawl-jobs/{jobId}/tree` → `{ jobId, status, root }`.
  - 2 AsNoTracking queries (pages, then edges ordered by `Id`).
  - `CrawlTreeBuilder` (pure, in Services) walks breadth-first from the depth-0 page. Each page appears once, under the first parent that reaches it, and cycles are ignored.
  - Uncrawled pages (`CrawledAt` null, e.g. external links) are leaves with `crawled: false`.
  - The tree is returned while the job runs, as a partial result. `root` is null when there are no pages yet.
- **Cancel:** `POST /api/crawl-jobs/{jobId}/cancel`.
  - One atomic `ExecuteUpdateAsync`: `WHERE JobId = @id AND Status IN (Pending, Running)` sets `Status = Canceled` and `CompletedAt`.
  - 1 row gives 204. 0 rows triggers a lookup: unknown gives 404, already final gives 409 ProblemDetails.
  - The worker must also update status conditionally, so it never overwrites `Canceled`.
- **Health:** `GET /health`.
  - Checks `database` (`AddDbContextCheck`) and `kafka` (`KafkaHealthCheck`: singleton `IAdminClient`, `DescribeClusterAsync` with a 3 s timeout).
  - Returns JSON `{ status, checks: { name: { status, description } } }`: 200 when Healthy, 503 when Unhealthy.

### Create flow (`CrawlJobService.CreateAsync`)

1. Build `CrawlJob`: new JobId, `Pending`, `CreatedAt` from the injected `TimeProvider`.
2. `repository.AddAsync` + `SaveChangesAsync`.
3. Log `"Crawl job {JobId} created for {Url} with max depth {MaxDepth}"`.
4. Publish `CrawlJobRequested` to Kafka.

Save and publish both use `CancellationToken.None`, and `CreateAsync` takes no token. A client disconnect could otherwise cancel the request after the row was committed but before the publish, leaving the job `Pending` forever. Once creation starts, the job always ends up queued or `Failed`. The insert is short, and `MessageTimeoutMs` (5 s) bounds the publish.
5. The publisher wraps `KafkaException` in `MessagePublishException`. The service then:
   - sets `Status = Failed`, `FailureReason` and `CompletedAt`;
   - calls `UpdateAsync` with `CancellationToken.None`, so the failure is recorded even if the client disconnected;
   - logs a Warning and rethrows.
6. `GlobalExceptionHandler` maps `MessagePublishException` to 503 and anything else to 500, logging the exception once. `UseSerilogRequestLogging()` runs before `UseExceptionHandler()`, so the request line shows the final status code.
7. If saving `Failed` also fails (DB down too), that error is logged as `Error` and the original `MessagePublishException` is still rethrown, so the client still gets 503.

### Error handling & logging

- No blanket try/catch: exceptions reach `UseExceptionHandler` + `GlobalExceptionHandler` (logged once). A try/catch exists only where the code handles the error (publisher, enqueue-failure path, Kafka health check).
- Client disconnects: `UseExceptionHandler` already returns 499 and logs at Debug (built in since .NET 8).
- Startup: a Serilog bootstrap logger (same sinks, from configuration) plus try/catch around the host. Startup failures are logged once as `Fatal`, and the process exits with code 1. The host's own "Hosting failed to start" is silenced via a `Microsoft.Extensions.Hosting.Internal.Host: Fatal` override. `HostAbortedException` (thrown by EF tools and the migrations bundle) is ignored.
- Kafka client: error callbacks → `ILogger` (`Warning`, or `Error` if fatal). librdkafka's internal log lines → `Debug` under the `Confluent.Kafka` category, hidden by default (override `Warning`).

## Messaging

- Topic `crawl-jobs.requested` (3 partitions), key = `jobId`.
- JSON body (System.Text.Json, camelCase): `{ jobId, url, maxDepth, requestedAt }`.
- `KafkaMessagePublisher` is a Singleton holding one `IProducer<string,string>`.
- Producer config: `Acks=All`, `EnableIdempotence=true`, `MessageTimeoutMs=5000`. The default is 300 s, which would hang the HTTP request.
- `KafkaOptions { BootstrapServers, CrawlJobsRequestedTopic }` bound with the Options pattern (`"Kafka"` section).

## Infrastructure (docker-compose.yml)

- `seq`: already present.
- `sqlserver`: `mcr.microsoft.com/mssql/server:2022-latest`, port 1433, fixed **local-dev-only** SA password in the compose file (no `.env`).
- `kafka`: `apache/kafka`, KRaft single node, host listener `localhost:9092`.
- `kafka-init`: one-shot container that creates `crawl-jobs.requested` with `kafka-topics.sh --create --if-not-exists`.
- `sqlserver` has a `sqlcmd SELECT 1` healthcheck, so services can wait until it accepts connections.
- `crawler-migrator`: one-shot, built from the `migrator` stage of `src/Crawler.Api/Dockerfile` (an EF Core migrations bundle). It waits for a healthy `sqlserver`, applies the migrations, and exits.
- `crawler-api`: built from the `api` stage (multi-stage: SDK publish, then the `aspnet:10.0` runtime as a non-root user). It runs on port 8080 in Development (so Swagger is on) and starts after the migrator and `kafka-init` complete. Its config comes from env vars: connection string, `Kafka__BootstrapServers=kafka:29092`, and the Seq URL `http://seq:5341`.
- On the host, the API can still run with `dotnet run` (user-secrets connection string) and `dotnet ef database update`.

## Key decisions

| Decision | Choice | Why |
|----------|--------|-----|
| Layers | One project per layer (Api, Dtos, Services, Repositories) + Domain | Clear separation; Worker reuses Domain/Repositories |
| Framework | .NET 10 | Current LTS; .NET 8 is out of support |
| Database | SQL Server + EF Core | Chosen stack; familiar in .NET |
| Job key | bigint identity PK + unique Guid `JobId` | Follows the sql-db-design skill; GUID is the public id the assignment requires |
| Status column | nvarchar(20), enum as string | Readable in SQL; safe if the enum order changes |
| DB + Kafka consistency | Save, then publish; on publish failure mark Failed + 503 | Simple within the time budget; a crash between the two steps can leave a job stuck in Pending (README limitation; an outbox is the fix) |
| Broker | Kafka, `apache/kafka` KRaft | Official image, single container, no ZooKeeper |
| Kafka client | Confluent.Kafka | Official client; retry/DLQ logic stays explicit and explainable |
| Message body | jobId, url, maxDepth, requestedAt | Worker can start without a DB read; DB stays the source of truth |
| Migrations | Manual `dotnet ef` | Explicit, prod-like |
| Run mode | Everything in compose; API also runnable on the host | One command for reviewers; fast debugging loop on the host |
| Migrations in Docker | One-shot migrator container (EF migrations bundle) | `docker compose up` creates the schema; the API never migrates on startup |
| `maxDepth` | 0–10, default 2 | The page cap is the main guard |

## Tasks

- [x] Plan step 1 (this document)
- [x] Docs: CLAUDE.md .NET 10; SPEC.md broker = Kafka, routes, `maxDepth` 0–10
- [x] Delete `AltevaCrm/` template; add `.gitignore`; git init
- [x] Solution `Crawler.slnx` + 5 projects (net10.0) + references + packages
- [x] docker-compose: SQL Server (local dev password, no `.env`), Seq
- [x] Domain: `CrawlJob`, `Page`, `Edge`, `JobStatus`
- [x] Repositories: DbContext, fluent config, `CrawlJobRepository`, migrations `InitialCreate` + `AddPagesAndEdges`
- [x] Services: `CrawlJobService` (create + get, without Kafka)
- [x] Api: Serilog + Seq, `GlobalExceptionHandler`, `CrawlJobsController` (POST + GET by id), `.http` file, Swagger UI
- [x] Validation hardening (SSRF, credentials, normalized length, strict numbers, ProblemDetails for 404/405)
- [x] Tests: `tests/Crawler.Tests` (validation + service)
- [x] Kafka: compose `kafka` (host + internal listeners, auto-create off) + `kafka-init` (`crawl-jobs.requested`, `crawl-jobs.requested.dlt`)
- [x] `CrawlJobRequested`, `ICrawlJobPublisher`/`KafkaCrawlJobPublisher` (wraps `KafkaException` in `MessagePublishException`), `KafkaOptions` validated on start; publish failure → job `Failed` + 503
- [x] Verified: message on the topic; Kafka stopped → 503 in ~5 s, job `Failed`, exception logged once
- [x] History (GET + QUERY, paging/filter/order whitelist), tree (BFS, partial), cancel (atomic conditional update), `/health` (DB + Kafka); unit tests for the tree builder, list mapping and cancel
- [x] Verified live: list/filters/ordering, 400s for bad paging/enum/date range, QUERY body, cancel 204/409/404, tree from real SQL rows, `/health` 503 with Kafka stopped
- [x] Docker: API Dockerfile (multi-stage, non-root) + migrations-bundle `migrator` stage; compose `crawler-migrator` + `crawler-api`; SQL Server healthcheck
- [x] Verified: `docker compose up -d --build` → migrator `Done.`, `/health` 200, create 201, history, Swagger 200 on :8080; migrator creates all tables on an empty database
- [x] README: Docker run path, architecture, event-driven design, trade-offs, known limitations
- [x] CORS for the React UI (origins from config; verified preflight for QUERY/POST, unknown origin gets no CORS headers)
- [ ] Next steps: worker in compose (needs the worker's Dockerfile), API integration tests

## Verification (current step)

1. `dotnet build Crawler.slnx` gives zero warnings.
2. `docker compose up -d`; the topic exists (`kafka-topics.sh --list`).
3. `dotnet ef database update --project src/Crawler.Repositories --startup-project src/Crawler.Api`.
4. `dotnet run --project src/Crawler.Api`, then check with `Crawler.Api.http`:
   - valid POST gives 201, a `Location` header and `{ jobId }`; GET on `Location` gives `Pending`;
   - the message is visible with `kafka-console-consumer.sh --topic crawl-jobs.requested --from-beginning --property print.key=true`;
   - an invalid URL, `ftp://` or `maxDepth: 11` gives 400; an unknown GUID gives 404;
   - `docker compose stop kafka` then POST gives 503, and GET shows `Failed` with a reason.
5. In Seq (`http://localhost:8081`), filtering on `JobId` shows the job's log lines.

## Open questions

- Outbox pattern instead of save-then-publish (next, if time allows).
- Tests: `tests/Crawler.Tests` (single project, xUnit v3 3.2.2 + Moq) covers `CrawlableUrlAttribute` and `CrawlJobService`. API integration tests (`WebApplicationFactory`) are not written yet. When they are, they'll use Testcontainers SQL Server (no EF InMemory).
- Worker: built in the separate repo `../AltevaRCM.Worker` (its own PLAN.md and agent prompt in `docs/agent-prompt.md`). This repo owns the DB schema (the worker maps the tables and never adds migrations) and the shared `docker-compose.yml`. Later this repo's compose builds the worker from `../AltevaRCM.Worker`, and `kafka-init` creates the worker's DLQ/retry topics. The message contract is duplicated in both repos; the JSON is the contract.
- CI pipeline, SSE: in or out of scope.
