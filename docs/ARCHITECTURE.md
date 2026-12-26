# Evently Architecture Guide

This document explains the architectural principles, module boundaries, messaging patterns, and operational design choices behind **Evently**.

---

## 1. Architectural Style: Modular Monolith

Evently runs as a single ASP.NET Core application (`Evently.Api`) with five autonomous business modules.

- **Users** — Identity registration, profile lifecycle, roles, and permissions.
- **Events** — Event creation, categorization, ticket type definitions, publishing, rescheduling, search, and cancellation.
- **Ticketing** — Shopping carts, orders, payment processing, refunds, and ticket issuance/archiving.
- **Attendance** — Attendee check-in validation and event attendance statistics.
- **Audit** — Records business events and builds audit entries and entity timelines.

### Design Rules

1. **No Direct Cross-Module Project References**: A module's `Domain`, `Application`, `Infrastructure`, and `Presentation` projects may **never** reference another module's internal assemblies.
2. **Contract-Only Sharing via `IntegrationEvents`**: The only cross-module dependency allowed is referencing another module's `*.IntegrationEvents` project to subscribe to published events.
3. **Shared Kernel Contains Zero Domain Logic**: `Evently.Common.*` provides only technical abstractions (`Entity`, `Result`, `ICommand`, `IQuery`, `IEventBus`, `ICacheService`, Outbox/Inbox primitives, authentication/authorization plumbing).
4. **Enforced by Code, Not Just Convention**: `test/Evently.ArchitectureTests/Layers/ModuleTests.cs` and each module's `*.ArchitectureTests` project fail the build if any illegal cross-module or cross-layer dependency is introduced.

---

## 2. Internal Module Layering (Clean Architecture)

Every module mirrors the same internal structure so developers can navigate any bounded context predictably:

```mermaid
flowchart LR
    Presentation["Presentation\n(Minimal API Endpoints,\nIntegration Event Handlers,\nSagas)"] --> Application["Application\n(CQRS Commands/Queries,\nValidators, Domain Event Handlers)"]
    Infrastructure["Infrastructure\n(EF Core DbContext, Repositories,\nOutbox/Inbox Quartz Jobs, DI)"] --> Application
    Infrastructure --> Presentation
    Application --> Domain["Domain\n(Entities, Value Objects,\nDomain Events, Errors, Rules)"]
    Presentation --> IntegrationEvents["IntegrationEvents\n(Public Async Contracts)"]
    Application --> IntegrationEvents
```

- **Domain**: Pure C# business rules and invariants. No references to EF Core, ASP.NET Core, or external infrastructure.
- **Application**: Use cases expressed as `ICommand` / `IQuery` handlers via MediatR. Cross-cutting concerns run as MediatR pipeline behaviors in order:
  1. `ExceptionHandlingPipelineBehavior`
  2. `RequestLoggingPipelineBehavior`
  3. `ValidationPipelineBehavior` (FluentValidation)
- **Infrastructure** owns persistence, the PostgreSQL schema, MassTransit consumers, and registration of the module's inbox and outbox jobs.
- **Presentation** contains Minimal API endpoints implementing `IEndpoint`, permission constants, and integration event handlers.
- **IntegrationEvents**: Immutable public event contracts published across module boundaries.

### Order lifecycle

Ticketing accepts items only while an order is `Pending`. Each item captures its price and currency at checkout. Quantities are positive whole numbers. Starting payment freezes the order and returns the total to charge.

| From | Allowed next states | Condition |
| --- | --- | --- |
| Pending | PaymentPending | The order contains at least one item. |
| Pending | Canceled, Expired | Payment has not started. |
| PaymentPending | Paid | The gateway returns a transaction identifier and the exact amount and currency. |
| PaymentPending | PaymentFailed | The payment attempt failed. |
| Paid, PartiallyRefunded | PartiallyRefunded, Refunded | The cumulative refund across all payments is positive and at most the order total. |

