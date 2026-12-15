# Contributing to Evently

Thank you for your interest in contributing to **Evently**! Whether you are fixing a bug, adding tests, improving documentation, or proposing an architectural enhancement, your contributions help keep this Modular Monolith reference application clear, reliable, and useful for the .NET community.

---

## Code of Conduct

This project adheres to the [Contributor Covenant Code of Conduct](CODE_OF_CONDUCT.md). By participating, you are expected to uphold this code.

---

## Ways to Contribute

- **Report bugs** using the [Bug Report](.github/ISSUE_TEMPLATE/bug_report.yml) template with reproduction steps.
- **Suggest enhancements or new architectural examples** using the [Feature Request](.github/ISSUE_TEMPLATE/feature_request.yml) template.
- **Improve tests & architecture rules** — expand unit tests, NetArchTest boundaries, or Testcontainers integration scenarios.
- **Improve documentation** — refine explanations, diagrams, or API examples in `README.md` and `docs/`.
- **Submit pull requests** for open issues (look for `good first issue` or `help wanted` labels).

---

## Development Setup

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (for local infrastructure and integration tests)
- Git

### Getting the Code

1. Fork the repository on GitHub and clone your fork:
   ```bash
   git clone https://github.com/<your-username>/evently.git
   cd evently
   git remote add upstream https://github.com/ahmed-esmail/evently.git
   ```
2. Create a feature branch from `master`:
   ```bash
   git checkout -b feat/short-description
   ```
3. Restore and build (use `Evently.CI.slnf` on CLI/Linux/macOS to exclude Visual Studio's `docker-compose.dcproj`):
   ```bash
   dotnet restore Evently.CI.slnf
   dotnet build Evently.CI.slnf --configuration Release
   ```

---

## Coding Standards & Architectural Rules

Evently enforces strict code quality and modular boundaries automatically at build and test time:

1. **Zero Warnings Policy**: `Directory.Build.props` enables `TreatWarningsAsErrors`, `CodeAnalysisTreatWarningsAsErrors`, `EnforceCodeStyleInBuild`, `AnalysisMode=All`, and `SonarAnalyzer.CSharp`. All code must compile with **0 warnings**.
2. **Formatting**: Follow `.editorconfig` conventions. Do not reformat unrelated files in your pull request.
3. **Strict Module Isolation**:
   - Never add direct project references between two modules' `Domain`, `Application`, `Infrastructure`, or `Presentation` projects.
   - Cross-module communication must go exclusively through `*.IntegrationEvents` and the event bus (`IEventBus` / MassTransit).
   - Keep `Evently.Common.*` free of domain-specific concepts.
4. **Database Schemas**: Each module must only read/write within its own PostgreSQL schema (`users`, `events`, `ticketing`, `attendance`).
5. **Result Pattern**: Prefer returning `Result` / `Result<T>` with typed `Error` values over throwing exceptions for expected business failures.

---

## Running Tests Before Submitting a PR

Always run the unit and architecture test suites locally before opening a pull request:

```bash
# Run all Unit and Architecture tests (fast, no Docker required)
dotnet test Evently.CI.slnf --configuration Release --filter "FullyQualifiedName~UnitTests|FullyQualifiedName~ArchitectureTests"

# Run solution-wide cross-module Architecture tests
dotnet test test/Evently.ArchitectureTests/Evently.ArchitectureTests.csproj

# Run Integration tests (requires Docker running)
dotnet test test/Evently.IntegrationTests/Evently.IntegrationTests.csproj
```

If you add a new feature or fix a bug, include appropriate unit tests and (when relevant) architecture or integration tests.

---

## Pull Request Process

1. Keep pull requests focused on a single concern or issue.
2. Use clear, descriptive commit messages (e.g. [Conventional Commits](https://www.conventionalcommits.org/): `feat(events): ...`, `fix(ticketing): ...`, `docs: ...`, `test(users): ...`).
3. Fill out the [Pull Request Template](.github/PULL_REQUEST_TEMPLATE.md) completely, linking any related issue (`Fixes #<issue>`).
4. Ensure all GitHub Actions CI checks pass.
5. Respond constructively to maintainer feedback during review.

Thank you for helping improve Evently!
