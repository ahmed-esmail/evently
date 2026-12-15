# ADR 0007: Pluggable Message Broker Transport (In-Memory & RabbitMQ)

- **Status:** Accepted
- **Date:** 2026-12-16

## Context

Evently's Modular Monolith relies on MassTransit (`IEventBus`) and Transactional Outbox/Inbox tables to decouple bounded-context modules. Running MassTransit In-Memory keeps local developer onboarding fast with minimal containers, whereas production multi-replica deployments and future microservice extractions require a durable external message broker.

## Decision

Support **configuration-driven transport switching** in `Evently.Common.Infrastructure.InfrastructureConfiguration`:

- Default (`MessageBroker:Transport = "InMemory"`): uses `MassTransit.UsingInMemory(...)` for zero-friction local runs and fast Testcontainers tests.
- Distributed (`MessageBroker:Transport = "RabbitMQ"`): activates `MassTransit.UsingRabbitMq(...)` using `RabbitMqSettings` (`Host`, `Username`, `Password`), paired with an optional `evently.rabbitmq` profile (`profiles: ["rabbitmq"]`) in `docker-compose.yml` and `docker-compose.prod.yml`.

## Consequences

- **Positive:** Zero code changes needed inside any business module to transition from single-node In-Memory messaging to RabbitMQ; keeps `MassTransit 8.x` Apache-2.0 licensed.
- **Negative:** Slightly larger shared infrastructure surface and requires RabbitMQ credentials when the RabbitMQ profile is enabled.
