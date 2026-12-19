#!/usr/bin/env bash
set -euo pipefail

# Single source of truth for module EF Core migration bundles.
# Format: "Name|Schema|BundleName|DbContextFullName|InfrastructureCsproj"
# Execution order follows this array; append one line to onboard a new module (e.g., Audit).
MODULE_DEFINITIONS=(
  "Users|users|efbundle-users|Evently.Modules.Users.Infrastructure.Database.UsersDbContext|src/Modules/Users/Evently.Modules.Users.Infrastructure/Evently.Modules.Users.Infrastructure.csproj"
  "Events|events|efbundle-events|Evently.Modules.Events.Infrastructure.Database.EventsDbContext|src/Modules/Events/Evently.Modules.Events.Infrastructure/Evently.Modules.Events.Infrastructure.csproj"
  "Ticketing|ticketing|efbundle-ticketing|Evently.Modules.Ticketing.Infrastructure.Database.TicketingDbContext|src/Modules/Ticketing/Evently.Modules.Ticketing.Infrastructure/Evently.Modules.Ticketing.Infrastructure.csproj"
  "Attendance|attendance|efbundle-attendance|Evently.Modules.Attendance.Infrastructure.Database.AttendanceDbContext|src/Modules/Attendance/Evently.Modules.Attendance.Infrastructure/Evently.Modules.Attendance.Infrastructure.csproj"
  "Audit|audit|efbundle-audit|Evently.Modules.Audit.Infrastructure.Database.AuditDbContext|src/Modules/Audit/Evently.Modules.Audit.Infrastructure/Evently.Modules.Audit.Infrastructure.csproj"
)

RUNTIME="linux-x64"
CONFIGURATION="Release"
OUTPUT_DIR="artifacts/migrations"
STARTUP_PROJECT="src/API/Evently.Api/Evently.Api.csproj"
SELF_CONTAINED="true"
NO_BUILD="false"
SELECTED_MODULE_NAMES=()

usage() {
  cat <<EOF
Usage: $0 [options]

Builds self-contained EF Core migration bundles for Evently modules, copies
required runtime module configuration files, and emits run-migrations.sh and
manifest.json into the output directory.

Options:
  --runtime <rid>             Target runtime identifier (default: linux-x64)
  --configuration <config>    Build configuration: Debug or Release (default: Release)
  --output <dir>              Output directory (default: artifacts/migrations)
  --startup-project <path>    EF Core startup project (default: src/API/Evently.Api/Evently.Api.csproj)
  --module <name>             Build only the specified module (repeatable)
  --framework-dependent       Build framework-dependent bundles instead of self-contained
  --no-build                  Skip initial dotnet build of the startup project
  -h, --help                  Show this help message
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --runtime)
      RUNTIME="${2:?Missing value for --runtime}"
      shift 2
      ;;
    --configuration)
      CONFIGURATION="${2:?Missing value for --configuration}"
      shift 2
      ;;
    --output)
      OUTPUT_DIR="${2:?Missing value for --output}"
      shift 2
      ;;
    --startup-project)
      STARTUP_PROJECT="${2:?Missing value for --startup-project}"
      shift 2
      ;;
    --module)
      SELECTED_MODULE_NAMES+=("${2:?Missing value for --module}")
      shift 2
      ;;
    --framework-dependent)
      SELF_CONTAINED="false"
      shift
      ;;
    --no-build)
      NO_BUILD="true"
      shift
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    *)
      echo "Error: Unknown argument '$1'" >&2
      usage >&2
      exit 1
      ;;
  esac
done

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

