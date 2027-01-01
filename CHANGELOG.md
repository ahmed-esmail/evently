# Changelog

All notable changes to **Evently** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- **Durable Distributed Idempotency (ADR 0015)**: PostgreSQL-backed `IIdempotencyStore` (`PostgresIdempotencyStore` on `public.idempotency_requests`), `IIdempotencyContext`, atomic multi-replica lease claims, SHA-256 payload mismatch detection (`409 Conflict`), bounded concurrent duplicate coalescing (`409 Conflict` + `Retry-After`), automatic release on non-2xx/exceptions, and periodic Quartz cleanup (`CleanupExpiredIdempotencyRecordsJob`).
- **Atomic Redis Shopping Carts (ADR 0015)**: `ICartStore` and `RedisCartStore` executing atomic Lua scripts over tenant-scoped Redis hashes (`carts:v2:{customerId}`) with available-quantity cap enforcement and thread-safe fallback in `CartService`.
- **Outbox & Inbox Exponential Backoff + Jitter (ADR 0015)**: `next_retry_at_utc` scheduling with capped exponential backoff and cryptographic jitter in `MessageRetryPolicy`, partial PostgreSQL polling and dead-letter indexes across all five module migrations, and `IIntegrationEvent.SchemaVersion`.
- **`CancelEventSaga` Timeout & Recovery (ADR 0015)**: MassTransit delayed-scheduler timeout (`CancellationTimeout`), `TimedOut` state, `EventCancellationTimedOutIntegrationEvent`, late-event recovery, and saga duration/outcome metrics (`EventsSagaMetrics`).
- **Ticket Reservations & 3-Phase Decoupled Payment Orchestration (ADR 0016)**: `TicketReservation` aggregate, `POST /reservations`, `GET /reservations/{id}`, `POST /reservations/{id}/confirm`, `DELETE /reservations/{id}`, fail-fast `FOR UPDATE NOWAIT` inventory locking (`InventoryContestedException`), external `IPaymentService.ChargeAsync` execution outside DB transactions, automatic expiration (`ReleaseExpiredReservationsJob`), compensating refunds + durable `PaymentReconciliation` (`ReconcilePaymentsJob`), and reconciliation admin endpoints (`/operations/payments/reconciliations*`).
- **Query Performance, Keyset Cursor Pagination & Stampede-Safe Caching (ADR 0017)**: `CursorToken` keyset pagination and deterministic `(starts_at_utc ASC, id ASC)` ordering with composite indexes in `SearchEvents`, batched `ITicketTypeRepository.GetByIdsAsync` eliminating N+1 in `CreateTicketBatchCommandHandler`, bounded-batch `RefundPaymentsForEventCommandHandler` (100 orders/batch) and `ArchiveTicketsForEventCommandHandler` (500 tickets/batch + partial unarchived index), and single-flight `ICacheService.GetOrCreateAsync<T>` with synchronous write invalidation in `Events`.
- **Business Observability & Operational Tooling (ADR 0017)**: Domain-owned OpenTelemetry meters (`Evently.Ticketing`, `Evently.Events`, `Evently.Attendance`, `Evently.Idempotency`, `Evently.Common`), outbox/inbox oldest-unprocessed age & backlog gauges, `IMessagingOperationsService` with admin endpoints (`/operations/messaging/backlog`, `/operations/messaging/dead-letters*`, seeded `operations:messaging` permission on `Administrator`), 6 Prometheus `evently.business.alerts` rules, and provisioned `deploy/observability/grafana/dashboards/evently-business.json` dashboard.
- **Advanced Automated Testing & CI**: FsCheck property-based domain tests (`Ticketing`, `Events`, `Users`), IntegrationEvent contract snapshot tests (`Evently.Api.UnitTests`), `test/Evently.Benchmarks` (`BenchmarkDotNet`), `stryker-config.json` (Stryker.NET), `docker-compose.fault-injection.yml` (Shopify Toxiproxy), high-contention/concurrency/DLQ Testcontainers integration tests, automatic critical integration tests in `.github/workflows/ci.yml`, and `.github/workflows/nightly-verification.yml`.
- **Architecture Decision Records**: ADRs `0015`, `0016`, and `0017`.

