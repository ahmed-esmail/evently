# Evently — .NET Modular Monolith Reference Application

[![CI](https://github.com/ahmed-esmail/evently/actions/workflows/ci.yml/badge.svg)](https://github.com/ahmed-esmail/evently/actions/workflows/ci.yml)
[![CodeQL](https://github.com/ahmed-esmail/evently/actions/workflows/codeql.yml/badge.svg)](https://github.com/ahmed-esmail/evently/actions/workflows/codeql.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![.NET 10 LTS](https://img.shields.io/badge/.NET-10.0%20LTS-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![PRs Welcome](https://img.shields.io/badge/PRs-welcome-brightgreen.svg)](CONTRIBUTING.md)

**Evently** is an open-source reference application and starter kit demonstrating how to design, build, test, and operate a production-grade **Modular Monolith** in **.NET 10 LTS** using **Clean Architecture**, **Domain-Driven Design (DDD)**, **CQRS**, **Event-Driven Messaging**, and **automated architecture enforcement**.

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

- **Strict Module Isolation**: Four independent domain modules (`Users`, `Events`, `Ticketing`, `Attendance`) that never reference each other's internals — enforced automatically by `NetArchTest` rules in CI.
- **Logical Data Isolation**: Each module owns its own PostgreSQL schema (`users`, `events`, `ticketing`, `attendance`) and EF Core `DbContext`.
- **Reliable Cross-Module Messaging**: Modules communicate asynchronously through strongly typed `IntegrationEvents` backed by **Transactional Outbox**, **Idempotent Inbox**, **Quartz.NET** background processors, and **MassTransit** (including a Redis-persisted Saga state machine for distributed event cancellation).
- **Production Observability, Resilience & Security**: Built-in **Keycloak** OAuth2/OIDC authentication with permission-based authorization, ASP.NET Core **Rate Limiting**, **Idempotency Keys** (`X-Idempotency-Key`), **API Versioning**, **Security Headers**, **Correlation ID** propagation, **Brotli/Gzip** compression, **OpenTelemetry** tracing & metrics exported via OTLP, **Serilog** structured logging exported to **Seq**, and Kubernetes-ready **Liveness/Readiness Health Checks**.

For a deeper technical walkthrough, see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and our [Architecture Decision Records (ADRs)](docs/adr/README.md).

---

## Architecture Overview

```mermaid
flowchart TB
    Client["HTTP Clients / Swagger / Postman"] --> API["Evently.Api (Composition Root & Minimal APIs)"]

    subgraph Monolith["Evently Modular Monolith (.NET 10 LTS)"]
        API --> Users["Users Module\n(schema: users)"]
        API --> Events["Events Module\n(schema: events)"]
        API --> Ticketing["Ticketing Module\n(schema: ticketing)"]
        API --> Attendance["Attendance Module\n(schema: attendance)"]

        Users <-->|"Integration Events\n(MassTransit + Outbox/Inbox)"| Bus["In-Memory Event Bus\n& Redis Saga Store"]
        Events <-->|"Integration Events\n& CancelEventSaga"| Bus
        Ticketing <-->|"Integration Events"| Bus
        Attendance <-->|"Integration Events"| Bus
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
| **Ticketing** | `ticketing` | Shopping carts, order placement, payments/refunds, ticket issuance, and ticket archiving | Cart operations, create/get orders, get tickets by ID/code/order |
| **Attendance** | `attendance` | Attendee check-ins and real-time event attendance statistics | Check in attendee, get event statistics |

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
- **Transactional Outbox & Idempotent Inbox**: `InsertOutboxMessagesInterceptor` captures domain events atomically inside the same database transaction as state changes; Quartz.NET background jobs process Outbox and Inbox messages with consumer deduplication.
- **Automated Architecture Tests**: Solution-wide and per-module `NetArchTest` suites prevent illegal cross-module dependencies and enforce layer/naming conventions.
- **Permission-Based Authorization, Rate Limiting & Edge Hardening**: JWT Bearer authentication integrated with Keycloak, enriched via `IClaimsTransformation`, enforced per Minimal API endpoint with `PermissionAuthorizationHandler`, protected by configurable ASP.NET Core **Rate Limiting** (`429`), **OWASP Security Headers**, configurable **CORS**, **Correlation ID** propagation (`X-Correlation-Id` / `X-Trace-Id`), **Brotli/Gzip** response compression, and **API Versioning** (`X-Api-Version` / `?api-version=1`).
- **Idempotent Write Endpoints**: Reusable `IdempotencyFilter` (`X-Idempotency-Key` GUID header) backed by `ICacheService` replays cached 2xx responses with `X-Idempotent-Replayed: true` (wired to `POST /orders`).
- **Pluggable Message Broker Transport**: Runs MassTransit In-Memory out of the box for fast local onboarding, or switches to **RabbitMQ** (`MessageBroker:Transport=RabbitMQ` + `docker compose --profile rabbitmq up`) or **Azure Service Bus** (`MessageBroker:Transport=AzureServiceBus`) via configuration with zero module code changes.
- **Central Package Management & Strict Static Analysis**: All NuGet versions are centrally managed in `Directory.Packages.props` (with transitive security pinning and permissive OSS-licensed dependencies), alongside `TreatWarningsAsErrors`, `EnforceCodeStyleInBuild`, `.editorconfig`, `SonarAnalyzer.CSharp`, and GitHub **CodeQL** scanning.

---

## Tech Stack

| Category | Technologies |
| :--- | :--- |
| **Framework & Language** | .NET 10 LTS, C# 14, ASP.NET Core Minimal APIs, Native OpenAPI + Scalar + Swagger UI, API Versioning, Rate Limiting, Brotli/Gzip Compression |
| **Data Access** | PostgreSQL, Entity Framework Core 10 (writes), Dapper (reads), Redis (distributed cache) |
| **Messaging & Scheduling** | MassTransit (In-Memory, RabbitMQ, or Azure Service Bus + Redis Saga Repository), Quartz.NET, MediatR |
| **Validation & Mapping** | FluentValidation, Scrutor |
| **Auth & Security** | Keycloak (OAuth2 / OIDC), ASP.NET Core JWT Bearer, Custom Permission Policies, OWASP Security Headers, CodeQL |
| **Observability** | OpenTelemetry Tracing & Metrics (ASP.NET Core, EF Core, Npgsql, Redis, Runtime, HttpClient, MassTransit), Jaeger, Serilog, Seq, Kubernetes Liveness/Readiness Health Checks |
| **Testing & Quality** | xUnit, NetArchTest, Testcontainers (PostgreSQL, Redis, Keycloak), FluentAssertions, Bogus, NSubstitute, Coverlet, SonarAnalyzer.CSharp |

---

## Project Structure

```text
Evently/
├── .files/                         # Keycloak realm export (evently-realm-export.json)
├── .github/                        # CI, CodeQL, Release, Dependabot, Issue & PR templates
├── deploy/
│   ├── helm/evently/               # Production Helm chart (Deployment, HPA, PDB, Ingress, ConfigMap)
│   └── kubernetes/                 # Hardened Kustomize manifests (Deployment, HPA, PDB, NetworkPolicy)
├── docs/                           # Architecture guide & 10 ADRs (docs/adr/)
├── scripts/                        # Module scaffolding scripts (new-module.ps1 / new-module.sh)
├── src/
│   ├── API/
│   │   └── Evently.Api/            # Composition root, middleware, health checks, module configs
│   ├── Common/                     # Shared building blocks (no domain logic)
│   │   ├── Evently.Common.Domain/
│   │   ├── Evently.Common.Application/
│   │   ├── Evently.Common.Infrastructure/
│   │   └── Evently.Common.Presentation/
│   └── Modules/
│       ├── Users/                  # Domain, Application, Infrastructure, Presentation, IntegrationEvents + Unit/Arch/Integration Tests
│       ├── Events/                 # Domain, Application, Infrastructure, Presentation, IntegrationEvents + Unit/Arch/Integration Tests
│       ├── Ticketing/              # Domain, Application, Infrastructure, Presentation, IntegrationEvents + Unit/Arch/Integration Tests
│       └── Attendance/             # Domain, Application, Infrastructure, Presentation, IntegrationEvents + Unit/Arch/Integration Tests
├── test/
│   ├── Evently.Api.UnitTests/      # API middleware & error handler unit tests
│   ├── Evently.ArchitectureTests/  # Cross-module & Common kernel boundary tests
│   ├── Evently.Common.UnitTests/   # Shared kernel (Result, Entity, Cache, Idempotency, ApiResults) tests
│   └── Evently.IntegrationTests/   # End-to-end cross-module integration tests
├── Directory.Build.props           # Shared SDK, nullable, analyzer, and warnings-as-errors settings
├── Directory.Packages.props        # Central Package Management & transitive security pins
├── docker-compose.yml              # Local stack (API, Postgres, Keycloak, Redis, Seq, Jaeger, optional RabbitMQ)
├── docker-compose.prod.yml         # Production compose override with env-var secret injection
├── Evently.CI.slnf                 # Cross-platform CLI/CI solution filter (41 projects)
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

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (required for running infrastructure containers and integration tests)
- Optional: Visual Studio 2022, JetBrains Rider, or VS Code with C# Dev Kit

### Run with Docker Compose (Recommended)

The fastest way to launch the entire system (API + PostgreSQL + Keycloak + Redis + Seq + Jaeger) is with Docker Compose:

```bash
git clone https://github.com/ahmed-esmail/evently.git
cd evently
docker compose up --build

# Or launch with the optional RabbitMQ broker profile:
docker compose --profile rabbitmq up --build
```

For production-style deployments using environment-variable secret injection, see `docker-compose.prod.yml` and `.env.example`.

In `Development` mode, `Evently.Api` automatically applies EF Core migrations for all four modules on startup and imports the Keycloak realm from `.files/evently-realm-export.json`.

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
# Option 1: Deploy with Helm (recommended)
helm upgrade --install evently deploy/helm/evently \
  --namespace evently --create-namespace \
  --set existingSecretName=evently-api-secrets \
  --set config.messageBrokerTransport=AzureServiceBus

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
| **RabbitMQ UI (Optional)** | `http://localhost:15672` | Enabled via `--profile rabbitmq` (`guest` / `guest`) |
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

1. **Unit & OpenAPI Contract Tests** — Fast, isolated domain, shared-kernel, middleware, and in-memory **OpenAPI v1 route snapshot** tests (`*.UnitTests`, `Evently.Common.UnitTests`, `Evently.Api.UnitTests`).
2. **Architecture Tests** — `NetArchTest` rules verifying strict module isolation and Clean Architecture layer dependencies (`Evently.ArchitectureTests` + per-module `*.ArchitectureTests`).
3. **Integration Tests** — Real end-to-end tests powered by **Testcontainers** spinning up ephemeral PostgreSQL, Redis, and Keycloak containers (`Evently.IntegrationTests` + per-module `*.IntegrationTests`).

```bash
# Run all Unit Tests and Architecture Tests (no Docker required)
dotnet test Evently.CI.slnf --filter "FullyQualifiedName~UnitTests|FullyQualifiedName~ArchitectureTests"

# Run the cross-module Architecture Tests specifically
dotnet test test/Evently.ArchitectureTests/Evently.ArchitectureTests.csproj

# Run Integration Tests (requires Docker running)
dotnet test test/Evently.IntegrationTests/Evently.IntegrationTests.csproj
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

### Next-Horizon Roadmap (Contributions Welcome)

- [ ] Add **.NET Aspire AppHost** orchestration project for streamlined local development and telemetry dashboard
- [ ] Add **Apache Kafka** (MassTransit Rider) transport profile for high-throughput event streaming scenarios
- [ ] Add an **Event Sourcing & Audit Trail** reference module (append-only event store + read projections)
- [ ] Add a **Multi-Tenancy** isolation example (tenant resolution middleware + PostgreSQL row-level security)
- [ ] Add an automated **load & stress testing suite** (`k6` / `NBomber`) with performance regression baselines
- [ ] Add a **Grafana + Prometheus + Loki + Tempo** observability Docker Compose profile alongside Seq and Jaeger
- [ ] Add automated **EF Core migration bundle** generation and a pre-upgrade migration hook job in the Helm chart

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
