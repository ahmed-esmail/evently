# ADR 0017: Query Performance, Cursor Pagination, Stampede-Safe Caching, and Business Observability

## Status
Accepted

## Date
2027-01-01

## Context
As Evently scales to high-volume event catalogs, large stadium cancellations, and production SLO monitoring, several performance and operability bottlenecks needed resolution:
1. `CreateTicketBatchCommandHandler` queried `ticket_types` one-by-one inside a loop (N+1 queries), and `ArchiveTicketsForEvent` / `RefundPaymentsForEvent` loaded and modified every ticket/payment for an event inside a single unbounded transaction.
2. `SearchEvents` sorted only by `starts_at_utc` without a unique tie-breaker, used only `OFFSET` pagination, and lacked composite covering indexes.
3. Read-heavy catalog queries (`GetCategories`, `GetEvent`) hit PostgreSQL on every request and `ICacheService` lacked single-flight stampede protection.
4. Observability covered HTTP RED and runtime telemetry, but did not yet expose domain-level business metrics (checkout success rate, inventory contention, reservation expirations, payment health, refund latency, oldest unprocessed outbox/inbox message age, saga duration, duplicate check-ins) or admin dead-letter management endpoints.

## Decision
1. **Batched Data Access & Bounded Cancellation Workflows**:
   - Add `ITicketTypeRepository.GetByIdsAsync` and `GetByIdsWithLockAsync` to eliminate N+1 ticket-type lookups in checkout, reservations, and ticket issuance.
   - Process `ArchiveTicketsForEventCommandHandler` (500 tickets/batch using a partial index `WHERE archived = false`) and `RefundPaymentsForEventCommandHandler` (100 orders/batch using deterministic keyset `order_id` cursoring) in bounded transactions.
2. **Deterministic Tie-Breaking, Cursor Pagination & Composite Indexes**:
   - Introduce `CursorToken` in `Evently.Common.Application.Pagination` and support keyset pagination (`(starts_at_utc, id) > (@CursorStartsAtUtc, @CursorId)`) alongside deterministic `ORDER BY starts_at_utc ASC, id ASC` offset pagination in `SearchEvents`.
   - Add composite B-tree indexes `(status, starts_at_utc, id)` and `(status, category_id, starts_at_utc, id)` on `events.events`, plus `(customer_id, created_at_utc, id)` on `ticketing.orders`.
3. **Stampede-Protected Application Caching**:
   - Add single-flight `ICacheService.GetOrCreateAsync` with per-key coalescing and `evently.cache.stampede_waits` telemetry.
   - Cache `GetCategories` and `GetEvent` with synchronous cache invalidation in all category, event, and ticket-type write command handlers to preserve immediate read-after-write consistency.
4. **Business Observability & Operational Tooling**:
   - Emit domain-owned OpenTelemetry meters (`Evently`, `Evently.Idempotency`, `Evently.Ticketing`, `Evently.Events`, `Evently.Attendance`) covering all key business KPIs and messaging backlog ages without introducing cross-module dependencies.
   - Expose admin-authorized (`operations:messaging`) endpoints for messaging backlog inspection and dead-letter listing/replay/resolution (`/operations/messaging/*`) alongside payment reconciliation endpoints (`/operations/payments/reconciliations*`).
   - Provision a dedicated Grafana business dashboard (`deploy/observability/grafana/dashboards/evently-business.json`) and Prometheus business SLO alert rules (`evently.business.alerts`).

## Consequences
- **Positive**: Constant-time index seeks for deep catalog pagination, bounded memory and lock duration for large event cancellations, immunity to cache stampedes on hot event reads, immediate visibility into business SLOs, and self-service DLQ recovery without direct database access.
- **Trade-offs**: Write handlers in `Events` now synchronously evict affected cache keys after `SaveChangesAsync`, and operators must grant the `operations:messaging` permission (seeded automatically on `Role.Administrator`) to access operational endpoints.
