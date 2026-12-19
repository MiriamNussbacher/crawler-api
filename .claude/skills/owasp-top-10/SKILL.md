---
name: owasp-top-10
description: OWASP Top 10:2025 security rules for ASP.NET Core Web APIs. Use when writing, changing, or reviewing endpoints, data access, authentication, configuration, logging, error handling, or NuGet dependencies.
---

# OWASP Top 10:2025 for ASP.NET Core Web APIs

Apply these rules when writing code, and check them when reviewing it. The project's `CLAUDE.md` takes precedence if anything here conflicts with it.

Rules about authentication or users apply only if `SPEC.md` requires authentication.

When reporting a security issue, tag it with its category, e.g. `A05 Injection`.

## A01 Broken Access Control

- Protect endpoints with `[Authorize]` and check resource ownership: a user must not read or change another user's record by changing an id (IDOR).
- Configure CORS with explicit origins; never `AllowAnyOrigin` together with credentials.

## A02 Security Misconfiguration

- Enable the developer exception page, Swagger, and detailed errors only in Development.
- Use HTTPS redirection and HSTS outside Development.
- Return `ProblemDetails` without stack traces or internal details.

## A03 Software Supply Chain Failures

- Add only NuGet packages the assignment needs.
- No packages with known vulnerabilities or deprecated packages: check with `dotnet list package --vulnerable` and `dotnet list package --deprecated`.

## A04 Cryptographic Failures

- Never commit secrets or connection strings with credentials; use User Secrets or environment variables.
- Do not store or send sensitive data unencrypted.
- Hash passwords only with a dedicated password hasher (e.g. `PasswordHasher<T>`), never with a plain hash function.

## A05 Injection

- Use LINQ or parameterized SQL (`FromSql`, `ExecuteSql`); never build SQL with string interpolation or concatenation in `FromSqlRaw` or `ExecuteSqlRaw`.
- Map `orderBy` and filter values through the whitelist; never pass raw client input into a query.
- Never use unvalidated input in file paths or shell commands.

## A06 Insecure Design

- Bind requests to DTOs, never directly to entities, so clients cannot set ids or protected fields (mass assignment).
- Set upper limits on `pageSize`, request body size, and collection lengths.
- Enforce every business rule from `SPEC.md` on the server.

## A07 Authentication Failures

- Validate token issuer, audience, lifetime, and signing key.
- Keep token lifetimes short.
- Rate-limit or lock out repeated failed logins.

## A08 Software or Data Integrity Failures

- Do not deserialize untrusted input polymorphically (e.g. `TypeNameHandling` other than `None`).
- Use a concurrency token where concurrent writes could overwrite each other, and return 409 on conflict.

## A09 Logging & Alerting Failures

- Log security-relevant events: authorization failures, conflicts, repeated validation failures.
- Follow the logging rules in `CLAUDE.md`: structured templates, no secrets, no personal data.

## A10 Mishandling of Exceptional Conditions

- Never swallow exceptions (`catch { }`).
- Fail closed: on error, deny access and stop the operation.
- Do not leave partial writes behind after a failure; use a transaction for multi-step writes.
- Let unhandled exceptions reach the global exception handler.