### Changed
- `POST /orders` (`CreateOrderCommandHandler`) now orchestrates `CreateReservation` + `ConfirmReservation` with idempotency-key forwarding so external payment execution no longer holds database locks while preserving backward API compatibility.
- Extended `test/load/k6/baselines.json` and `PerformanceBaselineEvaluatorTests` with reservation creation and confirmation latency/error budgets.
- Updated `openapi-v1.routes.snapshot.json` for reservation, payment reconciliation, and messaging operations endpoints.

## [2.0.0] - 2026-12-20

### Added
- **Audit Module (Event Sourcing & Audit Trail)**: Fifth isolated bounded-context module (`audit` schema) with event streams, projection aggregates & rebuild commands, cross-module integration event consumers, REST endpoints, EF Core migrations, unit/architecture tests, and ADR `0014`.
- **.NET Aspire 17.0.2 Orchestration**: Local distributed application host (`src/Aspire/Evently.AppHost`) and shared resilience/service-discovery library (`src/Aspire/Evently.ServiceDefaults`), documented in ADR `0013`.
- **Opt-in Multi-Tenancy (PostgreSQL RLS)**: `ITenantContext`, `ITenantScoped`, `TenantResolutionMiddleware`, EF Core tenant connection & `SaveChanges` interceptors across all five module `DbContext`s, tenant-aware Dapper connection decorator, idempotent RLS SQL migration script, and ADR `0011`.
- **Apache Kafka Transport**: MassTransit Kafka Rider integration (`MassTransit.Kafka`), deterministic topic naming, KRaft Kafka + Kafka UI Docker Compose profile, and ADR `0012`.
- **Azure Service Bus** transport profile (`MassTransit.Azure.ServiceBus.Core`) via `MessageBrokerSettings` alongside In-Memory, RabbitMQ, and Kafka, with unit tests in `Evently.Common.UnitTests`.
- **Self-Contained EF Core 11 Migration Bundles**: Cross-platform bundle builders (`scripts/build-migration-bundles.ps1` & `scripts/build-migration-bundles.sh`), multi-stage `src/API/Evently.Api/Dockerfile.migrations`, and Helm `pre-install`/`pre-upgrade` migration hook Job.
- **LGTM Observability Stack**: OpenTelemetry Collector, Prometheus with SLO/runtime alert rules, Loki, Tempo, and provisioned Grafana dashboards with trace-log correlation (`docker-compose` observability profile).
- **Load & Performance Regression Suite**: k6 smoke/steady-state/stress/spike profiles, NBomber HTTP scenarios (`test/Evently.LoadTests`), shared JSON baselines, regression checker CLI, and scheduled GitHub Actions workflow (`load-tests.yml`).
- Configurable `Database:ApplyMigrationsOnStartup` flag for controlled startup in contract tests and production clusters.
- Fast, zero-Docker **OpenAPI v1 Contract & Route Snapshot Tests** and Scalar UI verification in `Evently.Api.UnitTests`.
- Cloud-native **Kubernetes Kustomize manifests** (`deploy/kubernetes/`: Namespace, ConfigMap, Secret template, hardened Deployment, Service, HPA, PDB, NetworkPolicy).
- Production **Helm chart** (`deploy/helm/evently/`) with automated `helm lint --strict`, `helm template`, and `kubectl kustomize` CI checks.
- Architecture Decision Records `0009` (OpenAPI Contract & Snapshot Testing) through `0014` (Event Sourcing & Audit Trail).

### Changed
- **Upgraded to .NET 11 (`net11.0`) & EF Core 11**: Retargeted all projects, `AnalysisLevel 11`, Dockerfiles, Helm metadata, documentation, and CI/CodeQL/Load-Tests/Release workflows to `.NET 11`.
- Upgraded core packages across the stack: `Npgsql.EntityFrameworkCore.PostgreSQL` `11.0.0`, `EFCore.NamingConventions` `11.0.0`, `Quartz.Extensions.Hosting` `4.10.0` (migrated to Quartz 4 API), `OpenTelemetry.*` `1.22.0`, `FluentValidation` `12.2.0`, `Scalar.AspNetCore` `3.6.0`, `Swashbuckle.AspNetCore` `11.0.1`, `Serilog.AspNetCore` `11.0.1`, `Testcontainers.*` `4.17.0`, `NBomber` `6.7.1`/`7.0.0`, and `SonarAnalyzer.CSharp` `10.38.0.16364`.
- Parameterized batch sizes in Outbox and Inbox SQL queries across all five modules.