if [[ "$OUTPUT_DIR" = /* ]]; then
  OUTPUT_FULL_PATH="$OUTPUT_DIR"
else
  OUTPUT_FULL_PATH="$REPO_ROOT/$OUTPUT_DIR"
fi

if [[ ! -f "$REPO_ROOT/$STARTUP_PROJECT" ]]; then
  echo "Error: Startup project not found: $REPO_ROOT/$STARTUP_PROJECT" >&2
  exit 1
fi

if ! dotnet ef --version >/dev/null 2>&1; then
  echo "Error: dotnet-ef CLI tool was not found. Install it with: dotnet tool install --global dotnet-ef --version \"10.*\"" >&2
  exit 1
fi

# Resolve selected module definitions
ACTIVE_DEFINITIONS=()
if [[ ${#SELECTED_MODULE_NAMES[@]} -gt 0 ]]; then
  for req in "${SELECTED_MODULE_NAMES[@]}"; do
    matched=""
    req_lower="$(printf '%s' "$req" | tr '[:upper:]' '[:lower:]')"
    for entry in "${MODULE_DEFINITIONS[@]}"; do
      IFS='|' read -r mod_name _ _ _ _ <<< "$entry"
      mod_lower="$(printf '%s' "$mod_name" | tr '[:upper:]' '[:lower:]')"
      if [[ "$mod_lower" == "$req_lower" ]]; then
        matched="$entry"
        break
      fi
    done
    if [[ -z "$matched" ]]; then
      echo "Error: Unknown module '$req'." >&2
      exit 1
    fi
    ACTIVE_DEFINITIONS+=("$matched")
  done
else
  ACTIVE_DEFINITIONS=("${MODULE_DEFINITIONS[@]}")
fi

for entry in "${ACTIVE_DEFINITIONS[@]}"; do
  IFS='|' read -r mod_name _ _ _ mod_project <<< "$entry"
  if [[ ! -f "$REPO_ROOT/$mod_project" ]]; then
    echo "Error: Module infrastructure project not found for '$mod_name': $REPO_ROOT/$mod_project" >&2
    exit 1
  fi
done

mkdir -p "$OUTPUT_FULL_PATH"

BINARY_EXT=""
if [[ "$RUNTIME" == win-* ]]; then
  BINARY_EXT=".exe"
fi

compute_sha256() {
  local file="$1"
  if command -v sha256sum >/dev/null 2>&1; then
    sha256sum "$file" | awk '{print $1}'
  elif command -v shasum >/dev/null 2>&1; then
    shasum -a 256 "$file" | awk '{print $1}'
  else
    echo "unavailable"
  fi
}

get_file_size() {
  local file="$1"
  wc -c < "$file" | tr -d '[:space:]'
}

json_escape() {
  printf '%s' "$1" | sed 's/\\/\\\\/g; s/"/\\"/g'
}

cd "$REPO_ROOT"

if [[ "$NO_BUILD" != "true" ]]; then
  echo "==> Building startup project ($CONFIGURATION): $STARTUP_PROJECT"
  dotnet build "$STARTUP_PROJECT" --configuration "$CONFIGURATION"
fi

TOTAL_COUNT="${#ACTIVE_DEFINITIONS[@]}"
INDEX=0
RUNNER_CALLS=""
MANIFEST_BUNDLES_JSON=""

for entry in "${ACTIVE_DEFINITIONS[@]}"; do
  INDEX=$((INDEX + 1))
  IFS='|' read -r mod_name mod_schema mod_bundle mod_context mod_project <<< "$entry"

  bundle_file="${mod_bundle}${BINARY_EXT}"
  bundle_path="$OUTPUT_FULL_PATH/$bundle_file"

  echo "==> [$INDEX/$TOTAL_COUNT] Building migration bundle for $mod_name ($mod_context) -> $bundle_file"

  ef_cmd=(
    dotnet ef migrations bundle
    --project "$mod_project"
    --startup-project "$STARTUP_PROJECT"
    --context "$mod_context"
    --configuration "$CONFIGURATION"
    --target-runtime "$RUNTIME"
    --output "$bundle_path"
    --force
    --no-build
  )

  if [[ "$SELF_CONTAINED" == "true" ]]; then
    ef_cmd+=(--self-contained)
  fi

  "${ef_cmd[@]}"

  if [[ ! -f "$bundle_path" ]]; then
    echo "Error: Expected migration bundle was not produced: $bundle_path" >&2
    exit 1
  fi

  chmod +x "$bundle_path"

  file_hash="$(compute_sha256 "$bundle_path")"
  file_size="$(get_file_size "$bundle_path")"

  RUNNER_CALLS="${RUNNER_CALLS}run_bundle \"${mod_name}\" \"${mod_schema}\" \"${bundle_file}\""$'\n'

  if [[ -n "$MANIFEST_BUNDLES_JSON" ]]; then
    MANIFEST_BUNDLES_JSON="${MANIFEST_BUNDLES_JSON},"$'\n'
  fi

  MANIFEST_BUNDLES_JSON="${MANIFEST_BUNDLES_JSON}    {
      \"order\": ${INDEX},
      \"module\": \"$(json_escape "$mod_name")\",
      \"schema\": \"$(json_escape "$mod_schema")\",
      \"dbContext\": \"$(json_escape "$mod_context")\",
      \"project\": \"$(json_escape "$mod_project")\",
      \"file\": \"$(json_escape "$bundle_file")\",
      \"sha256\": \"$(json_escape "$file_hash")\",
      \"sizeBytes\": ${file_size}
    }"
done

# Copy non-Development runtime configuration files needed by Evently.Api startup discovery
API_DIR="$(dirname "$REPO_ROOT/$STARTUP_PROJECT")"
CONFIG_FILES_JSON=""

append_config_json() {
  local name="$1"
  if [[ -n "$CONFIG_FILES_JSON" ]]; then
    CONFIG_FILES_JSON="${CONFIG_FILES_JSON}, "
  fi
  CONFIG_FILES_JSON="${CONFIG_FILES_JSON}\"$(json_escape "$name")\""
}

if [[ -f "$API_DIR/appsettings.json" ]]; then
  cp "$API_DIR/appsettings.json" "$OUTPUT_FULL_PATH/appsettings.json"
  append_config_json "appsettings.json"
fi

for cfg in "$API_DIR"/modules.*.json; do
  [[ -f "$cfg" ]] || continue
  cfg_name="$(basename "$cfg")"
  if [[ "$cfg_name" == *.Development.json ]]; then
    continue
  fi
  cp "$cfg" "$OUTPUT_FULL_PATH/$cfg_name"
  append_config_json "$cfg_name"
done

# Generate POSIX fail-fast runner script
RUNNER_PATH="$OUTPUT_FULL_PATH/run-migrations.sh"
cat > "$RUNNER_PATH" <<'EOF_HEADER'
#!/bin/sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
cd "$SCRIPT_DIR"

timestamp() {
    date -u +"%Y-%m-%dT%H:%M:%SZ"
}

log() {
    printf '[%s] [evently-migrations] %s\n' "$(timestamp)" "$*"
}

if [ -z "${ConnectionStrings__Database:-}" ]; then
    log "ERROR: ConnectionStrings__Database environment variable is required and cannot be empty." >&2
    exit 1
fi

# Ensure Evently.Api host configuration initializes cleanly when only ConnectionStrings__Database is provided
export ASPNETCORE_ENVIRONMENT="${ASPNETCORE_ENVIRONMENT:-Production}"
export Database__ApplyMigrationsOnStartup="false"
export MessageBroker__Transport="${MessageBroker__Transport:-InMemory}"
export ConnectionStrings__Cache="${ConnectionStrings__Cache:-localhost:6379,abortConnect=true,connectTimeout=200}"
export KeyCloak__HealthUrl="${KeyCloak__HealthUrl:-http://localhost:8080/health/}"
export DOTNET_BUNDLE_EXTRACT_BASE_DIR="${DOTNET_BUNDLE_EXTRACT_BASE_DIR:-/tmp/dotnet-bundle}"

VERBOSE_FLAG=""
if [ "${MIGRATIONS_VERBOSE:-false}" = "true" ] || [ "${1:-}" = "--verbose" ]; then
    VERBOSE_FLAG="--verbose"
fi

run_bundle() {
    module_name="$1"
    schema_name="$2"
    bundle_file="$3"
    bundle_path="$SCRIPT_DIR/$bundle_file"

    if [ ! -x "$bundle_path" ]; then
        log "ERROR: Migration bundle not found or not executable: $bundle_path" >&2
        exit 1
    fi

    start_epoch=$(date +%s)
    log "Applying migrations for module '$module_name' (schema: $schema_name, bundle: $bundle_file)..."

    if [ -n "$VERBOSE_FLAG" ]; then
        "$bundle_path" --connection "${ConnectionStrings__Database}" "$VERBOSE_FLAG"
    else
        "$bundle_path" --connection "${ConnectionStrings__Database}"
    fi

    end_epoch=$(date +%s)
    elapsed=$((end_epoch - start_epoch))
    log "Completed migrations for module '$module_name' in ${elapsed}s."
}

total_start=$(date +%s)
log "Starting Evently database migrations (environment: ${ASPNETCORE_ENVIRONMENT})..."

EOF_HEADER

printf '%s\n' "$RUNNER_CALLS" >> "$RUNNER_PATH"

cat >> "$RUNNER_PATH" <<'EOF_FOOTER'
total_end=$(date +%s)
total_elapsed=$((total_end - total_start))
log "All Evently module migrations applied successfully in ${total_elapsed}s."
EOF_FOOTER

chmod +x "$RUNNER_PATH"

# Generate manifest.json
MANIFEST_PATH="$OUTPUT_FULL_PATH/manifest.json"
GENERATED_AT_UTC="$(date -u +"%Y-%m-%dT%H:%M:%SZ")"

cat > "$MANIFEST_PATH" <<EOF_MANIFEST
{
  "generatedAtUtc": "${GENERATED_AT_UTC}",
  "runtime": "$(json_escape "$RUNTIME")",
  "configuration": "$(json_escape "$CONFIGURATION")",
  "selfContained": ${SELF_CONTAINED},
  "startupProject": "$(json_escape "$STARTUP_PROJECT")",
  "runner": "run-migrations.sh",
  "configFiles": [${CONFIG_FILES_JSON}],
  "bundles": [
${MANIFEST_BUNDLES_JSON}
  ]
}
EOF_MANIFEST

echo ""
echo "Successfully generated ${TOTAL_COUNT} EF Core migration bundle(s) in ${OUTPUT_FULL_PATH}"
echo "  Runner:   ${RUNNER_PATH}"
echo "  Manifest: ${MANIFEST_PATH}"
