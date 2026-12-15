## Summary

<!-- Describe what this pull request changes and why. -->

## Related Issue

<!-- Link any related issue, e.g. Fixes #123 -->

## Module(s) Affected

- [ ] `Evently.Api`
- [ ] `Evently.Common.*`
- [ ] `Users`
- [ ] `Events`
- [ ] `Ticketing`
- [ ] `Attendance`
- [ ] Tests / CI / Documentation

## Checklist

- [ ] Code compiles with **zero warnings** (`TreatWarningsAsErrors` and `SonarAnalyzer.CSharp` satisfied)
- [ ] Strict module boundaries are preserved (no direct cross-module references outside `*.IntegrationEvents`)
- [ ] Unit tests and `NetArchTest` architecture tests pass locally
- [ ] Integration tests pass (if persistence, messaging, or Keycloak flows were modified)
- [ ] Documentation (`README.md`, `docs/ARCHITECTURE.md`, or `CHANGELOG.md`) updated where appropriate
