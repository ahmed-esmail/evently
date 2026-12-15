# ADR 0002: Schema-per-Module Logical Data Isolation in PostgreSQL

- **Status:** Accepted
- **Date:** 2024-10-05

## Context

Even when C# project boundaries are clean, sharing database tables across modules reintroduces hidden coupling at the persistence layer and makes independent schema evolution or future service extraction difficult. Running four separate PostgreSQL servers in development, however, adds unnecessary operational complexity.

## Decision

Use a single PostgreSQL database instance with **dedicated schemas per module** (`users`, `events`, `ticketing`, `attendance`):

- Each module owns an independent EF Core `DbContext` configured with `HasDefaultSchema(...)` and a schema-scoped `__EFMigrationsHistory` table.
- No module may write SQL or EF Core queries targeting another module's schema.
- When a module needs read data owned by another bounded context (e.g., `Ticketing` needing customer or event metadata), it maintains a local read projection updated via integration events.

## Consequences

- **Positive:** Enforces true data ownership while keeping single-database operational simplicity. Extracting a module to its own database instance later only requires changing its connection string.
- **Negative:** Introduces eventual consistency for replicated read data across modules and requires managing integration event handlers to keep local projections synchronized.
