# Evently Observability Stack (LGTM + OpenTelemetry Collector)

This directory contains a complete, pre-provisioned **Grafana + Prometheus + Loki + Tempo + OpenTelemetry Collector** observability stack that runs alongside Evently's existing **Seq** and **Jaeger** containers via the `observability` Docker Compose profile.

## Architecture

```mermaid
flowchart LR
    API["Evently.Api (.NET 11)\nOTel service.name = Evently\nSerilog Application = Evently.Api"]

    API -->|"OTLP gRPC :4317 / HTTP :4318\n(Traces, Metrics, Logs)"| OTEL["OpenTelemetry Collector\nevently.otel-collector\n(host :4327 / :4328)"]
    API -->|"Serilog Sink\n(Optional parallel logs)"| SEQ["Seq\nevently.seq\n(host :8081 / :5341)"]

    OTEL -->|"OTLP gRPC :4317\n(Primary traces)"| TEMPO["Grafana Tempo\nevently.tempo\n(host :3200)"]
    OTEL -->|"OTLP gRPC :4317\n(Best-effort fan-out)"| JAEGER["Jaeger All-in-One\nevently.jaeger\n(host :16686)"]
    OTEL -->|"Prometheus Scrape :8889/metrics\n(+ Collector internal :8888)"| PROM["Prometheus\nevently.prometheus\n(host :9090)"]
    OTEL -->|"OTLP HTTP :3100/otlp\n(Structured metadata enabled)"| LOKI["Grafana Loki\nevently.loki\n(host :3100)"]

    TEMPO -->|"metrics_generator remote_write\n(span-metrics, service-graphs, exemplars)"| PROM

    PROM --> GRAFANA["Grafana\nevently.grafana\n(host :3000)"]
    LOKI --> GRAFANA
    TEMPO --> GRAFANA
```

## Ports & Service Endpoints

All observability ports are chosen to have **zero collisions** with `docker-compose.yml` (`5000`, `5001`, `5432`, `6379`, `5341`, `8081`, `4317`, `4318`, `16686`, `5672`, `15672`, `18080`).

| Service | Container Name | Host Port | Container Port | Endpoint / Purpose |
| :--- | :--- | :---: | :---: | :--- |
| **Grafana** | `Evently.Grafana` | `3000` | `3000` | `http://localhost:3000` — Pre-provisioned UI (`admin` / `admin`) with Evently Overview home dashboard |
| **Prometheus** | `Evently.Prometheus` | `9090` | `9090` | `http://localhost:9090` — Metrics UI, PromQL API, SLO alerts, Remote Write receiver (`/api/v1/write`) |
| **Loki** | `Evently.Loki` | `3100` | `3100` | `http://localhost:3100` — Log query API & native OTLP log ingestion (`/otlp`) |
| **Tempo** | `Evently.Tempo` | `3200` | `3200` | `http://localhost:3200` — TraceQL query API (internal OTLP `:4317` / `:4318` kept inside Docker network) |
| **OTel Collector (gRPC)** | `Evently.OtelCollector` | `4327` | `4317` | `http://localhost:4327` — OTLP gRPC receiver for host-run services |
| **OTel Collector (HTTP)** | `Evently.OtelCollector` | `4328` | `4318` | `http://localhost:4328` — OTLP HTTP receiver for host-run services |
| **OTel Collector (Metrics)** | `Evently.OtelCollector` | `8889` | `8889` | `http://localhost:8889/metrics` — Prometheus exporter scrape endpoint |
| **OTel Collector (Health)** | `Evently.OtelCollector` | `13133` | `13133` | `http://localhost:13133/` — Collector `health_check` extension |

## Startup Commands

### 1. Launch Full Stack with Observability Profile

```bash
docker compose -f docker-compose.yml -f docker-compose.observability.yml --profile observability up -d
```

To route `Evently.Api` telemetry through the OTel Collector (instead of directly to Jaeger), set `OTEL_EXPORTER_OTLP_ENDPOINT=http://evently.otel-collector:4317` in your environment or `.env` file:

```bash
OTEL_EXPORTER_OTLP_ENDPOINT=http://evently.otel-collector:4317 \
  docker compose -f docker-compose.yml -f docker-compose.observability.yml --profile observability up -d
```

> **Note:** On PowerShell:
> ```powershell
> $env:OTEL_EXPORTER_OTLP_ENDPOINT = "http://evently.otel-collector:4317"
> docker compose -f docker-compose.yml -f docker-compose.observability.yml --profile observability up -d
> ```

### 2. Combine with RabbitMQ Profile

```bash
docker compose -f docker-compose.yml -f docker-compose.observability.yml --profile observability --profile rabbitmq up -d
```

### 3. Run Only the Observability Stack (with `Evently.Api` Running Locally on Host)

```bash
# Start observability containers
docker compose -f docker-compose.observability.yml --profile observability up -d

# Point local dotnet run to the OTel Collector host gRPC port (:4327)
OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4327 dotnet run --project src/API/Evently.Api/Evently.Api.csproj
```

### 4. Tear Down (Keeping or Removing Volumes)

```bash
# Stop containers, keep Prometheus/Loki/Tempo/Grafana volumes
docker compose -f docker-compose.yml -f docker-compose.observability.yml --profile observability down

# Stop containers and wipe observability data volumes
docker compose -f docker-compose.yml -f docker-compose.observability.yml --profile observability down -v
```

