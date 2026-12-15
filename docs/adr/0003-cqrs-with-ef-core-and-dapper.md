# ADR 0003: CQRS with EF Core for Writes and Dapper for Reads

- **Status:** Accepted
- **Date:** 2024-10-05

## Context

Write operations in Evently enforce rich domain invariants, encapsulate aggregate state, and emit domain events. Read operations, by contrast, primarily project flattened DTOs, search/filter events, and compute attendance statistics without needing ORM change tracking.

## Decision

Apply lightweight **CQRS** via MediatR (`ICommand` / `IQuery`):

- **Command handlers** load and persist domain aggregates through EF Core repositories and `IUnitOfWork`, relying on domain entity methods and the `Result<T>` pattern to enforce invariants.
- **Query handlers** execute parameterized SQL queries directly against PostgreSQL using **Dapper** (`IDbConnectionFactory`), bypassing EF Core change tracking and entity materialization overhead.
- Cross-cutting concerns (validation with FluentValidation, structured request logging, and exception handling) execute uniformly via MediatR pipeline behaviors.

## Consequences

- **Positive:** Clear separation between transactional write logic and high-performance read queries; simple SQL tuning for complex read projections.
- **Negative:** Developers must maintain raw SQL column mappings alongside EF Core configurations (mitigated by `EFCore.NamingConventions` snake_case naming and Testcontainers integration tests).