The current synchronous checkout commits a paid order and its payment together. A failed checkout rolls back. Expiration, cancellation of pending orders, and payment failure are domain transitions without a background reservation workflow.

Ticket issuance is tracked separately by `TicketsIssued`. An order can receive tickets once while paid or partially refunded. If cancellation wins the race with issuance, only active events receive tickets. A delayed issuance command for a fully refunded order creates no tickets. A refund after issuance preserves the issuance history.

Refunds lock payment rows first, then order rows in a consistent order. Manual refunds read sibling payment balances after locking the order. This keeps concurrent refunds on split payments from leaving a fully refunded order marked as partially refunded.

Existing order status numbers and database columns are unchanged. Deployments with historical refunds should reconcile the order status against payment balances before replaying old issuance messages.

---

## 3. Data Architecture & Schema Isolation

All modules share a single PostgreSQL database instance in development, but each module owns an isolated **database schema** and its own `DbContext` + EF Core migration history:

| Module | Schema | `DbContext` |
| :--- | :--- | :--- |
| Users | `users` | `UsersDbContext` |
| Events | `events` | `EventsDbContext` |
| Ticketing | `ticketing` | `TicketingDbContext` |
| Attendance | `attendance` | `AttendanceDbContext` |
| Audit | `audit` | `AuditDbContext` |

**Read/Write Separation (CQRS)**:
- **Commands** mutate aggregate state through EF Core repositories and `IUnitOfWork`.
- **Queries** bypass EF Core change tracking and query PostgreSQL directly via **Dapper** using `IDbConnectionFactory`, projecting flat DTOs optimized for the API response.

Because schemas are strictly isolated per module, extracting any module into a standalone microservice later requires moving only its schema and switching MassTransit from `UsingInMemory` to a distributed broker (such as RabbitMQ or Azure Service Bus).

---

## 4. Reliable Messaging: Transactional Outbox & Idempotent Inbox

Each module calls `AddModuleMessaging` with its configuration section, schema, Application assembly and Presentation assembly. All ten Quartz jobs use `ProcessMessagesJob` in `Evently.Common.Infrastructure.Messaging`. Each keeps its original Quartz identity and independent `IntervalInSeconds` and `BatchSize` settings under `Inbox` and `Outbox` in `modules.<name>.json`.

### Outbox Pattern (Publishing)
1. Domain aggregates raise `IDomainEvent` instances during command execution.
2. When `DbContext.SaveChangesAsync` runs, `InsertOutboxMessagesInterceptor` serializes all raised domain events into the module's `outbox_messages` table **inside the same database transaction**.
3. The outbox job dispatches each event to matching `IDomainEventHandler<T>` implementations in the module's Application assembly. It records each successful handler in `outbox_message_consumers`.

### Inbox Pattern (Consuming)
1. Each subscribing module registers its own MassTransit consumers. The shared `InboxConsumer<T>` inserts events into that module's `inbox_messages` and ignores duplicate message IDs.
2. The inbox job invokes matching `IIntegrationEventHandler<T>` implementations in the module's Presentation assembly and records completion in `inbox_message_consumers`.

### Retries and handler completion

Each job locks a batch of pending rows with `FOR UPDATE SKIP LOCKED` and creates a separate dependency injection scope per message. A failure leaves the message pending for the next poll. After three failed attempts, the job marks the message processed and stores the dead-letter error.

On retry, the dispatcher skips completed handlers by event ID and handler class name within the module's schema. Completion records commit separately from the batch, so they survive a batch rollback. A crash between a business operation and its completion record can still cause that operation to run again. Handlers must tolerate repeated delivery.

### Saga Orchestration (`CancelEventSaga`)
Long-running cross-module processes use MassTransit state machines. `CancelEventSaga` (in `Evently.Modules.Events.Presentation`) coordinates event cancellation across `Events` and `Ticketing`:
1. Starts on `EventCanceledIntegrationEvent` and publishes `EventCancellationStartedIntegrationEvent`.
2. Persists saga state in **Redis** (`MassTransit.Redis`).
3. Waits for both `EventPaymentsRefundedIntegrationEvent` and `EventTicketsArchivedIntegrationEvent` (in either order) via a MassTransit `CompositeEvent`.
4. Publishes `EventCancellationCompletedIntegrationEvent` and finalizes.