## OTLP Routing & Codebase Alignment

- **Service Name**: `Evently.Api` configures OpenTelemetry in `src/Common/Evently.Common.Infrastructure/InfrastructureConfiguration.cs` using `DiagnosticsConfig.ServiceName` (`"Evently"`), while Serilog sets `"Application": "Evently.Api"`. Both Prometheus alerts and the Grafana dashboard match `service_name=~"Evently|Evently\\.Api"` so metrics, logs, and traces correlate seamlessly whether using the default name or an `OTEL_SERVICE_NAME=Evently.Api` override.
- **Traces Fan-Out (Tempo + Jaeger)**: `otel-collector-config.yaml` sends incoming OTLP traces to `evently.tempo:4317` (primary) **and** fans them out to `evently.jaeger:4317` with bounded retry/queue settings. Both Grafana Explore/Tempo (`:3000`) and Jaeger UI (`:16686`) stay populated simultaneously, and stopping Jaeger will not block Tempo.
- **Metrics & Exemplars**:
  - `Evently.Api` exports ASP.NET Core (`http.server.request.duration`, `http.server.active_requests`), HttpClient, .NET Runtime (`process.runtime.dotnet.*`), Npgsql (`db.client.connections.*`, `db.client.commands.*`), and custom Evently business & messaging meters (`Evently.Common`, `Evently.Idempotency`, `Evently.Ticketing`, `Evently.Events`, `Evently.Attendance`) over OTLP.
  - Provisioned Grafana dashboards include `evently-overview.json` (RED, runtime, DB, logs) and `evently-business.json` (reservation funnels, payment success/latency, inventory contention, refund durations, check-in outcomes, saga durations/timeouts, outbox/inbox backlog age, and dead-letter activity).
  - The OTel Collector exposes them on `:8889/metrics` with `resource_to_telemetry_conversion: enabled` and OpenMetrics exemplars enabled.
  - Tempo's `metrics_generator` computes `span-metrics` and `service-graphs` and remote-writes them to Prometheus (`/api/v1/write`) with `send_exemplars: true`.
- **Logs & Trace Correlation**:
  - Loki 3 is configured with `schema: v13` (TSDB) and `allow_structured_metadata: true` to natively accept OTLP logs at `http://evently.loki:3100/otlp`.
  - `LogContextTraceLoggingMiddleware` enriches logs with `TraceId` and `CorrelationIdMiddleware` tags spans with `correlation.id`.
  - Grafana datasources are pre-wired with **Traces-to-Logs** (`TraceId` / `trace_id`), **Traces-to-Metrics**, **Logs-to-Traces** (derived fields), and **Metrics-to-Traces** (Prometheus exemplars -> Tempo).

## Alerting Rules (`prometheus/alerts.yml`)

### Platform & SLO Alerts (`evently.slo.alerts`)

| Alert | Threshold | Window | Severity |
| :--- | :--- | :---: | :---: |
| `High5xxErrorRate` | HTTP 5xx ratio > 5% (when RPS > 0.01) | `5m` | `critical` |
| `HighP95Latency` | Route HTTP p95 latency > 500ms | `5m` | `warning` |
| `EventlyApiDown` | Collector scrape down or `target_info` absent | `2m` | `critical` |
| `HighGcPauseTime` | .NET GC pause time > 10% of wall-clock time | `5m` | `warning` |
| `NpgsqlConnectionPoolSaturation` | Used Npgsql connections > 85% of pool max | `5m` | `warning` |
| `OutboxDeadLetterDetected` | Any outbox message dead-lettered in 15m | `1m` | `critical` |
| `InboxDeadLetterDetected` | Any inbox message dead-lettered in 15m | `1m` | `critical` |
| `HighRateLimitRejectionRate` | HTTP 429 rejections > 5 req/s | `5m` | `warning` |

### Business & Workflow Alerts (`evently.business.alerts`)

| Alert | Threshold | Window | Severity |
| :--- | :--- | :---: | :---: |
| `HighPaymentFailureRate` | Payment failed/timeout ratio > 5% | `5m` | `critical` |
| `HighReservationExpirationRate` | Expired/created reservation ratio > 40% | `10m` | `warning` |
| `HighInventoryContentionRate` | Inventory `lock_contention` > 5/sec | `5m` | `warning` |
| `OutboxBacklogAgeHigh` | Oldest unprocessed outbox message > 60s | `3m` | `critical` |
| `CancelEventSagaTimedOut` | Any `cancel_event` saga timeout in 15m | `1m` | `critical` |
| `HighDuplicateCheckInRate` | Duplicate check-in ratio > 10% | `5m` | `warning` |

## Directory Layout

```text
deploy/observability/
├── README.md
├── grafana/
│   ├── dashboards/
│   │   ├── evently-business.json
│   │   └── evently-overview.json
│   └── provisioning/
│       ├── dashboards/
│       │   └── dashboards.yaml
│       └── datasources/
│           └── datasources.yaml
├── loki/
│   └── loki-config.yaml
├── otel-collector/
│   └── otel-collector-config.yaml
├── prometheus/
│   ├── alerts.yml
│   └── prometheus.yml
└── tempo/
    └── tempo-config.yaml
```