### Fixed
- Added direct `Microsoft.EntityFrameworkCore.Design` (`11.0.1`) reference to `Evently.Api` for EF Core 11 migration bundle generation (`Dockerfile.migrations`).
- Restricted default CORS policy when `AllowedOrigins` is empty.
- Copied `Evently.ServiceDefaults` and `Audit` project files before `dotnet restore` in `src/API/Evently.Api/Dockerfile`.

## [1.0.0] - 2026-12-16

### Added
- Open-source governance and community health files (`LICENSE`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SECURITY.md`, `CHANGELOG.md`).
- Comprehensive architecture guide in `docs/ARCHITECTURE.md` and 8 Architecture Decision Records in `docs/adr/`.
- Cross-platform module scaffolding scripts (`scripts/new-module.ps1` and `scripts/new-module.sh`).
- Central Package Management (`Directory.Packages.props`) with transitive security pinning.
- Production HTTP edge hardening: ASP.NET Core **Rate Limiting** (RFC 7807 `429`), **OWASP Security Headers**, configurable **CORS**, **Correlation ID** propagation (`X-Correlation-Id` / `X-Trace-Id`), **Brotli/Gzip** response compression, graceful shutdown timeout, and Kubernetes-ready `/health/live` & `/health/ready` probes.
- Reusable **Idempotency Key** endpoint filter (`X-Idempotency-Key`, wired to `POST /orders`).
- **ASP.NET Core API Versioning** (`Asp.Versioning.Http` + `Asp.Versioning.OpenApi`) with native `.NET 10` per-version OpenAPI documents and **Scalar** API Reference UI (`/scalar/v1`).
- **OpenTelemetry Metrics** & .NET runtime instrumentation alongside distributed tracing.
- Configurable **RabbitMQ** transport profile for MassTransit (`MessageBroker:Transport=RabbitMQ`), Docker Compose service healthchecks, and production compose override (`docker-compose.prod.yml` + `.env.example`).
- Dedicated `Evently.Common.UnitTests` (23 tests), `Evently.Api.UnitTests` (5 tests), and Common kernel `NetArchTest` isolation rules.
- Repository engineering quick-reference in `AGENTS.md`.
- GitHub Actions CI pipeline (build, architecture tests, unit tests with coverage summary & artifacts, Docker image verification, optional Testcontainers integration tests), GitHub CodeQL C# workflow, tag-based Release workflow (`.github/workflows/release.yml`), grouped Dependabot config, Issue templates, and Pull Request template.
- `.gitignore` covering .NET build outputs, IDE user files, and local container volumes.

### Changed
- Upgraded all 39 projects, `Dockerfile`, and CI workflows from `.NET 8` to **`.NET 10 LTS`** (`net10.0`).
- Rewrote `README.md` with accurate Modular Monolith architecture diagrams, service endpoints, scaffolding instructions, testing commands, and roadmap.

### Fixed
- Fixed `src/API/Evently.Api/Dockerfile` build context paths (`src/` prefix + `Directory.Build.props` / `Directory.Packages.props` copy) so `docker build` and `docker compose up --build` succeed cleanly.
- Remediated vulnerable dependencies (`OpenTelemetry.Exporter.OpenTelemetryProtocol` `1.15.3`, `Microsoft.Bcl.Cryptography` `10.0.16`, `SSH.NET` `2026.0.1`).
- Improved `CancellationToken` propagation in MediatR pipeline behaviors and resolved `.NET 10` / `SonarAnalyzer` diagnostics.

### Removed
- Untracked build artifacts (`obj/`), user-specific IDE files (`*.user`), and orphaned backup `.csproj` file from version control.

## [0.1.0] - 2024-10-05

### Added
- Initial Modular Monolith implementation in .NET 8 with four bounded-context modules: `Users`, `Events`, `Ticketing`, and `Attendance`.
- Shared kernel (`Evently.Common.*`) supporting DDD primitives, CQRS with MediatR, FluentValidation, Dapper, EF Core, Outbox/Inbox messaging via Quartz.NET, and MassTransit with Redis Saga persistence.
- Keycloak OAuth2/OIDC authentication and permission-based authorization.
- Observability stack with OpenTelemetry, Jaeger, Serilog, Seq, and Health Checks.
- Automated Unit Tests, NetArchTest Architecture Tests, and Testcontainers Integration Tests.
- Docker Compose setup and Postman collections (`v2` and `v2.1`).
