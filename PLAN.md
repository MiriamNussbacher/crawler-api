# PLAN

How to build what [SPEC.md](SPEC.md) describes. Follows the rules in [CLAUDE.md](CLAUDE.md).

## Current step: create crawl job → save in SQL Server → publish to Kafka

The Crawl API's job-creation path, end to end: validate the request, save a `Pending` job in SQL Server, publish a `CrawlJobRequested` message to Kafka. It also adds a minimal get-by-id endpoint so `201 Created` has a real `Location`.

## Solution structure

One project per layer, plus a dependency-free Domain project that the Worker will share later.

```
Crawler.slnx
src/
  Crawler.Domain/        CrawlJob, Page, Edge, JobStatus, Messages/CrawlJobRequested   (no deps)
  Crawler.Dtos/          CreateCrawlJobRequest, CreateCrawlJobResponse,
                         CrawlJobResponse, Validation/AbsoluteHttpUrlAttribute
  Crawler.Repositories/  CrawlerDbContext, Configurations/ (CrawlJob, Page, Edge),
                         ICrawlJobRepository, CrawlJobRepository, Migrations/
  Crawler.Services/      ICrawlJobService, CrawlJobService,
                         Messaging/IMessagePublisher, KafkaMessagePublisher, KafkaOptions,
                         JobEnqueueFailedException
  Crawler.Api/           Controllers/CrawlJobsController, GlobalExceptionHandler,
                         Program.cs, appsettings*.json, Crawler.Api.http
  Crawler.Worker/        (later; references Domain + Repositories)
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

## Endpoints (current step)

- `POST /api/crawl-jobs` with body `{ url, maxDepth? }` returns `201` + `Location: /api/crawl-jobs/{jobId}` + `{ jobId }`. Errors: `400` ValidationProblemDetails, `503` ProblemDetails when Kafka is unavailable.
- `GET /api/crawl-jobs/{jobId:guid}` returns `200` with `{ jobId, url, maxDepth, status, createdAt, startedAt, completedAt, failureReason }`. Error: `404` ProblemDetails.
- Validation: `url` required, absolute http/https, at most 2048 chars; `maxDepth` 0–10, default 2.

### Create flow (`CrawlJobService.CreateAsync`)

1. Build `CrawlJob`: new JobId, `Pending`, `CreatedAt` from the injected `TimeProvider`.
2. `repository.AddAsync` + `SaveChangesAsync`, with the CancellationToken passed through.
3. Log `"Crawl job {JobId} created for {Url} with max depth {MaxDepth}"`.
4. Publish `CrawlJobRequested` to Kafka.
5. On `ProduceException`/`KafkaException`: `job.MarkFailed("Failed to enqueue crawl job", now)`, save, log Error with the exception, throw `JobEnqueueFailedException`. `GlobalExceptionHandler` maps it to 503 and anything else to 500, logging each unhandled exception once.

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
- For now the API runs locally (`dotnet run`); its connection string comes from `dotnet user-secrets`.
- Migrations are applied manually with `dotnet ef database update`.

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
| Run mode | Infra in compose, API local | Fast debugging loop |
| `maxDepth` | 0–10, default 2 | The page cap is the main guard |

## Tasks

- [x] Plan step 1 (this document)
- [ ] Docs: CLAUDE.md .NET 11 → 10; SPEC.md broker = Kafka, routes, `maxDepth` 0–10, move technical questions here
- [ ] Delete `AltevaCrm/` template; add `.gitignore` (bin/obj/.vs/.env)
- [x] Solution `Crawler.slnx` + 5 projects (net10.0) + references
- [ ] NuGet packages
- [ ] docker-compose: SQL Server, Kafka (KRaft), kafka-init topic; `.env.example`
- [ ] Domain: `CrawlJob`, `JobStatus`, `CrawlJobRequested`
- [ ] Repositories: DbContext, fluent config, repository, initial migration
- [ ] Services: `CrawlJobService`, `KafkaMessagePublisher`, `KafkaOptions`, `JobEnqueueFailedException`
- [ ] Api: Serilog + Seq, `GlobalExceptionHandler`, `CrawlJobsController` (POST + GET by id), `.http` file
- [ ] Verify (see below)
- [ ] Next steps: Worker, pages/edges, tree, history, health, tests, README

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
- Tests for the create flow (skipped in this step).
- Worker: built in the separate repo `../AltevaRCM.Worker` (its own PLAN.md and agent prompt in `docs/agent-prompt.md`). This repo owns the DB schema (the worker maps the tables and never adds migrations) and the shared `docker-compose.yml`. Later this repo's compose builds the worker from `../AltevaRCM.Worker`, and `kafka-init` creates the worker's DLQ/retry topics. The message contract is duplicated in both repos; the JSON is the contract.
- History endpoint: `QUERY` vs `GET`; filters and ordering whitelist.
- Cancel job, CI pipeline, SSE: in or out of scope.
