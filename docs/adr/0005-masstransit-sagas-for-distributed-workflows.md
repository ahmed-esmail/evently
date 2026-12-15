# ADR 0005: MassTransit State Machine Sagas for Cross-Module Orchestration

- **Status:** Accepted
- **Date:** 2024-10-05

## Context

Canceling a published event spans multiple bounded contexts: the `Events` module initiates cancellation, while the `Ticketing` module must both refund customer payments and archive issued tickets asynchronously before cancellation is considered complete. Choreography alone becomes hard to track and reason about when multiple parallel steps must converge.

## Decision

Use a **MassTransit `MassTransitStateMachine`** (`CancelEventSaga`) with **Redis** saga persistence (`MassTransit.Redis`) to orchestrate multi-step workflows:

1. `EventCanceledIntegrationEvent` starts the saga and publishes `EventCancellationStartedIntegrationEvent`.
2. A MassTransit `CompositeEvent` tracks completion of both `EventPaymentsRefundedIntegrationEvent` and `EventTicketsArchivedIntegrationEvent` regardless of arrival order.
3. Once both events arrive, the saga publishes `EventCancellationCompletedIntegrationEvent` and finalizes.

## Consequences

- **Positive:** Explicit, observable workflow state machine with built-in OpenTelemetry trace propagation and straightforward path to switch MassTransit from In-Memory to RabbitMQ/Azure Service Bus.
- **Negative:** Introduces Redis as a runtime dependency for durable saga state persistence.
