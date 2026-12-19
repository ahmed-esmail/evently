# Evently Load & Stress Testing Suite

Evently includes an automated load and stress testing suite combining **k6** (HTTP traffic profiles + regression CLI) and **NBomber** (.NET 10 in-process scenario runner + xUnit baseline evaluator), both backed by a single shared performance baseline contract in [`test/load/k6/baselines.json`](./k6/baselines.json).

## Layout

| Path | Purpose |
| :--- | :--- |
| `test/load/k6/baselines.json` | Single source of truth for latency (`p50Ms`, `p95Ms`, `p99Ms`), error rate (`maxErrorRate`), throughput (`minRps`), and regression tolerance (`maxRegressionPercent`) across profiles and key Evently routes. |
| `test/load/k6/lib/config.js` | Environment configuration, baseline loader, and k6 threshold builder. |
| `test/load/k6/lib/helpers.js` | Keycloak OIDC token acquisition, `X-Api-Version` / `X-Idempotency-Key` header builders, custom metrics, and JSON summary export (`handleSummary`). |
| `test/load/k6/smoke.js` | Fast 2-VU sanity profile (30s) verifying liveness, readiness, and core endpoints. |
| `test/load/k6/load.js` | Sustained 20-VU steady-state workload (~3.5m) with realistic read/write traffic mix. |
| `test/load/k6/stress.js` | Progressive ramp up to 150 VUs (~5.5m) to uncover saturation points and resource limits. |
| `test/load/k6/spike.js` | Sudden 10 -> 120 -> 10 VU traffic burst (~2.5m) to verify surge absorption and recovery. |
| `test/load/k6/check-regression.mjs` | Zero-dependency Node.js (`>=18`) CLI comparing k6 JSON summaries against `baselines.json` and failing with a diff table on regressions. |
| `test/Evently.LoadTests/` | .NET 10 NBomber + xUnit project containing `PerformanceBaselineEvaluator`, fast unit tests, and `[Trait("Category", "Load")]` live NBomber scenarios. |
| `.github/workflows/load-tests.yml` | Scheduled (weekly) and manual (`workflow_dispatch`) CI workflow validating the suite and optionally executing k6 + NBomber against a target environment. |

## Prerequisites

- **Running Evently stack**: `docker compose up -d` (PostgreSQL, Redis, Keycloak, Seq, and `Evently.Api` on `http://localhost:5000`).
- **k6**: [Install k6](https://grafana.com/docs/k6/latest/set-up/install-k6/).
- **Node.js >= 18**: Required only for `check-regression.mjs`.
- **.NET 10 SDK**: Required for `test/Evently.LoadTests`.

> **Rate Limiting Note**: `Evently.Api` enables a global fixed-window rate limiter (`RateLimiting:PermitLimit`, default `100` req / `60`s per client, exempting `/health*`). For `load`, `stress`, and `spike` profiles against a dedicated test environment, raise `RateLimiting:PermitLimit` (e.g., `10000`) or set `ACCEPT_RATE_LIMIT_STATUS=true` when intentionally testing rate-limit behavior.

## Running k6 Profiles

### Environment Variables

| Variable | Default | Description |
| :--- | :--- | :--- |
| `BASE_URL` | `http://localhost:5000` | Target Evently API base URL. |
| `API_VERSION` | `1` | Sent via the `X-Api-Version` header. |
| `AUTH_TOKEN` | *(empty)* | Pre-acquired JWT bearer token (skips Keycloak token exchange). |
| `KEYCLOAK_TOKEN_URL` | `http://localhost:18080/realms/evently/protocol/openid-connect/token` | OIDC token endpoint used when `KEYCLOAK_USERNAME` + `KEYCLOAK_PASSWORD` (or `KEYCLOAK_CLIENT_SECRET`) are set. |
| `KEYCLOAK_CLIENT_ID` | `evently-public-client` | Keycloak client ID. |
| `KEYCLOAK_USERNAME` / `KEYCLOAK_PASSWORD` | *(empty)* | Credentials for OIDC password grant. |
| `ENABLE_ORDER_WRITES` | `false` | Enables `POST /orders` with RFC 4122 `X-Idempotency-Key` UUIDs and replay verification. |
| `ENABLE_USER_REGISTRATION` | `false` | Enables `POST /users/register` synthetic user signups. |
| `SUMMARY_EXPORT_PATH` | *(empty)* | Output file path for structured JSON summary consumed by `check-regression.mjs`. |

### Examples

```bash
# 1. Smoke test (public health checks only)
k6 run \
  -e BASE_URL=http://localhost:5000 \
  -e SUMMARY_EXPORT_PATH=test/load/results/smoke-summary.json \
  test/load/k6/smoke.js

# 2. Steady-state load test with Keycloak password auth + idempotent orders
k6 run \
  -e BASE_URL=http://localhost:5000 \
  -e KEYCLOAK_USERNAME=milan@test.com \
  -e KEYCLOAK_PASSWORD=123456 \
  -e ENABLE_ORDER_WRITES=true \
  -e SUMMARY_EXPORT_PATH=test/load/results/load-summary.json \
  test/load/k6/load.js

# 3. Stress & Spike profiles
k6 run -e BASE_URL=http://localhost:5000 -e SUMMARY_EXPORT_PATH=test/load/results/stress-summary.json test/load/k6/stress.js
k6 run -e BASE_URL=http://localhost:5000 -e SUMMARY_EXPORT_PATH=test/load/results/spike-summary.json test/load/k6/spike.js
```

## Checking for Performance Regressions

```bash
node test/load/k6/check-regression.mjs \
  --summary test/load/results/load-summary.json \
  --profile load \
  --markdown test/load/results/load-regression.md
```

The checker compares `p50Ms`, `p95Ms`, `p99Ms`, `errorRate`, `rps`, and any per-route latency metrics against `test/load/k6/baselines.json` and exits with code `1` if any metric regresses past its configured `maxRegressionPercent` (or `maxErrorRate`).

## Running NBomber (.NET 10)

```bash
# Fast unit tests for baseline loading & regression evaluation (no running API required)
dotnet test test/Evently.LoadTests/Evently.LoadTests.csproj --configuration Release --filter "Category!=Load"

# Live NBomber scenarios against a running Evently API
EVENTLY_RUN_LIVE_LOAD_TESTS=true \
EVENTLY_BASE_URL=http://localhost:5000 \
EVENTLY_AUTH_TOKEN="<jwt-token>" \
dotnet test test/Evently.LoadTests/Evently.LoadTests.csproj --configuration Release --filter "Category=Load"
```

NBomber writes HTML and Markdown reports to `reports/nbomber` (overridable via `EVENTLY_NBOMBER_REPORT_FOLDER`).

## Updating Performance Baselines

1. Run the target profile against a clean, representative environment at least 3 times to filter warm-up jitter.
2. Update `test/load/k6/baselines.json` via pull request with observed metrics in the PR description.
3. Both k6 thresholds (`lib/config.js`), `check-regression.mjs`, and `Evently.LoadTests` automatically pick up the updated baselines.
