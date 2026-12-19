# Evently Helm Chart

Production-grade Kubernetes Helm chart for **Evently** (.NET 10 LTS Modular Monolith), designed for zero-downtime rolling updates, Pod Security Standards (`Restricted`), and automated EF Core database migrations via Helm hooks.

## Architecture & Migration Workflow

In production Kubernetes deployments, **startup migrations are disabled by default** (`config.applyMigrationsOnStartup: "false"` -> `Database__ApplyMigrationsOnStartup="false"`). Running `context.Database.Migrate()` on API container startup creates DDL lock contention across concurrent replicas, requires elevated schema-altering privileges on the runtime API database user, and delays readiness probes.

Instead, Evently separates database migrations into **self-contained EF Core 10 migration bundles** executed by a hardened Kubernetes `batch/v1` `Job` configured as a Helm `pre-install,pre-upgrade` hook (`templates/migration-hook-job.yaml`):

1. **Build self-contained bundles** for every module (`Users`, `Events`, `Ticketing`, `Attendance`) into `artifacts/migrations/` using `scripts/build-migration-bundles.sh` (Linux/macOS/CI) or `scripts/build-migration-bundles.ps1` (Windows/PowerShell).
2. **Package the migration runner image** using `src/API/Evently.Api/Dockerfile.migrations`, which copies only the self-contained executables (`efbundle-*`), required runtime config files, `run-migrations.sh`, and `manifest.json` into a minimal, non-root `mcr.microsoft.com/dotnet/runtime-deps:10.0` container.
3. **Execute before rollout** on `helm install` / `helm upgrade` with `--set migrations.enabled=true`:
   - Helm runs the `<release>-migrate` Job (`helm.sh/hook-weight: "-5"`) before updating the API Deployment.
   - `run-migrations.sh` validates `ConnectionStrings__Database` and applies every module bundle sequentially with fail-fast semantics (`set -eu`).
   - If any migration fails, Helm aborts the upgrade before rolling out new API pods and preserves the failed Job (`hookDeletePolicy: "before-hook-creation,hook-succeeded"`) so operators can inspect logs.

---

## Building Migration Bundles

### Local / CI Scripts

Install the EF Core 10 CLI tool once if not already installed:

```bash
dotnet tool install --global dotnet-ef --version "10.*"
```

**Linux / macOS (Bash):**

```bash
./scripts/build-migration-bundles.sh \
  --runtime linux-x64 \
  --configuration Release \
  --output artifacts/migrations
```

**Windows (PowerShell):**

```powershell
./scripts/build-migration-bundles.ps1 `
  -Runtime linux-x64 `
  -Configuration Release `
  -OutputDir artifacts/migrations
```

This generates:
- `artifacts/migrations/efbundle-users` (`users` schema — `UsersDbContext`)
- `artifacts/migrations/efbundle-events` (`events` schema — `EventsDbContext`)
- `artifacts/migrations/efbundle-ticketing` (`ticketing` schema — `TicketingDbContext`)
- `artifacts/migrations/efbundle-attendance` (`attendance` schema — `AttendanceDbContext`)
- `artifacts/migrations/run-migrations.sh` (POSIX `/bin/sh` fail-fast runner with UTC timestamps)
- `artifacts/migrations/manifest.json` (module order, DbContext, SHA-256 checksums, and file sizes)

### Container Image

Build the migration runner image from the repository root:

```bash
docker build \
  -f src/API/Evently.Api/Dockerfile.migrations \
  -t ghcr.io/ahmed-esmail/evently-migrations:1.0.0 \
  .
```

Run standalone migrations against any PostgreSQL instance:

```bash
docker run --rm \
  -e ConnectionStrings__Database="Host=postgres;Port=5432;Database=evently;Username=evently_migrator;Password=..." \
  ghcr.io/ahmed-esmail/evently-migrations:1.0.0
```

Enable verbose EF Core SQL logging by setting `-e MIGRATIONS_VERBOSE=true`.

---

## Deploying with the Helm Pre-Upgrade Migration Hook

### Prerequisites

Create a Kubernetes Secret containing `ConnectionStrings__Database` (and the remaining API runtime keys shown in `deploy/kubernetes/secret.example.yaml`):

```bash
kubectl create namespace evently
kubectl -n evently create secret generic evently-api-secrets \
  --from-literal=ConnectionStrings__Database="Host=postgres.evently.svc.cluster.local;Port=5432;Database=evently;Username=evently;Password=CHANGE_ME" \
  --from-literal=ConnectionStrings__Cache="redis.evently.svc.cluster.local:6379,password=CHANGE_ME" \
  --from-literal=Authentication__MetadataAddress="https://identity.example.com/realms/evently/.well-known/openid-configuration" \
  --from-literal=KeyCloak__HealthUrl="https://identity.example.com/health/"
