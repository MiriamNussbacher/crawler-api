# CLAUDE.md

C# / ASP.NET Core REST API .

## Working rules

- **Ask before every decision.** Give 2–3 options with a one-line pro/con and a recommendation, then wait for my choice.
- **Build only the endpoints the assignment asks for.** No extra endpoints, features, or layers "for the future".
- `SPEC.md` defines what to build, `PLAN.md` how and in what order. Read both before coding and keep them updated.

## Stack

- ASP.NET Core Web API, REST (controllers), .NET 10.
- Entity Framework Core for all database access.
- Configuration in `appsettings.json` / `appsettings.{Environment}.json`, bound with the Options pattern. No secrets committed.

## REST conventions

- Resource-based routes, plural nouns: `GET /api/orders/{id}`.
- Correct verbs and status codes: 200, 201 + `Location`, 204, 400, 404, 409.
- Errors returned as `ProblemDetails`.
- Validate input at the endpoint boundary.
- **List endpoints** (any collection read, not get-by-id) always support:
  - **Pagination:** `page` and `pageSize` (default and max page size), response includes `items`, `page`, `pageSize`, `totalCount`.
  - **Ordering:** `orderBy` (field) and `desc` (bool), restricted to a whitelist of allowed fields.
  - **Filtering:** optional filter fields relevant to the resource.
  - Model these as a request `record` (e.g. `OrderQuery`) and apply them in the EF query (`Where` → `OrderBy` → `Skip/Take`), never in memory.
- **Use the HTTP `QUERY` method where possible** for search/list endpoints with filters in the request body (safe and idempotent like GET). In ASP.NET Core: `[AcceptVerbs("QUERY")]`. If clients, Swagger, or tooling don't support it, fall back to `GET` with query-string parameters.

## Code standards

- **Dependency injection** for all services and the `DbContext`; constructor injection; no `new` for dependencies, no static state.
- Use the right DI lifetime: `Scoped` for `DbContext` and services using it, `Singleton` only for stateless/thread-safe services (never depending on scoped ones), `Transient` for lightweight helpers.
- **DTOs are `record`s.** Never return EF entities from endpoints.
- **Request DTOs use Data Annotations** for validation (`[Required]`, `[StringLength]`, `[Range]`, `[EmailAddress]`, etc.). `[ApiController]` returns 400 `ValidationProblemDetails` automatically. Keep entities free of annotations (EF config stays fluent).
- `async`/`await` end to end.
- Clean code: small focused classes and methods, meaningful names, no dead or commented-out code.
- Follow Microsoft C# conventions: PascalCase for types/members, camelCase for locals/parameters, `_camelCase` for private fields, `I` prefix for interfaces, `Async` suffix for async methods.
- Nullable reference types enabled; zero build warnings.
- File-scoped namespaces, one type per file.

## Logging (Serilog)

- Serilog behind `ILogger<T>`; code depends only on `ILogger<T>`, never on Serilog directly.
- Configure via the `Serilog` section in `appsettings.json` (levels, sinks: console + file + Seq via `Serilog.Sinks.Seq` at `http://localhost:5341`; Seq runs from `docker-compose.yml`, UI at `http://localhost:8081`). Use `UseSerilogRequestLogging()` for one line per HTTP request.
- **Structured, searchable logs:** always use message templates with named placeholders, never string interpolation or concatenation.
  - ✅ `_logger.LogInformation("Order {OrderId} created for customer {CustomerId}", order.Id, customerId);`
  - ❌ `_logger.LogInformation($"Order {order.Id} created");`
- Placeholder names are PascalCase and consistent across the codebase (always `{OrderId}`, never `{Id}` in one place and `{orderId}` in another), so logs can be filtered by field.
- Use `{@Object}` only for small objects you intend to destructure; never log whole entities.
- Enrich logs with context (`Enrich.FromLogContext()`, request/trace id) so all lines of one request can be searched together.
- Levels: `Information` for business events, `Warning` for expected/handled problems, `Error` for failures (pass the exception as the first argument).
- Never log secrets, tokens, passwords, or personal data.
- Log unhandled exceptions once, in a global exception handler that returns `ProblemDetails`.

## EF Core

- Database design follows the `sql-db-design` skill.
