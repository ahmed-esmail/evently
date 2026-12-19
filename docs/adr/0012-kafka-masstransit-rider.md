# ADR 0012: Apache Kafka Event Streaming Transport via MassTransit Rider

- **Status:** Accepted
- **Date:** 2026-12-19

## Context

[ADR 0007](0007-pluggable-message-broker-transport.md) introduced configuration-driven message broker transport switching (`InMemory`, `RabbitMQ`, and `AzureServiceBus`) via `MessageBrokerSettings`. While queue-oriented brokers such as RabbitMQ and Azure Service Bus excel at command routing, work queues, and MassTransit Saga orchestration, high-throughput event-streaming deployments often require **Apache Kafka** for partitioned append-only event logs, consumer-group horizontal scaling, and historical event replay across downstream analytics or audit subscribers.

In MassTransit `8.x`, Apache Kafka is intentionally modeled as a **Rider** (`MassTransit.Kafka` / `IRiderRegistrationConfigurator`) rather than a standalone primary bus transport because Kafka is a distributed commit log rather than a broker with request/response or saga reply queues. Pairing the Kafka Rider with MassTransit's In-Memory bus preserves full compatibility with Evently's existing `IEventBus`, Transactional Outbox/Inbox ([ADR 0004](0004-transactional-outbox-and-idempotent-inbox.md)), and MassTransit State Machine Sagas ([ADR 0005](0005-masstransit-sagas-for-distributed-workflows.md)).

## Decision

Extend Evently's pluggable message broker infrastructure in `Evently.Common.Infrastructure.EventBus` with a first-class **Apache Kafka Rider** transport profile:

1. **Configuration & Transport Resolution (`MessageBrokerSettings` & `KafkaSettings`)**:
   - Add `MessageBrokerTransport.Kafka` (`3`) and recognize `MessageBroker:Transport = "Kafka"` (case-insensitive) whenever `MessageBroker:Kafka:BootstrapServers` is non-empty (falling back safely to `InMemory` when unset).
   - Provide strongly-typed `KafkaSettings` covering `BootstrapServers`, `ConsumerGroupId`, `TopicPrefix`, `SecurityProtocol` (`Plaintext`, `Ssl`, `SaslPlaintext`, `SaslSsl`), `SaslMechanism` (`Plain`, `ScramSha256`, `ScramSha512`, `Gssapi`, `OAuthBearer`), `SaslUsername`, `SaslPassword`, `AutoOffsetReset` (`Earliest`, `Latest`, `Error`), and `AllowAutoCreateTopics`, with eager startup validation (`KafkaSettings.Validate()`).
2. **Deterministic Topic Naming (`KafkaTopicNaming`)**:
   - Standardize Kafka topic names to prefixed kebab-case (e.g., `evently-user-registered-integration-event`) via `KafkaSettings.GetTopicName<T>()` / `KafkaTopicNaming.GetTopicName(Type, string?)`, matching MassTransit's kebab-case endpoint naming convention while avoiding Kafka metric-name collisions between `.` and `_`.
3. **MassTransit Kafka Rider Wiring (`KafkaRiderExtensions` & `IKafkaIntegrationEventProducer`)**:
   - Provide `ConfigureKafkaRider(this IBusRegistrationConfigurator, KafkaSettings, ...)` using `MassTransit.Kafka` (`8.5.13`, Apache-2.0 license line), combining `UsingInMemory(...)` for internal bus/saga orchestration with `AddRider(rider => rider.UsingKafka(clientConfig, ...))` including optional SASL/SSL security configuration.
   - Provide `AddKafkaProducer<TEvent>`, `ConfigureKafkaTopicEndpoint<TEvent, TConsumer>`, and scoped `IKafkaIntegrationEventProducer` (backed by `ITopicProducerProvider`) so modules can opt into Kafka topic streaming without breaking `IEventBus` or introducing cross-module dependencies.
4. **Local KRaft Docker Compose Profile (`docker-compose.kafka.yml`)**:
   - Provide a ZooKeeper-free KRaft-mode Apache Kafka broker (`apache/kafka:3.9.0`, dual internal `:29092` / host `:9092` listeners, healthcheck) and `provectuslabs/kafka-ui:v0.7.2` (port `8085`) gated behind `profiles: ["kafka"]`.

## Consequences

- **Positive:**
  - Enables partitioned, replayable event streaming on Apache Kafka (local KRaft, Confluent Cloud, AWS MSK, or Azure Event Hubs for Kafka via `SaslSsl`) without altering any business module or breaking `IEventBus`, Sagas, or Outbox/Inbox processing.
  - Keeps all MassTransit dependencies pinned to the OSS Apache-2.0 `8.5.13` release line.
  - Zero-ZooKeeper KRaft Docker Compose profile keeps local startup fast and lightweight.
- **Negative:**
  - Modules opting into Kafka topic streaming must explicitly register Rider producers/topic endpoints (or publish via `IKafkaIntegrationEventProducer`), because Kafka topics do not have RabbitMQ-style automatic exchange-to-queue bindings.
  - Production clusters should disable `AllowAutoCreateTopics` and provision topics with explicit partition counts, retention policies, and replication factors via IaC.

## References

- [ADR 0004: Transactional Outbox and Idempotent Inbox via Quartz.NET](0004-transactional-outbox-and-idempotent-inbox.md)
- [ADR 0005: MassTransit State Machine Sagas for Cross-Module Orchestration](0005-masstransit-sagas-for-distributed-workflows.md)
- [ADR 0007: Pluggable Message Broker Transport (In-Memory, RabbitMQ, and Azure Service Bus)](0007-pluggable-message-broker-transport.md)
- `docker-compose.kafka.yml`
