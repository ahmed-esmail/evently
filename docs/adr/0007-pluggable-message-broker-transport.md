# ADR 0007: Pluggable Message Broker Transport (In-Memory, RabbitMQ, and Azure Service Bus)

- **Status:** Accepted
- **Date:** 2026-12-16

## Context

Evently's Modular Monolith relies on MassTransit (`IEventBus`) and Transactional Outbox/Inbox tables to decouple bounded-context modules. Running MassTransit In-Memory keeps local developer onboarding fast with minimal containers, whereas production multi-replica deployments and cloud-native rollouts require a durable external message broker such as RabbitMQ or Azure Service Bus.

## Decision

Support **configuration-driven transport switching** via `MessageBrokerSettings` in `Evently.Common.Infrastructure.InfrastructureConfiguration`:

- Default (`MessageBroker:Transport = "InMemory"`): uses `MassTransit.UsingInMemory(...)` for zero-friction local runs and fast Testcontainers tests.
- Self-Hosted Distributed (`MessageBroker:Transport = "RabbitMQ"`): activates `MassTransit.UsingRabbitMq(...)` using `RabbitMqSettings` (`Host`, `Username`, `Password`), paired with an optional `evently.rabbitmq` profile (`profiles: ["rabbitmq"]`) in `docker-compose.yml` and `docker-compose.prod.yml`.
- Cloud Managed (`MessageBroker:Transport = "AzureServiceBus"`): activates `MassTransit.UsingAzureServiceBus(...)` via `MassTransit.Azure.ServiceBus.Core` using `AzureServiceBusSettings` (`ConnectionString`).

## Consequences

- **Positive:** Zero code changes needed inside any business module to transition between In-Memory, RabbitMQ, and Azure Service Bus; keeps all MassTransit packages on the Apache-2.0 `8.x` release line.
- **Negative:** Requires supplying broker credentials/connection strings through secrets when external transports are enabled.
