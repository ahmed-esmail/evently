# Changelog

All notable changes to **Evently** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- Open-source governance and community health files (`LICENSE`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SECURITY.md`, `CHANGELOG.md`).
- Comprehensive architecture guide in `docs/ARCHITECTURE.md` and Architecture Decision Records in `docs/adr/`.
- Cross-platform module scaffolding scripts (`scripts/new-module.ps1` and `scripts/new-module.sh`).
- Central Package Management (`Directory.Packages.props`) with transitive security pinning.
- Built-in ASP.NET Core Rate Limiting (RFC 7807 `429` responses) and native `.NET 10` OpenAPI + Scalar API Reference UI (`/scalar/v1`).
- Repository engineering quick-reference in `AGENTS.md`.
- GitHub Actions CI pipeline (build, architecture tests, unit tests with code coverage, Docker image verification, optional Testcontainers integration tests), GitHub CodeQL C# workflow, grouped Dependabot config, Issue templates, and Pull Request template.
- `.gitignore` covering .NET build outputs, IDE user files, and local container volumes.

### Changed
- Upgraded all 39 projects, `Dockerfile`, and CI workflows from `.NET 8` to **`.NET 10 LTS`** (`net10.0`).
- Rewrote `README.md` with accurate Modular Monolith architecture diagrams, service endpoints, scaffolding instructions, testing commands, and roadmap.

### Fixed
- Fixed `src/API/Evently.Api/Dockerfile` build context paths (`src/` prefix + `Directory.Build.props` / `Directory.Packages.props` copy) so `docker build` and `docker compose up --build` succeed cleanly.
- Remediated vulnerable dependencies (`OpenTelemetry.Exporter.OpenTelemetryProtocol` `1.15.3`, `Microsoft.Bcl.Cryptography` `10.0.16`, `SSH.NET` `2026.0.1`).
- Improved `CancellationToken` propagation in MediatR pipeline behaviors and resolved `.NET 10` / `SonarAnalyzer` diagnostics.

### Removed
- Untracked build artifacts (`obj/`), user-specific IDE files (`*.user`), and orphaned backup `.csproj` file from version control.

## [0.1.0] - 2024-10-05

### Added
- Initial Modular Monolith implementation in .NET 8 with four bounded-context modules: `Users`, `Events`, `Ticketing`, and `Attendance`.
- Shared kernel (`Evently.Common.*`) supporting DDD primitives, CQRS with MediatR, FluentValidation, Dapper, EF Core, Outbox/Inbox messaging via Quartz.NET, and MassTransit with Redis Saga persistence.
- Keycloak OAuth2/OIDC authentication and permission-based authorization.
- Observability stack with OpenTelemetry, Jaeger, Serilog, Seq, and Health Checks.
- Automated Unit Tests, NetArchTest Architecture Tests, and Testcontainers Integration Tests.
- Docker Compose setup and Postman collections (`v2` and `v2.1`).
