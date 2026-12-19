# Architecture Decision Records (ADRs)

This directory records the key architectural decisions made in **Evently**, including context, trade-offs, and consequences.

| ADR | Title | Status |
| :--- | :--- | :--- |
| [0001](0001-modular-monolith-architecture.md) | Modular Monolith Architecture with Automated Boundary Enforcement | Accepted |
| [0002](0002-schema-per-module-data-isolation.md) | Schema-per-Module Logical Data Isolation in PostgreSQL | Accepted |
| [0003](0003-cqrs-with-ef-core-and-dapper.md) | CQRS with EF Core for Writes and Dapper for Reads | Accepted |
| [0004](0004-transactional-outbox-and-idempotent-inbox.md) | Transactional Outbox and Idempotent Inbox via Quartz.NET | Accepted |
| [0005](0005-masstransit-sagas-for-distributed-workflows.md) | MassTransit State Machine Sagas for Cross-Module Orchestration | Accepted |
| [0006](0006-central-package-management-and-dotnet-10-lts.md) | Central Package Management and .NET 10 LTS Baseline | Accepted |
| [0007](0007-pluggable-message-broker-transport.md) | Pluggable Message Broker Transport (In-Memory, RabbitMQ, and Azure Service Bus) | Accepted |
| [0008](0008-api-resilience-security-and-versioning.md) | API Resilience, Security Hardening, Idempotency, and Versioning | Accepted |
| [0009](0009-openapi-contract-and-snapshot-testing.md) | OpenAPI Contract and Route Snapshot Testing | Accepted |
| [0010](0010-cloud-native-kubernetes-and-helm-deployment.md) | Cloud-Native Kubernetes Manifests and Helm Chart Deployment | Accepted |
| [0011](0011-multi-tenancy-rls.md) | Opt-In Multi-Tenancy Isolation via PostgreSQL Row-Level Security | Accepted |
| [0012](0012-kafka-masstransit-rider.md) | Apache Kafka Event Streaming Transport via MassTransit Rider | Accepted |
| [0013](0013-dotnet-aspire-apphost.md) | .NET Aspire AppHost Orchestration and Service Defaults | Accepted |
| [0014](0014-event-sourcing-audit-module.md) | Event Sourcing and Audit Trail Reference Module | Accepted |
