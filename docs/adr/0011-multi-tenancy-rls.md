# ADR 0011: Opt-In Multi-Tenancy with Tenant Resolution Middleware and PostgreSQL Row-Level Security

- **Status:** Accepted
- **Date:** 2026-12-19

## Context

Evently already enforces logical module boundaries using dedicated PostgreSQL schemas (`users`, `events`, `ticketing`, `attendance` — see ADR 0002) and separates EF Core write paths from Dapper read paths (see ADR 0003). Teams adopting Evently for B2B SaaS workloads often need strict tenant data isolation without sacrificing the operational simplicity of a shared database or risking cross-tenant leaks from forgotten `WHERE tenant_id = ...` clauses in hand-written Dapper SQL queries.

At the same time, single-tenant deployments should not incur unnecessary database round-trips or configuration complexity.

## Decision

Provide **opt-in**, defense-in-depth multi-tenancy building blocks disabled by default (`MultiTenancy:Enabled = false`):

1. **Domain & Application Contracts (`Evently.Common.Domain.MultiTenancy` / `Evently.Common.Application.MultiTenancy`)**:
   - `ITenantScoped` (`string TenantId { get; }`) marks tenant-owned domain entities, paired with typed `TenantErrors` records.
   - `ITenantContext` / `ITenantContextSetter` expose ambient tenant state, backed by `AsyncLocalTenantContext` with disposable scope restoration for nested/background execution.
   - `TenantOptions` configures opt-in activation, enforcement (`RequireTenant`), fallback (`DefaultTenantId`), claim/header names (`tenant_id`, `X-Tenant-Id`), optional subdomain resolution, and excluded operational paths (`/health`, `/swagger`, `/scalar`, `/openapi`).
2. **HTTP Tenant Resolution Middleware (`TenantResolutionMiddleware`)**:
   - Runs after authentication so JWT claims are available.
   - Resolves the tenant in strict precedence order: **JWT claim → HTTP header → subdomain (when enabled) → default tenant**.
   - Validates tenant identifier syntax, enriches Serilog `LogContext` (`TenantId`) and OpenTelemetry `Activity` tags (`tenant.id`), echoes the tenant response header, returns RFC 7807 `400 Bad Request` `ProblemDetails` when required and missing/invalid, and always restores the `AsyncLocal` scope in `finally`.
3. **Database-Enforced Isolation via PostgreSQL RLS & Interceptors (`Evently.Common.Infrastructure.MultiTenancy`)**:
   - `TenantConnectionInterceptor` (EF Core `DbConnectionInterceptor`) and `TenantAwareDbConnectionFactory` (decorating `IDbConnectionFactory` for Dapper) execute parameterized `SELECT set_config('app.current_tenant', @tenantId, false)` on every opened connection when enabled — resetting the GUC to `''` when no tenant is active to prevent pooled-connection leakage.
   - `TenantSaveChangesInterceptor` stamps `TenantId` on added `ITenantScoped` entities and blocks cross-tenant inserts, modifications, tenant reassignments, and deletions before hitting the database.
   - `PostgreSqlRlsSqlBuilder` generates identifier-validated RLS DDL, and `deploy/database/rls-multi-tenancy.sql` provides a ready-to-run PostgreSQL script enabling `ENABLE` + `FORCE ROW LEVEL SECURITY` with fail-closed `NULLIF(current_setting('app.current_tenant', true), '')` predicates across all four module schemas.

## Consequences

- **Positive:**
  - Zero overhead and full backwards compatibility when `MultiTenancy:Enabled` is `false`.
  - Defense-in-depth: both EF Core (`SaveChanges` + connection interceptor) and raw Dapper SQL queries are automatically isolated at the PostgreSQL engine level, preventing forgotten filter bugs.
  - Pooled Npgsql connections cannot leak tenant context across requests because `app.current_tenant` is explicitly set or cleared on every connection open.
- **Negative:**
  - Enabling RLS requires connecting with a PostgreSQL role that does not hold `SUPERUSER` or `BYPASSRLS` privileges and applying `deploy/database/rls-multi-tenancy.sql` (or equivalent migrations).
  - Background jobs (Quartz Outbox/Inbox processors) and MassTransit consumers that query RLS-protected tables must explicitly establish a tenant scope via `ITenantContextSetter.SetTenant(...)` or use a dedicated maintenance role.
