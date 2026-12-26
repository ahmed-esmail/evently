# ADR 0014: Event Sourcing & Audit Trail Reference Module

- **Status:** Accepted
- **Date:** 2026-12-19

**Implementation update (2026-12-26)**

Audit now uses the [shared messaging infrastructure](0004-transactional-outbox-and-idempotent-inbox.md). The shared dispatcher checks the Audit schema's handler completion records in place of the original handler decorators described below.

## Context

Evently demonstrates state-based persistence with Clean Architecture, CQRS, Transactional Outbox, and Idempotent Inbox across its four core modules (`Users`, `Events`, `Ticketing`, `Attendance`). However, regulated and enterprise domains frequently require:

1. **An immutable, append-only audit log** capturing every significant business event across modules with tamper-evident ordering and stream versioning.
2. **Event Sourcing primitives** (event streams, optimistic concurrency via expected versions, stream rehydration, and deterministic read-model projection rebuilds) without introducing an external event-store database dependency on day one.
3. **Strict Modular Monolith isolation** so cross-cutting audit trails never couple directly to other modules' `Domain`, `Application`, `Infrastructure`, or `Presentation` assemblies or PostgreSQL schemas.

## Decision

Introduce a self-contained **Audit** module (`src/Modules/Audit/`) owning its own PostgreSQL schema (`audit`) and implementing PostgreSQL-backed Event Sourcing + CQRS read projections:

1. **Append-Only Event Store (`audit.stored_events`)**:
   - `StoredEvent` represents an immutable event fact with `StreamId`, monotonic 1-based `Version`, `EventType`, `EntityType`, `EntityId`, `SourceModule`, `Payload` (`jsonb`), `Metadata` (`jsonb`), `ActorId`, `OccurredOnUtc`, and `RecordedOnUtc`.
   - `AuditStream` enforces domain-level optimistic concurrency (`ExpectedVersion.Any = -1`, `ExpectedVersion.NoStream = 0`, or explicit stream version) returning typed `Result<StoredEvent>` (`Audit.ConcurrencyConflict`) rather than throwing exceptions.
   - A PostgreSQL unique composite index on `(stream_id, version)` (`ix_stored_events_stream_id_version`) enforces optimistic concurrency atomically under concurrent writers.
2. **Asynchronous Read Projections (`audit.audit_entries` & `audit.entity_timelines`)**:
   - Appending a `StoredEvent` raises `AuditEventAppendedDomainEvent`, persisted transactionally via `InsertOutboxMessagesInterceptor` into `audit.outbox_messages`.
   - `AuditEventAppendedDomainEventHandler` (wrapped by `IdempotentDomainEventHandler` and processed by Quartz `ProcessOutboxJob`) materializes `AuditEntry` and `EntityTimeline` projections and publishes `AuditEventRecordedIntegrationEvent` to the event bus.
   - `RebuildAuditProjectionsCommand` (`POST /audit/projections/rebuild`) clears all projection tables and deterministically replays the entire `audit.stored_events` log to rebuild projections from scratch.
3. **Strict Cross-Module Isolation**:
   - `Audit` subscribes to cross-module business events exclusively via `*.IntegrationEvents` assemblies (`Users`, `Events`, `Ticketing`, and prepared for `Attendance`) through MassTransit `IntegrationEventConsumer<T>` -> `audit.inbox_messages` -> Quartz `ProcessInboxJob` -> `IdempotentIntegrationEventHandler<T>`.
   - Queries (`GET /audit/streams/{streamId}`, `GET /audit/entities/{entityType}/{entityId}`, `GET /audit/summary`) use Dapper against the `audit` schema only, protected by permission policies (`audit:read`, `audit:write`, `audit:rebuild`).

## Consequences

- **Positive:**
  - Provides a complete, zero-extra-infrastructure Event Sourcing reference implementation using PostgreSQL `jsonb`, unique `(stream_id, version)` concurrency enforcement, and deterministic projection replay.
  - Preserves 100% of Evently's module boundary invariants verified by `NetArchTest`.
  - Automatically captures cross-module lifecycle events (`UserRegistered`, `UserProfileUpdated`, `EventPublished`, `EventRescheduled`, `EventCanceled`, `EventCancellationCompleted`, `OrderCreated`, `TicketIssued`, `TicketArchived`) with idempotent inbox deduplication.
- **Negative:**
  - Projections are eventually consistent with the write stream (bounded by the Quartz Outbox interval, 5 seconds by default).
  - Full projection rebuild (`POST /audit/projections/rebuild`) replays all stored events in-memory; very high-volume production systems should evolve this to batched/checkpointed projection catch-up subscriptions.