---

## 5. Security: Authentication & Permission-Based Authorization

- **Identity Provider**: Keycloak (`evently` realm preconfigured in `.files/evently-realm-export.json`).
- **Authentication**: ASP.NET Core JWT Bearer validation configured in `Evently.Common.Infrastructure.Authentication`.
- **Authorization**: `CustomClaimsTransformation` resolves a user's fine-grained permissions (cached via `IPermissionService` / Redis) and attaches them as claims. Endpoints declare `.RequireAuthorization(Permissions.<Name>)`, enforced by `PermissionAuthorizationPolicyProvider` and `PermissionAuthorizationHandler`.
- **Edge Hardening**:
  - `RateLimitingExtensions`: Partitioned fixed-window ASP.NET Core rate limiter per authenticated user or client IP (bypassing `/health*`), returning standardized RFC 7807 `429 Too Many Requests` responses with `Retry-After` headers.
  - `SecurityHeadersMiddleware` & `CorsExtensions`: OWASP defense-in-depth HTTP headers (`nosniff`, `DENY`, `Referrer-Policy`, `Permissions-Policy`) and configuration-driven CORS.
  - `IdempotencyFilter`: Reusable `X-Idempotency-Key` GUID filter backed by `ICacheService` for safe write retries (wired to `POST /orders`).
  - `ApiVersioningExtensions`: `Asp.Versioning.Http` + `Asp.Versioning.OpenApi` (`v1` default, `X-Api-Version` header or `api-version` query parameter).

---

## 6. Observability, API Docs & Operations

- **Distributed Tracing & Metrics**: OpenTelemetry traces ASP.NET Core requests, outbound HTTP calls, EF Core commands, Npgsql queries, Redis operations, and MassTransit messages, and collects ASP.NET Core, HttpClient, Npgsql, and .NET Runtime metrics — exporting via OTLP (`OTEL_EXPORTER_OTLP_ENDPOINT`).
- **Structured Logging & Correlation**: `CorrelationIdMiddleware` propagates `X-Correlation-Id` and `X-Trace-Id` across HTTP headers, `Activity.Current`, and Serilog `LogContext`, outputting to Console and **Seq**.
- **Pluggable Broker Transport**: MassTransit runs In-Memory by default or switches to **RabbitMQ** (`MessageBroker:Transport=RabbitMQ`, `docker compose --profile rabbitmq up`) or **Azure Service Bus** (`MessageBroker:Transport=AzureServiceBus`) via configuration.
- **API Documentation & Contract Testing**: Native `.NET 11` OpenAPI (`/openapi/v1.json`) with **Scalar** (`/scalar/v1`) and **Swagger UI** (`/swagger`), backed by deterministic OpenAPI v1 route snapshot contract tests in `Evently.Api.UnitTests`.
- **Cloud-Native Deployment**: Hardened Kubernetes manifests (`deploy/kubernetes/`) and a production Helm chart (`deploy/helm/evently/`) with non-root read-only containers, HPA, PDB, NetworkPolicy, and `/health/live` + `/health/ready` probes validated in CI.
- **Health Checks & Performance**: Kubernetes-ready `/health/live`, `/health/ready`, and `/health` probes, Brotli/Gzip response compression, and configurable graceful shutdown timeout (`30s`).
- **Error Handling**: `GlobalExceptionHandler` and `ApiResults` return standardized **RFC 7807 Problem Details** enriched with `correlationId` and `traceId`.

---

## 7. Architecture Decision Records

For the rationale and trade-offs behind each major architectural choice, see the [Architecture Decision Records (ADRs)](adr/README.md).