```

> **Least-Privilege Tip:** You can provide a separate Secret with DDL privileges exclusively for migrations by setting `migrations.existingSecretName` while keeping the API Deployment's `existingSecretName` scoped to DML-only database credentials.

### Install / Upgrade

**Upgrading an existing release (or fresh install with a pre-created ServiceAccount):**

```bash
helm upgrade --install evently deploy/helm/evently \
  --namespace evently \
  --set existingSecretName=evently-api-secrets \
  --set migrations.enabled=true \
  --set image.tag=1.0.0 \
  --set migrations.image.tag=1.0.0 \
  --wait
```

> **Fresh Install Note (`pre-install` + `serviceAccount.create=true`):** Helm executes `pre-install` hooks *before* creating regular chart resources such as the chart-managed `ServiceAccount`. On a brand-new release where `serviceAccount.create=true`, either pass `--set migrations.serviceAccountName=default` for the initial install or pre-create the ServiceAccount and set `serviceAccount.create=false`.

---

## Migration Configuration Reference (`values.yaml`)

| Key | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `config.applyMigrationsOnStartup` | string | `"false"` | Sets `Database__ApplyMigrationsOnStartup` in the API ConfigMap. Keep `"false"` in Kubernetes. |
| `migrations.enabled` | bool | `false` | Enables the `pre-install,pre-upgrade` EF Core migration hook `Job`. |
| `migrations.image.repository` | string | `ghcr.io/ahmed-esmail/evently-migrations` | Migration runner container image repository. |
| `migrations.image.pullPolicy` | string | `IfNotPresent` | Image pull policy for the migration Job container. |
| `migrations.image.tag` | string | `""` | Image tag (falls back to `image.tag`, then `Chart.AppVersion`). |
| `migrations.hookWeight` | string | `"-5"` | Helm hook execution weight. |
| `migrations.hookDeletePolicy` | string | `"before-hook-creation,hook-succeeded"` | Deletes previous jobs before each run and cleans up successful jobs while keeping failed jobs for debugging. |
| `migrations.backoffLimit` | int | `3` | Maximum Kubernetes Job retry attempts on failure. |
| `migrations.activeDeadlineSeconds` | int | `300` | Maximum execution time (seconds) before Kubernetes terminates the Job. |
| `migrations.ttlSecondsAfterFinished` | int/null | `null` | Optional TTL to auto-clean finished/failed Jobs after N seconds. |
| `migrations.serviceAccountName` | string | `""` | Optional ServiceAccount override for the migration Job (defaults to chart ServiceAccount). |
| `migrations.existingSecretName` | string | `""` | Dedicated Secret containing `ConnectionStrings__Database` (falls back to top-level `existingSecretName`). |
| `migrations.secretKey` | string | `"ConnectionStrings__Database"` | Key inside the Secret providing the PostgreSQL connection string. |
| `migrations.extraEnv` | list | `[]` | Additional container environment variables (e.g., `MIGRATIONS_VERBOSE: "true"`). |
| `migrations.podSecurityContext` | object | Restricted PSS (UID `1654`) | Pod-level security context (`runAsNonRoot: true`, `RuntimeDefault` seccomp). |
| `migrations.securityContext` | object | Restricted PSS | Container security context (`readOnlyRootFilesystem: true`, `allowPrivilegeEscalation: false`, `drop: [ALL]`). |
| `migrations.resources` | object | `100m/128Mi` req, `500m/512Mi` lim | CPU/memory requests and limits for the migration container. |

---

## Validation & Troubleshooting

Validate chart lint and rendered manifests locally:

```bash
helm lint --strict deploy/helm/evently

# Default rendering (migrations disabled)
helm template evently deploy/helm/evently \
  --set existingSecretName=evently-api-secrets

# Migrations enabled rendering
helm template evently deploy/helm/evently \
  --set existingSecretName=evently-api-secrets \
  --set migrations.enabled=true
```

Inspect logs if a migration hook fails during `helm upgrade`:

```bash
kubectl -n evently get jobs -l app.kubernetes.io/component=migrations
kubectl -n evently logs job/evently-migrate
```

EF Core migration bundles are **idempotent** (each module tracks applied migrations in its own `<schema>.__EFMigrationsHistory` table), so re-running `helm upgrade` after fixing a database connectivity or schema issue safely resumes from the first unapplied migration.
