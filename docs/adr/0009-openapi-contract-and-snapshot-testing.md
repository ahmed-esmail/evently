# ADR 0009: OpenAPI Contract and Route Snapshot Testing

- **Status:** Accepted
- **Date:** 2026-12-16

## Context

In a Modular Monolith where four independent modules register Minimal API endpoints dynamically via reflection (`IEndpoint` discovery), accidental route renames, dropped HTTP methods, or broken OpenAPI generation can introduce silent breaking changes for API consumers. Waiting for Docker-heavy integration tests to catch HTTP contract regressions slows down pull request feedback.

## Decision

Add fast, zero-Docker **OpenAPI Contract & Snapshot Tests** in `test/Evently.Api.UnitTests/OpenApi/`:

1. Guard startup EF Core migrations with `Database:ApplyMigrationsOnStartup` (default `true` in Development) so `OpenApiWebApplicationFactory` can host the full `Evently.Api` middleware, versioning, and Minimal API pipeline in-memory without live PostgreSQL, Redis, or Keycloak containers.
2. Fetch `GET /openapi/v1.json`, `GET /scalar/v1`, and `GET /health/live` over `TestServer` to verify OpenAPI 3.x validity, security headers, correlation ID propagation, and Scalar UI rendering.
3. Maintain a deterministic, alphabetically sorted route contract snapshot (`openapi-v1.routes.snapshot.json`) asserting exact equality against every `METHOD /path` exposed in OpenAPI v1.

## Consequences

- **Positive:** Catches breaking HTTP route removals, OpenAPI misconfigurations, and edge-middleware regressions in ~1 second on every CI run without requiring Docker.
- **Negative:** Intentional endpoint additions or changes require updating `openapi-v1.routes.snapshot.json` in the same pull request (a desirable explicit review step).
