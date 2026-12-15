# ADR 0008: API Resilience, Security Hardening, Idempotency, and Versioning

- **Status:** Accepted
- **Date:** 2026-12-16

## Context

Operating a production ASP.NET Core backend requires consistent cross-cutting protections at the HTTP edge: abuse prevention, safe write retries, request tracing across distributed logs, secure response headers, Kubernetes health probes, and non-breaking API evolution.

## Decision

Implement standard, dependency-light edge protections directly in `Evently.Api` and `Evently.Common.Presentation`:

1. **Rate Limiting**: Fixed-window partitioned limiter per authenticated user or client IP (bypassing `/health*`), returning RFC 7807 `429 Too Many Requests` with `Retry-After`.
2. **Idempotency Keys**: Reusable `IdempotencyFilter` (`X-Idempotency-Key` GUID header) backed by `ICacheService`, replaying cached 2xx responses with `X-Idempotent-Replayed: true` (wired to `POST /orders`).
3. **API Versioning**: `Asp.Versioning.Http` + `Asp.Versioning.OpenApi` (`v1` default, `AssumeDefaultVersionWhenUnspecified = true`, reading `X-Api-Version` header or `api-version` query parameter, generating per-version OpenAPI documents).
4. **Defense-in-Depth & Operability**: `SecurityHeadersMiddleware`, configurable CORS, `CorrelationIdMiddleware` (`X-Correlation-Id` / `X-Trace-Id`), Brotli/Gzip response compression, graceful 30s shutdown timeout, and split `/health/live` + `/health/ready` endpoints.

## Consequences

- **Positive:** Production-ready HTTP edge behavior with full backward compatibility for existing clients and automated unit test coverage in `Evently.Common.UnitTests` and `Evently.Api.UnitTests`.
- **Negative:** Adds minor per-request middleware overhead (negligible compared to I/O) and requires distributed Redis caching in multi-instance deployments for consistent idempotency replay.
