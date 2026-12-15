# ADR 0001: Modular Monolith Architecture with Automated Boundary Enforcement

- **Status:** Accepted
- **Date:** 2024-10-05 (updated 2026-12-16)

## Context

Event management platforms span distinct business domains — user identity, event catalog management, ticket commerce, and attendee check-in — each with different consistency and scaling profiles. A traditional layered monolith tends to degrade into tight cross-domain coupling over time, whereas adopting microservices upfront introduces substantial operational overhead (network latency, service discovery, distributed deployments, and version skew).

## Decision

Structure Evently as a **Modular Monolith** deployed as a single ASP.NET Core host (`Evently.Api`), partitioned internally into four independent modules (`Users`, `Events`, `Ticketing`, `Attendance`):

1. Each module owns its own Clean Architecture projects (`Domain`, `Application`, `Infrastructure`, `Presentation`, `IntegrationEvents`) and dedicated test suites.
2. Direct project references between modules' internal layers are forbidden.
3. Cross-module collaboration happens solely through immutable contracts in `*.IntegrationEvents`.
4. Module boundaries and layer rules are enforced automatically in CI via `NetArchTest` (`Evently.ArchitectureTests` and per-module `*.ArchitectureTests`).

## Consequences

- **Positive:** Single deployment unit, simple local debugging, fast refactoring, and strict compile-time/test-time prevention of accidental coupling. Any module can later be extracted into a standalone service with minimal code changes.
- **Negative:** Requires discipline to avoid leaking domain types into `Evently.Common.*` and adds slightly more solution structure (5 core projects per module).
