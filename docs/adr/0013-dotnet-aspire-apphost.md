# ADR 0013: .NET Aspire AppHost Orchestration and Service Defaults

- **Status:** Accepted
- **Date:** 2026-12-19

## Context

Evently currently orchestrates local development dependencies (PostgreSQL, Redis, Keycloak, Seq, and Jaeger) through `docker-compose.yml`. While Docker Compose remains valuable for container-first workflows and CI environments, developers working in .NET 10 benefit from a code-first, single-command orchestration experience with automatic connection string injection, deterministic startup ordering (`WaitFor`), and a unified local observability dashboard for OpenTelemetry traces, metrics, and structured logs.

## Decision

Introduce a first-class **.NET Aspire 17** orchestration layer under `src/Aspire/` alongside Docker Compose (non-breaking):

1. **`src/Aspire/Evently.AppHost/`**:
   - Uses the modern `Microsoft.NET.Sdk` with explicit Central Package Management (`Directory.Packages.props`) references (`Aspire.Hosting.AppHost`, `Aspire.Hosting.Dotnet`, `Aspire.Hosting.PostgreSQL`, `Aspire.Hosting.Redis`, `Aspire.Hosting.Keycloak`, and `Aspire.Hosting.Seq`) — avoiding the deprecated `Aspire.AppHost.Sdk` (`ASPIRE012`) and requiring no Visual Studio workloads.
   - Orchestrates PostgreSQL (`postgres:17-alpine`, database `evently` registered under connection name `"Database"`), Redis (`redis:7-alpine`, registered under connection name `"Cache"`), Keycloak (`quay.io/keycloak/keycloak:26.0`, pinned dev port `18080`, realm auto-imported from `.files/`), and Seq (`datalust/seq:2024.3`).
   - Registers `src/API/Evently.Api/Evently.Api.csproj` via `AddDotnetProject(...)` with `.WithReference(...)`, `.WaitFor(...)`, Keycloak OIDC/Admin/Health URL environment bindings constructed via `ReferenceExpression`, Serilog Seq sink URL wiring, and automatic `OTEL_EXPORTER_OTLP_ENDPOINT` injection to the Aspire Dashboard.
2. **`src/Aspire/Evently.ServiceDefaults/`**:
   - Provides a focused `AddServiceDefaults()` extension method on `IHostApplicationBuilder` configuring `Microsoft.Extensions.ServiceDiscovery` and global `HttpClient` resilience (`AddStandardResilienceHandler`) without duplicating Evently's existing OpenTelemetry (`Evently.Common.Infrastructure`) or Health Checks (`Evently.Api`) registrations.

## Consequences

- **Positive:** Developers can launch the entire Evently stack and Aspire Dashboard with a single command (`dotnet run --project src/Aspire/Evently.AppHost` or `aspire run`), gaining built-in OTLP traces/metrics visualization, dependency readiness ordering, and automatic connection string/service discovery wiring while preserving strict module boundaries and Central Package Management.
- **Negative:** Container image versions and development configuration overrides must be kept aligned between `docker-compose.yml` and `Evently.AppHost/Program.cs`; `Aspire.Hosting.Keycloak` currently tracks a preview package matching the Aspire 17.0.1 release train until its GA release.
