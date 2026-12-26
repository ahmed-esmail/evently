# ADR 0004: Transactional Outbox and Idempotent Inbox via Quartz.NET

- **Status:** Accepted
- **Date:** 2024-10-05

**Implementation update (2026-12-26)**

All five modules now register the shared `ProcessMessagesJob` under their original inbox and outbox job keys. Handler completion records support retries, but a crash after a side effect and before its record is saved can cause repeat execution. See [Reliable Messaging](../ARCHITECTURE.md#4-reliable-messaging-transactional-outbox--idempotent-inbox) for the current processing model.

## Context

Publishing messages to an event bus immediately after `SaveChangesAsync` suffers from the dual-write problem: if the process crashes or the broker is unavailable after committing the database transaction, events are lost and downstream modules fall permanently out of sync. Conversely, at-least-once delivery means consumers can receive duplicate messages.

## Decision

Implement both the **Transactional Outbox** and **Idempotent Inbox** patterns per module:

- **Outbox:** `InsertOutboxMessagesInterceptor` captures domain events raised by aggregates and inserts serialized `OutboxMessage` records into the module's schema within the same EF Core transaction. A per-module Quartz.NET job (`ProcessOutboxJob`) polls and dispatches unprocessed messages, recording completed handlers in `outbox_message_consumers`.
- **Inbox:** Incoming integration events received from MassTransit are persisted into `inbox_messages` first. A per-module Quartz.NET job (`ProcessInboxJob`) executes matching `IIntegrationEventHandler<T>` implementations and records completion in `inbox_message_consumers` to guarantee idempotency.

## Consequences

- **Positive:** Atomic state-and-event persistence, resilience against transient failures, and safe idempotent retries across all four modules.
- **Negative:** Adds small polling latency (configurable per module via `modules.<name>.json`) and requires maintaining `outbox_messages` / `inbox_messages` tables per module.
