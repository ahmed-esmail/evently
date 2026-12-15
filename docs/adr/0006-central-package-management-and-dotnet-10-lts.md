# ADR 0006: Central Package Management and .NET 10 LTS Baseline

- **Status:** Accepted
- **Date:** 2026-12-16

## Context

Evently consists of 39 projects across four modules, a shared kernel, the API host, and test suites. Defining NuGet package versions individually in each `.csproj` caused version drift, repetitive upgrades, and noisy dependency pull requests. Additionally, `.NET 8` reached end-of-life, while `.NET 10 LTS` provides long-term security support, runtime performance improvements, and first-class OpenAPI support.

## Decision

1. Enable NuGet **Central Package Management** via a single root `Directory.Packages.props` (`ManagePackageVersionsCentrally=true`), removing all inline `Version` attributes from `.csproj` files.
2. Target **`.NET 10 LTS`** (`net10.0`) across `Directory.Build.props`, `Dockerfile`, and GitHub Actions CI, pinning `AnalysisLevel` to `10` for deterministic builds across newer SDKs.
3. Pin core open-source dependencies (`MediatR` 12.x, `MassTransit` 8.x, `FluentAssertions` 7.x) to their permissive open-source licensed release lines so the entire repository remains free of commercial license restrictions.

## Consequences

- **Positive:** Single source of truth for all NuGet versions, zero version skew across modules, cleaner Dependabot updates, active LTS runtime support, and 100% open-source dependency licensing.
- **Negative:** Contributors must declare new package versions in `Directory.Packages.props` before referencing them in individual `.csproj` files.
