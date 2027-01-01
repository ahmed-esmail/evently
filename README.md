# Evently — .NET Modular Monolith Reference Application

[![CI](https://github.com/ahmed-esmail/evently/actions/workflows/ci.yml/badge.svg)](https://github.com/ahmed-esmail/evently/actions/workflows/ci.yml)
[![CodeQL](https://github.com/ahmed-esmail/evently/actions/workflows/codeql.yml/badge.svg)](https://github.com/ahmed-esmail/evently/actions/workflows/codeql.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![.NET 11](https://img.shields.io/badge/.NET-11.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![PRs Welcome](https://img.shields.io/badge/PRs-welcome-brightgreen.svg)](CONTRIBUTING.md)

**Evently** is an open-source reference application and starter kit demonstrating how to design, build, test, and operate a production-grade **Modular Monolith** in **.NET 11** using **Clean Architecture**, **Domain-Driven Design (DDD)**, **CQRS**, **Event-Driven Messaging**, and **automated architecture enforcement**.

Designed for developers, architects, and teams looking for a practical blueprint to structure maintainable monolithic backends that stay cleanly decoupled — and remain ready to evolve into distributed services if and when scale demands it.

---

## Table of Contents

- [Why Evently?](#why-evently)
- [Architecture Overview](#architecture-overview)
  - [Bounded Contexts & Modules](#bounded-contexts--modules)
  - [Event-Driven Communication & Saga Orchestration](#event-driven-communication--saga-orchestration)
- [Key Architectural Patterns & Features](#key-architectural-patterns--features)
- [Tech Stack](#tech-stack)
- [Project Structure](#project-structure)
- [Scaffolding a New Module](#scaffolding-a-new-module)
- [Getting Started](#getting-started)
  - [Prerequisites](#prerequisites)
  - [Run with Docker Compose (Recommended)](#run-with-docker-compose-recommended)
  - [Run with .NET Aspire AppHost](#run-with-net-aspire-apphost)
  - [Run Locally with .NET CLI](#run-locally-with-net-cli)
  - [Deploy to Kubernetes / Helm](#deploy-to-kubernetes--helm)
  - [Local Service Endpoints](#local-service-endpoints)
  - [API Exploration & Postman Collections](#api-exploration--postman-collections)
- [Testing & Architecture Enforcement](#testing--architecture-enforcement)
- [Roadmap](#roadmap)
- [Contributing](#contributing)
- [Security](#security)
- [License](#license)

---

## Why Evently?

Many real-world teams struggle with the gap between an unstructured monolith ("big ball of mud") and the premature operational complexity of microservices. Evently serves as an end-to-end, working example of the **Modular Monolith** middle ground:

- **Strict Module Isolation**: Five independent domain modules (`Users`, `Events`, `Ticketing`, `Attendance`, `Audit`) that never reference each other's internals — enforced automatically by `NetArchTest` rules in CI.
- **Logical Data Isolation**: Each module owns its own PostgreSQL schema (`users`, `events`, `ticketing`, `attendance`, `audit`) and EF Core `DbContext`, with opt-in **Multi-Tenancy Row-Level Security (RLS)** support.
- **Reliable Cross-Module Messaging**: Modules communicate asynchronously through strongly typed `IntegrationEvents` backed by **Transactional Outbox**, **Idempotent Inbox**, **Quartz.NET** background processors, and **MassTransit** (including a Redis-persisted Saga state machine for distributed event cancellation).
- **Production Observability, Resilience & Security**: Built-in **Keycloak** OAuth2/OIDC authentication with permission-based authorization, ASP.NET Core **Rate Limiting**, **Idempotency Keys** (`X-Idempotency-Key`), **API Versioning**, **Security Headers**, **Correlation ID** propagation, **Brotli/Gzip** compression, **OpenTelemetry** tracing & metrics exported via OTLP, **Serilog** structured logging exported to **Seq**, and Kubernetes-ready **Liveness/Readiness Health Checks**.

For a deeper technical walkthrough, see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and our [Architecture Decision Records (ADRs)](docs/adr/README.md).

---

## Architecture Overview

```mermaid
flowchart TB
    Client["HTTP Clients / Swagger / Postman"] --> API["Evently.Api (Composition Root & Minimal APIs)"]

    subgraph Monolith["Evently Modular Monolith (.NET 11)"]
        API --> Users["Users Module\n(schema: users)"]
        API --> Events["Events Module\n(schema: events)"]
        API --> Ticketing["Ticketing Module\n(schema: ticketing)"]
        API --> Attendance["Attendance Module\n(schema: attendance)"]
        API --> Audit["Audit Module\n(schema: audit)"]

        Users <-->|"Integration Events\n(MassTransit + Outbox/Inbox)"| Bus["Event Bus\n(In-Memory / RabbitMQ / ASB / Kafka)\n& Redis Saga Store"]
        Events <-->|"Integration Events\n& CancelEventSaga"| Bus
        Ticketing <-->|"Integration Events"| Bus
        Attendance <-->|"Integration Events"| Bus
        Audit <-->|"Integration Events\n(Append-Only Event Store)"| Bus
    end

    Monolith --> PG[("PostgreSQL\n(Schema per Module)")]
    Monolith --> Redis[("Redis\n(Cache & Saga State)")]
    Monolith --> Keycloak["Keycloak\n(Identity & RBAC)"]
    Monolith --> Seq["Seq\n(Structured Logs)"]
    Monolith --> Jaeger["Jaeger\n(OpenTelemetry Traces)"]
```

### Bounded Contexts & Modules

Each module is self-contained and organized into Clean Architecture layers (`Domain`, `Application`, `Infrastructure`, `Presentation`, `IntegrationEvents`):

| Module | PostgreSQL Schema | Responsibilities | Key Endpoints |
| :--- | :--- | :--- | :--- |
| **Users** | `users` | User registration, identity sync with Keycloak, profile management, and role/permission resolution | Register user, get profile, update profile |
| **Events** | `events` | Event lifecycle (draft, publish, reschedule, cancel), categories, ticket types, pricing, and search | CRUD events, categories, ticket types, publish/reschedule/cancel, search |
| **Ticketing** | `ticketing` | Atomic Redis shopping carts, time-bounded ticket reservations, 3-phase decoupled orders/payments, payment reconciliation, bounded-batch refunds, and ticket issuance/archiving | Cart operations, reserve/get/confirm/release reservations, create/get orders, tickets, payment reconciliation ops |
| **Attendance** | `attendance` | Attendee check-ins and real-time event attendance statistics | Check in attendee, get event statistics |
| **Audit** | `audit` | Append-only Event Sourcing store, optimistic concurrency (`ExpectedVersion`), cross-module audit trail, and rebuildable read projections | Append audit event, get stream/entity trail/summary, rebuild projections |

### Event-Driven Communication & Saga Orchestration

Cross-module workflows are coordinated purely through integration events so modules remain decoupled. For example, canceling a published event is orchestrated by `CancelEventSaga` (MassTransit state machine persisted in Redis):

```mermaid
sequenceDiagram
    participant E as Events Module
    participant S as CancelEventSaga
    participant T as Ticketing Module

    E->>S: EventCanceledIntegrationEvent
    S->>T: EventCancellationStartedIntegrationEvent
    par Refund Payments
        T-->>S: EventPaymentsRefundedIntegrationEvent
    and Archive Tickets
        T-->>S: EventTicketsArchivedIntegrationEvent
    end
    S->>E: EventCancellationCompletedIntegrationEvent
```

---

## Key Architectural Patterns & Features

- **Clean Architecture & Domain-Driven Design**: Rich domain entities, domain events, strongly typed `Error` & `Result<T>` primitives (no exception-driven control flow), and encapsulated aggregates.
- **CQRS with MediatR**: Explicit separation of Commands (EF Core write model) and Queries (Dapper read model) with cross-cutting pipeline behaviors for validation (`FluentValidation`), structured request logging (`Serilog`), and exception handling.
- **Transactional Outbox & Idempotent Inbox**: `InsertOutboxMessagesInterceptor` captures domain events atomically inside the same database transaction as state changes; Quartz.NET background jobs process Outbox and Inbox messages with consumer deduplication, capped exponential backoff + cryptographic jitter (`next_retry_at_utc`), versioned `IIntegrationEvent` contracts (`SchemaVersion`), and admin dead-letter inspection/replay/resolve endpoints (`/operations/messaging/*`).
- **Ticket Reservations & Decoupled Payment Orchestration**: Time-bounded `TicketReservation` holds acquire fail-fast `FOR UPDATE NOWAIT` inventory locks in a short DB transaction, execute external `IPaymentService` calls completely outside database locks/transactions, automatically expire abandoned holds (`ReleaseExpiredReservationsJob`), and track/retry failed compensating refunds via `PaymentReconciliation` (`ReconcilePaymentsJob` & `/operations/payments/reconciliations`).
- **Durable Distributed Idempotency & Atomic Redis Carts**: `IdempotencyFilter` (`X-Idempotency-Key` GUID header) uses PostgreSQL-backed `IIdempotencyStore` (`public.idempotency_requests`) with atomic lease claims, SHA-256 payload mismatch detection, concurrent duplicate coalescing, and Quartz expiry cleanup across `POST /orders`, `POST /reservations`, and `POST /reservations/{id}/confirm`. Shopping carts execute atomic Redis Lua scripts (`RedisCartStore`) enforcing available-quantity bounds without lost updates.
- **Query Performance & Stampede-Safe Caching**: Deterministic keyset cursor pagination (`CursorToken`) and composite PostgreSQL indexes for `GET /events/search`, batched ticket-type reads eliminating N+1 queries, bounded-batch event refunds & ticket archival, and single-flight `ICacheService.GetOrCreateAsync<T>` caching with synchronous write invalidation in `Events`.
- **Resilient Saga Orchestration**: `CancelEventSaga` schedules a configurable MassTransit timeout (`CancellationTimeout`), alerts via `EventCancellationTimedOutIntegrationEvent`, records duration/outcome metrics, and recovers gracefully on late completion events.
- **Automated Architecture, Contract & Property Testing**: Solution-wide and per-module `NetArchTest` suites, OpenAPI v1 route snapshots, IntegrationEvent schema contract snapshots, **FsCheck** property-based domain tests, **BenchmarkDotNet** hot-path benchmarks, **Stryker.NET** mutation testing config, and a **Toxiproxy** fault-injection Compose profile.
- **Permission-Based Authorization, Rate Limiting & Edge Hardening**: JWT Bearer authentication integrated with Keycloak, enriched via `IClaimsTransformation`, enforced per Minimal API endpoint with `PermissionAuthorizationHandler` (including `operations:messaging` admin endpoints), protected by configurable ASP.NET Core **Rate Limiting** (`429`), **OWASP Security Headers**, configurable **CORS**, **Correlation ID** propagation (`X-Correlation-Id` / `X-Trace-Id`), **Brotli/Gzip** response compression, and **API Versioning** (`X-Api-Version` / `?api-version=1`).
- **Pluggable Message Broker Transport**: Runs MassTransit In-Memory out of the box for fast local onboarding, or switches to **RabbitMQ** (`--profile rabbitmq`), **Azure Service Bus** (`MessageBroker:Transport=AzureServiceBus`), or **Apache Kafka** via MassTransit Rider (`--profile kafka`, `MessageBroker:Transport=Kafka`) via configuration with zero module code changes.
- **Event Sourcing & Audit Trail Module**: The `Audit` module demonstrates an append-only event store (`audit.stored_events`) with optimistic concurrency, rebuildable read projections (`audit.audit_entries`, `audit.entity_timelines`), and cross-module integration event consumers.
- **Opt-In Multi-Tenancy Isolation**: Configurable `TenantResolutionMiddleware` (JWT claim, `X-Tenant-Id` header, or subdomain), EF Core interceptors + Dapper connection factory decorator setting `app.current_tenant`, and fail-closed PostgreSQL Row-Level Security scripts (`deploy/database/rls-multi-tenancy.sql`).
- **.NET Aspire Orchestration & LGTM Observability**: Launch locally with `Evently.AppHost` (Aspire 17 Dashboard) or run the full **Grafana + Prometheus + Loki + Tempo + OpenTelemetry Collector** stack via `docker compose --profile observability up`.
- **Automated Load Testing & Zero-Downtime Migrations**: Runnable `k6` and `NBomber` load suites with shared regression baselines (`test/load/k6/baselines.json`), plus self-contained EF Core migration bundles (`scripts/build-migration-bundles.*`, `Dockerfile.migrations`) executed as a Helm `pre-install,pre-upgrade` hook Job.
- **Central Package Management & Strict Static Analysis**: All NuGet versions are centrally managed in `Directory.Packages.props` (with transitive security pinning and permissive OSS-licensed dependencies), alongside `TreatWarningsAsErrors`, `EnforceCodeStyleInBuild`, `.editorconfig`, `SonarAnalyzer.CSharp`, and GitHub **CodeQL** scanning.

---

## Tech Stack

| Category | Technologies |
| :--- | :--- |
| **Framework & Language** | .NET 11, C# 15, ASP.NET Core Minimal APIs, Native OpenAPI + Scalar + Swagger UI, API Versioning, Rate Limiting, Brotli/Gzip Compression |
| **Data Access** | PostgreSQL, Entity Framework Core 11 (writes), Dapper (reads), Redis (distributed cache) |
| **Messaging & Scheduling** | MassTransit (In-Memory, RabbitMQ, Azure Service Bus, or Apache Kafka Rider + Redis Saga Repository), Quartz.NET, MediatR |
| **Validation & Mapping** | FluentValidation, Scrutor |
| **Auth & Security** | Keycloak (OAuth2 / OIDC), ASP.NET Core JWT Bearer, Custom Permission Policies, Opt-In Multi-Tenancy RLS, OWASP Security Headers, CodeQL |
| **Observability** | .NET Aspire Dashboard, OpenTelemetry Tracing & Metrics, Grafana + Prometheus + Loki + Tempo + OTel Collector (LGTM profile), Jaeger, Serilog, Seq, Kubernetes Health Checks |
| **Testing & Quality** | xUnit, NetArchTest, Testcontainers (PostgreSQL, Redis, Keycloak), FsCheck, BenchmarkDotNet, Stryker.NET, Toxiproxy, k6, NBomber, FluentAssertions, Bogus, NSubstitute, Coverlet, SonarAnalyzer.CSharp |

---

## Project Structure

```text
Evently/
├── .files/                         # Keycloak realm export (evently-realm-export.json)
├── .github/                        # CI, CodeQL, Release, Dependabot, Issue & PR templates
├── deploy/
│   ├── database/                   # Opt-in PostgreSQL Row-Level Security (RLS) multi-tenancy script
│   ├── helm/evently/               # Production Helm chart (Deployment, HPA, PDB, Ingress, Migration Hook Job)
│   ├── kubernetes/                 # Hardened Kustomize manifests (Deployment, HPA, PDB, NetworkPolicy)
│   └── observability/              # Grafana, Prometheus, Loki, Tempo & OpenTelemetry Collector configs
├── docs/                           # Architecture guide & 17 ADRs (docs/adr/)
├── scripts/                        # Module scaffolding (new-module.*) & EF Core migration bundle builders
├── src/
│   ├── API/
│   │   └── Evently.Api/            # Composition root, middleware, health checks, Dockerfile & Dockerfile.migrations
│   ├── Aspire/                     # .NET Aspire 17 orchestration & ServiceDefaults
│   │   ├── Evently.AppHost/
│   │   └── Evently.ServiceDefaults/
│   ├── Common/                     # Shared building blocks (no domain logic; Multi-Tenancy, Kafka Rider, Outbox)
│   │   ├── Evently.Common.Domain/
│   │   ├── Evently.Common.Application/
│   │   ├── Evently.Common.Infrastructure/
│   │   └── Evently.Common.Presentation/
│   └── Modules/
│       ├── Users/                  # Domain, Application, Infrastructure, Presentation, IntegrationEvents + Unit/Arch/Integration Tests
│       ├── Events/                 # Domain, Application, Infrastructure, Presentation, IntegrationEvents + Unit/Arch/Integration Tests
│       ├── Ticketing/              # Domain, Application, Infrastructure, Presentation, IntegrationEvents + Unit/Arch/Integration Tests
│       ├── Attendance/             # Domain, Application, Infrastructure, Presentation, IntegrationEvents + Unit/Arch/Integration Tests
│       └── Audit/                  # Event Sourcing & Audit Trail module + Unit & Architecture Tests
├── test/
│   ├── Evently.Api.UnitTests/      # API middleware, OpenAPI & IntegrationEvent contract snapshot tests
│   ├── Evently.ArchitectureTests/  # Cross-module & Common kernel boundary tests
│   ├── Evently.Benchmarks/         # BenchmarkDotNet hot-path microbenchmarks
│   ├── Evently.Common.UnitTests/   # Shared kernel (Result, Entity, Cache, Multi-Tenancy, Kafka, Idempotency, Retry, Cursor) tests
│   ├── Evently.IntegrationTests/   # End-to-end cross-module & dead-letter operations integration tests
│   ├── Evently.LoadTests/          # NBomber .NET 11 load scenarios & baseline evaluator tests
│   └── load/                       # k6 smoke/load/stress/spike profiles, shared baselines.json & regression CLI
├── Directory.Build.props           # Shared SDK, nullable, analyzer, and warnings-as-errors settings
├── Directory.Packages.props        # Central Package Management & transitive security pins
├── docker-compose.yml              # Local stack (includes Kafka & LGTM observability profiles)
├── docker-compose.fault-injection.yml # Shopify Toxiproxy chaos/fault-injection compose profile
├── docker-compose.kafka.yml        # Apache Kafka (KRaft) + Kafka UI compose profile
├── docker-compose.observability.yml# Grafana + Prometheus + Loki + Tempo + OTel Collector compose profile
├── docker-compose.prod.yml         # Production compose override with env-var secret injection
├── stryker-config.json             # Stryker.NET mutation testing configuration
├── Evently.CI.slnf                 # Cross-platform CLI/CI solution filter (52 projects)
└── Evently.sln                     # Visual Studio solution file
```

---

## Scaffolding a New Module

Evently includes cross-platform scaffolding scripts so you can generate a complete, architecture-test-compliant Clean Architecture module (`Domain`, `Application`, `IntegrationEvents`, `Presentation`, `Infrastructure`, `UnitTests`, `ArchitectureTests`) wired into `Evently.sln` and `Evently.CI.slnf` in a single command:

```powershell
# PowerShell (Windows / macOS / Linux)
./scripts/new-module.ps1 -Name Notifications
```

```bash
# Bash (macOS / Linux)
./scripts/new-module.sh Notifications
```

---

## Getting Started

### Prerequisites

- [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (required for running infrastructure containers and integration tests)
- Optional: Visual Studio 2022, JetBrains Rider, or VS Code with C# Dev Kit

### Run with Docker Compose (Recommended)

The fastest way to launch the entire system (API + PostgreSQL + Keycloak + Redis + Seq + Jaeger) is with Docker Compose:

```bash
git clone https://github.com/ahmed-esmail/evently.git
cd evently
docker compose up --build

# Or launch with optional broker / LGTM observability profiles:
docker compose --profile rabbitmq up --build
docker compose --profile kafka up --build
docker compose --profile observability up --build
```

For production-style deployments using environment-variable secret injection, see `docker-compose.prod.yml` and `.env.example`.

In `Development` mode, `Evently.Api` automatically applies EF Core migrations for all five modules on startup and imports the Keycloak realm from `.files/evently-realm-export.json`.

### Run with .NET Aspire AppHost

For a single-command local developer experience with the built-in Aspire telemetry dashboard (PostgreSQL, Redis, Keycloak with realm import, Seq, and `Evently.Api`):

```bash
dotnet run --project src/Aspire/Evently.AppHost/Evently.AppHost.csproj
```

### Run Locally with .NET CLI

If you prefer running the API directly on your host while keeping infrastructure in Docker:

```bash
# 1. Start infrastructure services only
docker compose up -d evently.database evently.identity evently.redis evently.seq evently.jaeger

# 2. Restore and build the solution (use Evently.CI.slnf on CLI/Linux to skip Visual Studio's docker-compose.dcproj)
dotnet restore Evently.CI.slnf
dotnet build Evently.CI.slnf

# 3. Run the API
dotnet run --project src/API/Evently.Api/Evently.Api.csproj
```

> **Note:** When running `Evently.Api` outside Docker, update the connection strings and service hostnames in `appsettings.Development.json` (or user secrets) from container names (`evently.database`, `evently.redis`, `evently.identity`) to `localhost`.

### Deploy to Kubernetes / Helm

Evently ships with both hardened Kustomize manifests (`deploy/kubernetes/`) and a parameterized Helm chart (`deploy/helm/evently/`), both linted and rendered continuously in CI:

```bash
# Option 1: Deploy with Helm (recommended, with automated pre-upgrade EF Core migration hook)
helm upgrade --install evently deploy/helm/evently \
  --namespace evently --create-namespace \
  --set existingSecretName=evently-api-secrets \
  --set config.messageBrokerTransport=AzureServiceBus \
  --set migrations.enabled=true

# Build self-contained EF Core migration bundles locally or in CI:
./scripts/build-migration-bundles.sh --runtime linux-x64

# Option 2: Render and apply raw Kustomize manifests
kubectl apply -k deploy/kubernetes
```

> Copy `deploy/kubernetes/secret.example.yaml` (or use External Secrets Operator / Sealed Secrets) to supply PostgreSQL, Redis, Keycloak, and RabbitMQ / Azure Service Bus credentials in your cluster.

### Local Service Endpoints

| Service | URL | Notes |
| :--- | :--- | :--- |
| **Evently API (HTTP)** | `http://localhost:5000` | Scalar API Reference at `/scalar/v1`, Swagger UI at `/swagger`, OpenAPI JSON at `/openapi/v1.json` |
| **Evently API (HTTPS)** | `https://localhost:5001` | Health checks at `/health`, `/health/live`, and `/health/ready` |
| **Keycloak Admin Console** | `http://localhost:18080` | Dev credentials: `admin` / `admin` (realm: `evently`) |
| **Seq (Logs)** | `http://localhost:8081` | Structured request & background job logs |
| **Jaeger UI (Traces)** | `http://localhost:16686` | Distributed OpenTelemetry traces across modules |
| **Grafana (LGTM Observability)** | `http://localhost:3000` | Enabled via `--profile observability` (`admin` / `admin`); pre-provisioned Evently dashboard |
| **Prometheus (Metrics)** | `http://localhost:9090` | Enabled via `--profile observability`; scrapes OTel Collector + SLO alert rules |
| **Loki (Logs) & Tempo (Traces)** | `http://localhost:3100` / `:3200` | Enabled via `--profile observability`; correlated in Grafana |
| **RabbitMQ UI (Optional)** | `http://localhost:15672` | Enabled via `--profile rabbitmq` (`guest` / `guest`) |
| **Kafka UI (Optional)** | `http://localhost:8085` | Enabled via `--profile kafka` (KRaft broker on `localhost:9092`) |
| **PostgreSQL** | `localhost:5432` | Database `evently` (`postgres` / `postgres`) |
| **Redis** | `localhost:6379` | Distributed cache & MassTransit Saga state |

### API Exploration & Postman Collections

Two ready-to-import Postman collections and an HTTP scratch file are included in the repository:

- `Evently_V_2_1.postman_collection.json` (latest)
- `Evently_V_2.postman_collection.json`
- `src/API/Evently.Api/Evently.Api.http`

---

## Testing & Architecture Enforcement

Evently uses a three-tier automated testing strategy:

1. **Unit, Property & Contract Tests** — Fast, isolated domain, shared-kernel, middleware, **FsCheck** property-based invariant tests, **OpenAPI v1 route snapshots**, and **IntegrationEvent contract snapshots** (`*.UnitTests`, `Evently.Common.UnitTests`, `Evently.Api.UnitTests`).
2. **Architecture Tests** — `NetArchTest` rules verifying strict module isolation and Clean Architecture layer dependencies (`Evently.ArchitectureTests` + per-module `*.ArchitectureTests`).
3. **Integration, Fault-Injection & Benchmark Suites** — Real end-to-end, high-contention, concurrency, and DLQ recovery tests powered by **Testcontainers** (`Evently.IntegrationTests` + per-module `*.IntegrationTests`), **BenchmarkDotNet** (`test/Evently.Benchmarks`), **Stryker.NET** (`stryker-config.json`), and **Toxiproxy** (`docker-compose.fault-injection.yml`).

```bash
# Run all Unit Tests and Architecture Tests (no Docker required)
dotnet test Evently.CI.slnf --filter "FullyQualifiedName~UnitTests|FullyQualifiedName~ArchitectureTests"

# Run the cross-module Architecture Tests specifically
dotnet test test/Evently.ArchitectureTests/Evently.ArchitectureTests.csproj

# Run Integration Tests (requires Docker running)
dotnet test test/Evently.IntegrationTests/Evently.IntegrationTests.csproj

# Run NBomber Baseline Unit Tests & k6 Load Suite (see test/load/README.md)
dotnet test test/Evently.LoadTests/Evently.LoadTests.csproj --filter "Category!=Load"
k6 run test/load/k6/smoke.js
```

---

## Roadmap

Planned improvements and open areas where community contributions are welcome:

### Completed Milestones

- [x] Upgrade target framework & dependencies to **.NET 10 LTS** with Central Package Management (`Directory.Packages.props`)
- [x] Add built-in **API Rate Limiting**, **Security Headers**, **Correlation IDs**, **Idempotency Keys**, **API Versioning**, and **Scalar / Native OpenAPI** documentation
- [x] Add **OpenTelemetry Metrics**, **Kubernetes Liveness/Readiness probes**, **code coverage reporting**, **Docker build verification**, and **CodeQL** security scanning in CI
- [x] Add **RabbitMQ** and **Azure Service Bus** transport profiles alongside MassTransit In-Memory, plus a **production Compose override**
- [x] Add a **module scaffolding CLI** (`scripts/new-module.ps1` / `scripts/new-module.sh`), **Common/API unit tests**, **OpenAPI v1 contract & route snapshot tests**, and **10 Architecture Decision Records** (`docs/adr/`)
- [x] Add hardened **Kubernetes Kustomize manifests** (`deploy/kubernetes/`) and a **Helm chart** (`deploy/helm/evently/`) with automated CI validation
- [x] Add **.NET Aspire AppHost** orchestration project (`src/Aspire/Evently.AppHost`) and `Evently.ServiceDefaults` for streamlined local development and telemetry dashboard
- [x] Add **Apache Kafka** (MassTransit Rider) transport profile (`docker-compose.kafka.yml`, ADR 0012) for high-throughput event streaming scenarios
- [x] Add an **Event Sourcing & Audit Trail** reference module (`src/Modules/Audit/`, schema `audit`, ADR 0014) with append-only event store and rebuildable read projections
- [x] Add an opt-in **Multi-Tenancy** isolation layer (`TenantResolutionMiddleware` + EF Core/Dapper session propagation + PostgreSQL RLS script `deploy/database/rls-multi-tenancy.sql`, ADR 0011)
- [x] Add an automated **load & stress testing suite** (`test/load/k6/` + `test/Evently.LoadTests/` NBomber) with shared performance regression baselines and GitHub Actions workflow
- [x] Add a **Grafana + Prometheus + Loki + Tempo + OpenTelemetry Collector** observability Docker Compose profile (`docker-compose.observability.yml`, `deploy/observability/`) alongside Seq and Jaeger
- [x] Add automated **EF Core migration bundle** generation (`scripts/build-migration-bundles.*`, `Dockerfile.migrations`) and a `pre-install,pre-upgrade` migration hook Job in the Helm chart
- [x] Add **durable PostgreSQL idempotency**, **atomic Redis Lua shopping carts**, **exponential backoff + jitter** for Outbox/Inbox messaging, **`CancelEventSaga` timeout & recovery**, and **versioned `IIntegrationEvent` contracts** (ADR 0015)
- [x] Add **time-bounded `TicketReservation` holds**, **3-phase decoupled payment orchestration** (external charges outside DB locks), automatic expiration, and **payment reconciliation** (ADR 0016)
- [x] Add **keyset cursor pagination** for `SearchEvents`, composite/partial DB indexes, N+1 query elimination, bounded-batch event refunds & ticket archival, and **stampede-safe caching** with synchronous invalidation (ADR 0017)
- [x] Add **domain business KPI OpenTelemetry meters**, **Grafana business dashboard**, **Prometheus business SLO alerts**, and **dead-letter/backlog & payment reconciliation operational endpoints** (ADR 0017)
- [x] Add **FsCheck property-based tests**, **IntegrationEvent contract snapshots**, **BenchmarkDotNet** hot-path suite, **Stryker.NET** mutation config, **Toxiproxy** fault-injection profile, and automated CI + nightly verification workflows

---

## Contributing

Contributions of all kinds — bug fixes, architectural improvements, tests, documentation, and issue triage — are warmly welcomed!

Please read our [Contributing Guide](CONTRIBUTING.md) and [Code of Conduct](CODE_OF_CONDUCT.md) before opening a pull request.

---

## Security

If you discover a security vulnerability, please **do not** open a public issue. Follow the responsible disclosure process in [SECURITY.md](SECURITY.md).

---

## License

This project is open-source software licensed under the [MIT License](LICENSE).
