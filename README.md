# Crawler

A job-based web crawler: a Crawl API creates crawl jobs and a Worker processes them asynchronously over Kafka. Jobs, pages and links are stored in SQL Server.

> Work in progress: this README grows with each step. See [SPEC.md](SPEC.md) and [PLAN.md](PLAN.md).

## Prerequisites

- .NET 10 SDK
- Docker Desktop

## How to run locally

All commands run from the repository root.

### 1. Start the infrastructure

```powershell
docker compose up -d
```

This starts:

| Service | Port | Notes |
|---------|------|-------|
| SQL Server 2022 (Developer edition) | `localhost,1433` | user `sa`, password `Crawler_Dev_Pa55!` |
| Kafka (KRaft, single node) | `localhost:9092` (host), `kafka:29092` (containers) | topic auto-creation is off |
| kafka-init (one-shot) | | creates `crawl-jobs.requested` and `crawl-jobs.requested.dlt` (3 partitions each), then exits |
| Seq (log viewer) | UI: http://localhost:8081, ingestion: 5341 | |

The SA password in `docker-compose.yml` is a **local development password only**. Never use it outside your machine.

### 2. Configure the API connection string (user-secrets)

The connection string is not stored in `appsettings.json`. Keep it in .NET user-secrets, which live in your user profile outside the repository:

```powershell
dotnet user-secrets set "ConnectionStrings:CrawlerDb" "Server=localhost,1433;Database=Crawler;User Id=sa;Password=Crawler_Dev_Pa55!;TrustServerCertificate=True" --project src/Crawler.Api
```

Non-secret settings go in `appsettings.json` / `appsettings.{Environment}.json`.

### 3. Create the database

The schema is code-first: EF Core migrations live in `src/Crawler.Repositories/Migrations` and are applied manually.

```powershell
dotnet tool restore
dotnet ef database update --project src/Crawler.Repositories --startup-project src/Crawler.Api
```

### 4. Run the API

```powershell
dotnet run --project src/Crawler.Api --launch-profile http
```

- Swagger UI (Development only): http://localhost:5016/swagger
- OpenAPI document: http://localhost:5016/openapi/v1.json
- Sample requests: `src/Crawler.Api/Crawler.Api.http`

To see the messages the API publishes:

```powershell
docker compose exec kafka /opt/kafka/bin/kafka-console-consumer.sh --bootstrap-server localhost:29092 --topic crawl-jobs.requested --from-beginning --property print.key=true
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
curl.exe -X QUERY http://localhost:5016/api/crawl-jobs -H "Content-Type: application/json" -d '{\"status\":\"Pending\",\"pageSize\":5}'
```

## Messaging

`POST /api/crawl-jobs` saves the job as `Pending`, then publishes one message:

- **Topic:** `crawl-jobs.requested`, key = `jobId` (all messages for a job go to the same partition).
- **Value (JSON, camelCase):** `{ "jobId": "<guid>", "url": "<normalized url>", "maxDepth": 2, "requestedAt": "<ISO-8601 UTC>" }`
- **Producer:** `Acks=All` with idempotence enabled, and a 5 s delivery timeout (`Kafka:MessageTimeoutMs`).
- **If Kafka can't be reached:** the job is marked `Failed` ("Failed to enqueue the crawl job.") and the API returns **503** `ProblemDetails`.
- **Known limitation:** saving and publishing are two separate steps. If the API crashes between them, the job stays `Pending` and is never processed. A transactional outbox would fix this.

### 5. Run the tests

```powershell
dotnet test Crawler.slnx
```

Unit tests live in `tests/Crawler.Tests` (xUnit v3, Moq). They need no database or Docker.

### Adding a migration

To add a migration after changing the model:

```powershell
dotnet ef migrations add <Name> --project src/Crawler.Repositories --startup-project src/Crawler.Api --output-dir Migrations
```
