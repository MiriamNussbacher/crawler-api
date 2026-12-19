# SPEC

What to build and why. Filled from the assignment text only. Anything not listed here is out of scope.

## Goal

A job-based web crawler. A user submits a URL; the job is processed asynchronously by a separate worker over a message broker; results (pages, parent → child edges, Domain Link Ratio per page) are stored in SQL and shown in a React UI with live progress, a tree view and a job history.

## System parts

| Part | Responsibility |
|------|----------------|
| Crawl API (Service A, orchestrator) | Create jobs; serve job status, results (tree) and history to the UI |
| Crawl Worker (Service B) | Fetch pages, parse links, compute metrics; update job progress/state. Lives in a separate repo (`AltevaRCM.Worker`). |
| Message broker | Kafka; local setup via Docker Compose (in the API repo) |
| SQL database | Persists jobs, pages and edges |
| React UI | Start Crawl, Job Details, History screens |

## Entities

| Entity | Key fields | Rules |
|--------|------------|-------|
| CrawlJob | `jobId` (GUID), input URL, `maxDepth`, status, `createdAt`, `startedAt`, `completedAt`, failure reason (optional) | Status ∈ `Pending \| Running \| Completed \| Failed \| Canceled`. `maxDepth` defaults to 2. |
| Page | job, absolute (normalized) URL, depth, Domain Link Ratio, outgoing links | One row per normalized URL per job (no duplicates, even on redelivery). |
| Edge | job, parent page → child page | One row per parent → child per job (no duplicates, even on redelivery). |

## Endpoints

Routes are ours to define (the assignment leaves them open). The worker's health route is defined in the worker repo.

| Method | Route | Purpose | Success | Errors |
|--------|-------|---------|---------|--------|
| POST | `/api/crawl-jobs` | Create job. Body `{ url, maxDepth? }` → `{ jobId }`. `url` absolute http/https; `maxDepth` 0–10, default 2 | 201 + `Location` | 400, 503 |
| GET | `/api/crawl-jobs/{jobId}` | Job status and summary (incl. progress) | 200 | 404 |
| GET | `/api/crawl-jobs/{jobId}/tree` | Hierarchical tree result (partial while the job runs) | 200 | 404 |
| GET / QUERY | `/api/crawl-jobs` | Job history: paginated, filtered, newest first by default. GET takes query-string parameters; QUERY takes the same fields as a JSON body | 200 | 400 |
| POST | `/api/crawl-jobs/{jobId}/cancel` | Cancel a `Pending` or `Running` job | 204 | 404, 409 |
| GET | `/health` | Health: API (database + Kafka) | 200 | 503 |
| GET | TBD (worker repo) | Health: Worker | 200 | 503 |

## Business rules

### Crawling
- Crawl HTML pages only.
- Default depth 2 (start page = depth 0).
- For each page collect: absolute URL, the list of discovered outgoing links, Domain Link Ratio.
- Normalization: resolve relative links against the page URL; strip the fragment (`#...`).
- Do not reprocess the same normalized URL within a job.
- Max pages per job safety limit, with a sensible default (e.g. 200).
- HTTP timeouts and retries with reasonable defaults.

### Domain Link Ratio
- `ratio = (# outgoing links within the starting domain) / (total # outgoing links)`.
- Starting domain = host of the job's input URL.
- Ignore `mailto:`, `tel:` and any non-http(s) scheme (they count in neither the top nor the bottom of the ratio).
- Zero outgoing links → ratio 0.

### Messaging
- At-least-once delivery is assumed; the worker is idempotent: the same task delivered twice must not create duplicate page/edge rows.
- Transient failures are retried.
- Poison messages go to a dead-letter queue/topic.

## Acceptance criteria

- [ ] Submitting a URL returns a `jobId` straight away; the job starts as `Pending`.
- [ ] The worker moves the job to `Running` → `Completed` (or `Failed` with a reason), setting the started and completed timestamps.
- [ ] Job Details shows status, timestamps and progress, polling until a final status.
- [ ] Once a job completes, Job Details shows a tree of the pages it found, with the Domain Link Ratio on each.
- [ ] History lists past jobs, newest first, paged; clicking one opens Job Details.
- [ ] The UI shows clear loading and error states.
- [ ] Relative links and fragments are normalized; a duplicate URL is crawled once per job.
- [ ] The max-pages limit and max depth are enforced.
- [ ] Delivering the same message twice creates no duplicate page/edge rows.
- [ ] Transient failures are retried; poison messages end up in the DLQ.
- [ ] Logs are structured and include `jobId` / correlation id.
- [ ] The API and the worker each expose a health endpoint.
- [ ] Unit tests: URL normalization and Domain Link Ratio.
- [ ] One integration test that crawls local HTML fixtures.
- [ ] `docker-compose.yml` runs the API, worker, DB and broker.
- [ ] README covers: how to run, architecture choices, message schema, idempotency strategy, retry policy (what counts as transient), DLQ handling, known limitations, what was built first / cut / next.

## Assumptions

<!-- Decisions made where the assignment is silent. -->

- Cancel is included: a user can cancel a `Pending` or `Running` job; the worker stops at its next status check.
- *Other assumptions pending: see open questions below.*

## Out of scope

- Fancy styling (clarity > design).
- Authentication / authorization (not mentioned).

## Open questions (spec-level)

- Which links are followed: same-domain only, or external too.
- What counts as "within the starting domain" (exact host vs. `www.` / subdomains).
- Counting outgoing links: unique per page vs. every `<a>`.
- What "progress" means.
- `maxDepth` and max-pages limits: allowed range, per-job or config only.
- SSE/SignalR (stretch) and CI pipeline (optional): include or cut.
