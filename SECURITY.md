# Security Policy

## Supported Versions

Security updates and dependency patches are maintained on the default branch (`master`).

| Version / Branch | Supported |
| :--- | :--- |
| `master` (.NET 10 LTS) | :white_check_mark: |
| Older commits / forks | :x: |

---

## Reporting a Vulnerability

We take security seriously in **Evently**, including authentication/authorization flows, Keycloak integration, API endpoints, database access, and third-party NuGet/container dependencies.

**Please do NOT report security vulnerabilities through public GitHub issues.**

Instead, please report them privately using one of the following methods:

1. **GitHub Private Vulnerability Reporting** (preferred): Navigate to the repository's **Security** tab -> **Advisories** -> **Report a vulnerability**.
2. **Direct Maintainer Email**: Send details to `ahmed.esmail.gm@gmail.com` with the subject line `[SECURITY] Evently: <short summary>`.

### What to Include

To help us reproduce and resolve the issue quickly, please include:

- A clear description of the vulnerability and potential impact.
- Affected module(s) or files (e.g., `Evently.Api`, `Evently.Modules.Users`, `Evently.Common.Infrastructure`).
- Step-by-step reproduction instructions or a minimal proof of concept.
- Suggested remediation or patch, if available.

### Response Timeline

- **Acknowledgment**: Within **72 hours** of your report.
- **Triage & Assessment**: Within **7 days**, with confirmation of severity and expected fix timeline.
- **Disclosure**: Coordinated disclosure once a fix has been released and verified.

---

## Note on Local Development Credentials

The credentials present in `docker-compose.yml`, `.files/evently-realm-export.json`, and `*.Development.json` (such as local PostgreSQL and Keycloak development settings) are strictly for **local development and automated testing** and must never be reused in production deployments. Always inject production secrets via environment variables, secret managers, or .NET User Secrets.
