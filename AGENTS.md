# AGENTS.md — Repository Engineering Guide

This file summarizes the architectural invariants, key files, and build/test verification commands for working in the **Evently** repository.

## Project Summary

Evently is a **.NET 10 LTS Modular Monolith** reference application organized into five isolated business modules (`Users`, `Events`, `Ticketing`, `Attendance`, `Audit`), a shared technical kernel (`src/Common/Evently.Common.*`), a `.NET Aspire` local orchestration host (`src/Aspire/Evently.AppHost`), and a single ASP.NET Core composition root (`src/API/Evently.Api`).

## Hard Architectural Invariants

1. **Strict Module Boundaries**:
   - Modules must **never** reference another module's `Domain`, `Application`, `Infrastructure`, or `Presentation` projects directly.
   - Cross-module communication is allowed **only** through `*.IntegrationEvents` assemblies over the event bus (`IEventBus` / MassTransit).
   - Every change must keep `test/Evently.ArchitectureTests` and all per-module `*.ArchitectureTests` passing.
2. **Clean Architecture Layer Dependencies** (per module):
   - `Domain` has zero dependencies on EF Core, ASP.NET Core, or other layers.
   - `Application` depends on `Domain` (and `Evently.Common.Application`).
   - `Presentation` depends on `Application` (and `Evently.Common.Presentation`).
   - `Infrastructure` wires persistence, Quartz Outbox/Inbox jobs, and DI for its own module only.
3. **Database Schema Isolation**:
   - `Users` -> `users`, `Events` -> `events`, `Ticketing` -> `ticketing`, `Attendance` -> `attendance`, `Audit` -> `audit`.
   - Never query tables belonging to another module's schema.
4. **Zero Compiler & Analyzer Warnings**:
   - `Directory.Build.props` sets `TreatWarningsAsErrors=true`, `CodeAnalysisTreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `AnalysisMode=All`, and includes `SonarAnalyzer.CSharp`.
   - Always honor `.editorconfig` and avoid suppressing warnings unless strictly justified.
5. **Domain Error Handling**:
   - Use `Result` / `Result<T>` and typed `Error` records for domain and application failures instead of throwing exceptions.

## Build & Verification Commands

Run these before concluding any code change:

```bash
# Build all application and test projects (Evently.CI.slnf excludes Visual Studio's docker-compose.dcproj)
dotnet build Evently.CI.slnf --configuration Release

# Run cross-module & Common kernel Architecture Tests and Common/API Unit Tests
dotnet test test/Evently.ArchitectureTests/Evently.ArchitectureTests.csproj --configuration Release
dotnet test test/Evently.Common.UnitTests/Evently.Common.UnitTests.csproj --configuration Release
dotnet test test/Evently.Api.UnitTests/Evently.Api.UnitTests.csproj --configuration Release

# Run all per-module Unit & Architecture Tests
dotnet test src/Modules/Users/Evently.Modules.Users.UnitTests/Evently.Modules.Users.UnitTests.csproj --configuration Release
dotnet test src/Modules/Users/Evently.Modules.Users.ArchitectureTests/Evently.Modules.Users.ArchitectureTests.csproj --configuration Release
dotnet test src/Modules/Events/Evently.Modules.Events.UnitTests/Evently.Modules.Events.UnitTests.csproj --configuration Release
dotnet test src/Modules/Events/Evently.Modules.Events.ArchitectureTests/Evently.Modules.Events.ArchitectureTests.csproj --configuration Release
dotnet test src/Modules/Ticketing/Evently.Modules.Ticketing.UnitTests/Evently.Modules.Ticketing.UnitTests.csproj --configuration Release
dotnet test src/Modules/Ticketing/Evently.Modules.Ticketing.ArchitectureTests/Evently.Modules.Ticketing.ArchitectureTests.csproj --configuration Release
dotnet test src/Modules/Attendance/Evently.Modules.Attendance.UnitTest/Evently.Modules.Attendance.UnitTests.csproj --configuration Release
dotnet test src/Modules/Attendance/Evently.Modules.Attendance.ArchitectureTests/Evently.Modules.Attendance.ArchitectureTests.csproj --configuration Release
dotnet test src/Modules/Audit/Evently.Modules.Audit.UnitTests/Evently.Modules.Audit.UnitTests.csproj --configuration Release
dotnet test src/Modules/Audit/Evently.Modules.Audit.ArchitectureTests/Evently.Modules.Audit.ArchitectureTests.csproj --configuration Release

# Run NBomber baseline evaluator unit tests (skips live load scenarios without EVENTLY_RUN_LIVE_LOAD_TESTS=true)
dotnet test test/Evently.LoadTests/Evently.LoadTests.csproj --configuration Release --filter "Category!=Load"
```

> Note: `*.IntegrationTests` projects rely on Docker (Testcontainers for PostgreSQL, Redis, and Keycloak). Only run them when a Docker daemon is available.

## Key Files

- `Directory.Build.props` — Solution-wide compiler, nullable, and SonarAnalyzer settings.
- `Directory.Packages.props` — Central Package Management versions and transitive security pins.
- `scripts/new-module.ps1` & `scripts/new-module.sh` — Cross-platform module scaffolding scripts.
- `scripts/build-migration-bundles.ps1` & `scripts/build-migration-bundles.sh` — Cross-platform EF Core migration bundle builders for all 5 modules.
- `src/API/Evently.Api/Program.cs` — Composition root registering all 5 modules, ServiceDefaults, opt-in Multi-Tenancy, OpenTelemetry, Serilog, Health Checks, Rate Limiting, Scalar/Swagger, and Minimal APIs.
- `src/Aspire/Evently.AppHost/Program.cs` — .NET Aspire 17 local distributed application host.
- `src/Common/Evently.Common.Infrastructure/InfrastructureConfiguration.cs` — Shared infrastructure (Npgsql, Redis, Quartz, MassTransit, OpenTelemetry).
- `test/Evently.ArchitectureTests/Layers/ModuleTests.cs` — Cross-module dependency isolation rules.
- `docs/ARCHITECTURE.md` & `docs/adr/` — Architectural reference and Architecture Decision Records.
