# ADR 0015: Durable Distributed Idempotency, Atomic Carts, and Messaging Backoff

## Status
Accepted

## Date
2027-01-01

## Context
Following the consolidation of Outbox and Inbox processing in Phase 3, several distributed reliability gaps remained for multi-replica deployments:
1. `IdempotencyFilter` relied on an in-process `ConcurrentDictionary<string, SemaphoreSlim>` and volatile `ICacheService` entries, which could not prevent concurrent duplicate execution across multiple API replicas or survive cache eviction.
2. `CartService` performed non-atomic read-modify-write sequences against cached JSON payloads, allowing concurrent cart updates for the same customer to overwrite each other.
3. Failed Outbox and Inbox messages were retried immediately on every Quartz polling interval without backoff or jitter, risking retry storms against degraded downstream dependencies.
4. `CancelEventSaga` waited indefinitely for refund and ticket-archival completion events with no timeout detection or stalled-workflow telemetry.
5. `IIntegrationEvent` contracts lacked explicit schema versioning to govern backward-compatible evolution.

## Decision
1. **Durable Distributed Idempotency**:
   - Introduce `IIdempotencyStore` and `IIdempotencyContext` in `Evently.Common.Application.Idempotency`.
   - Implement `PostgresIdempotencyStore` in `Evently.Common.Infrastructure.Idempotency` using atomic PostgreSQL `INSERT ... ON CONFLICT DO UPDATE` lease acquisition, payload SHA-256 verification (`409 Conflict` on mismatch), bounded in-flight coalescing (`409 Conflict` with `Retry-After` if still in progress), automatic release on non-2xx/exception responses, and a Quartz cleanup job (`CleanupExpiredIdempotencyRecordsJob`).
   - Add a nullable `idempotency_key` column with a partial unique index `(customer_id, idempotency_key) WHERE idempotency_key IS NOT NULL` on `ticketing.orders` and `ticketing.ticket_reservations` for database-transaction-level deduplication.
2. **Atomic Cart Mutations**:
   - Introduce `ICartStore` in `Ticketing.Application` backed by `RedisCartStore` in `Ticketing.Infrastructure` using atomic Redis Lua scripts over per-customer Redis hashes (`carts:v2:{customerId}`), enforcing available stock ceilings atomically inside Redis.
   - Retain a per-customer synchronized `ICacheService` fallback for Redis-less unit tests.
3. **Exponential Backoff with Jitter on Outbox/Inbox Retries**:
   - Add nullable `next_retry_at_utc` columns and partial polling/dead-letter indexes to all ten Outbox/Inbox tables across the five modules.
   - Extend `MessageRetryPolicy` with configurable exponential backoff plus randomized jitter (`DefaultBaseDelaySeconds = 5`, `DefaultMaxDelaySeconds = 300`, `DefaultJitterFactor = 0.2`) and filter pending batches by `(next_retry_at_utc IS NULL OR next_retry_at_utc <= @UtcNow)`.
4. **Saga Timeout & Late-Event Recovery**:
   - Add MassTransit `Schedule` timeout (`CancellationTimeout`, configurable via `Events:CancelEventSaga:Timeout`) and a `TimedOut` state to `CancelEventSaga`, emitting `EventCancellationTimedOutIntegrationEvent` and duration/outcome metrics while still allowing recovery if delayed events arrive later.
5. **Versioned Integration Events**:
   - Add `int SchemaVersion { get; }` (defaulting to `1`) to `IIntegrationEvent` and `IntegrationEvent`, backed by automated contract snapshot tests across all `*.IntegrationEvents` assemblies.

## Consequences
- **Positive**: Multi-replica API deployments gain database-backed idempotency, atomic Redis cart mutations eliminate lost updates, degraded dependencies are protected from retry storms, stalled sagas surface automatically, and accidental breaking contract changes fail CI.
- **Trade-offs**: Each write endpoint using `WithIdempotency()` performs a lightweight PostgreSQL upsert/update alongside the business transaction, and operators must apply the new per-module migrations (which also explicitly cast legacy `varchar` message payloads to `jsonb` in `users`, `events`, and `attendance`).
