# Changelog

All notable changes to **Evently** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- Open-source governance and community health files (`LICENSE`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SECURITY.md`, `CHANGELOG.md`).
- Comprehensive architecture guide in `docs/ARCHITECTURE.md`.
- Repository engineering quick-reference in `AGENTS.md`.
- GitHub Actions CI pipeline (`.github/workflows/ci.yml`), Dependabot configuration (`.github/dependabot.yml`), Issue templates, and Pull Request template.
- `.gitignore` covering .NET build outputs, IDE user files, and local container volumes.

### Changed
- Rewrote `README.md` with accurate Modular Monolith architecture diagrams, service endpoints, testing commands, and roadmap.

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
