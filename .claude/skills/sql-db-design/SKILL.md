---
name: sql-db-design
description: Design a simple, correct SQL schema for a C#/.NET  Use when modeling tables, keys, constraints, indexes, or EF Core mappings.
---

# SQL DB Design

Keep it simple. Design only what the assignment needs. Every choice should be explainable in one sentence.

## Always ask first

Never make a design decision on your own. For every decision (tables, keys, types, relations, indexes, engine, ORM), stop and give the user 2–3 options, each with a one-line pro/con and your recommendation. Wait for the user's choice before continuing.

## Steps

1. List the entities, their relationships, and the main queries the API needs.
2. Design the tables. Draw a small Mermaid ERD in the README.
3. Implement with EF Core migrations, or the approach the assignment asks for.

## Rules

- **Keys:** `int`/`bigint` identity PK. Unique constraint on natural keys (email, SKU).
- **Relations:** always real foreign keys. Junction table for many-to-many.
- **Columns:** NOT NULL unless truly optional. Sensible string lengths.
- **Types:** `decimal` for money (never `float`). Store dates in UTC.
- **Integrity:** let the DB enforce uniqueness. Catch the violation and return 409. Don't check-then-insert in code.
- **Indexes:** on foreign keys and on columns the main queries filter or sort by. Nothing extra.
- **Concurrency:** only if two users can update the same row, add a `rowversion` token.

## Don't

- Add soft delete, audit tables, GUID keys, CQRS, partitioning, or anything "for the future" unless asked.
- Use the EF InMemory provider for tests that depend on DB behavior.

## README

Two or three lines on key decisions, plus one line on what you'd change at scale.
