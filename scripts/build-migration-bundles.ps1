<#
.SYNOPSIS
    Builds self-contained EF Core migration bundles for all Evently modules.

.DESCRIPTION
    Generates standalone executable EF Core migration bundles into artifacts/migrations/
    for every module defined in the data-driven module table, copies required runtime
    module configuration files, and emits a POSIX-compatible fail-fast runner script
    (run-migrations.sh) plus an integrity manifest (manifest.json).

    To include a new module (for example, Audit), add a single entry to
    $ModuleDefinitions below.

.EXAMPLE
    ./scripts/build-migration-bundles.ps1

.EXAMPLE
    ./scripts/build-migration-bundles.ps1 -Runtime linux-arm64 -Configuration Release -OutputDir artifacts/migrations

.EXAMPLE
    ./scripts/build-migration-bundles.ps1 -Modules Users,Events -NoBuild
#>
[CmdletBinding()]
param(
    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string]$Runtime = 'linux-x64',

    [Parameter()]
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string]$OutputDir = 'artifacts/migrations',

    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string]$StartupProject = 'src/API/Evently.Api/Evently.Api.csproj',

    [Parameter()]
    [string[]]$Modules = @(),

    [Parameter()]
    [bool]$SelfContained = $true,

    [Parameter()]
    [switch]$NoBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Single source of truth for module EF Core migration bundles.
# Execution order follows this table; append a single entry to onboard a new module.
$ModuleDefinitions = @(
    [ordered]@{
        Name    = 'Users'
        Schema  = 'users'
        Bundle  = 'efbundle-users'
        Context = 'Evently.Modules.Users.Infrastructure.Database.UsersDbContext'
        Project = 'src/Modules/Users/Evently.Modules.Users.Infrastructure/Evently.Modules.Users.Infrastructure.csproj'
    }
    [ordered]@{
        Name    = 'Events'
        Schema  = 'events'
        Bundle  = 'efbundle-events'
        Context = 'Evently.Modules.Events.Infrastructure.Database.EventsDbContext'
        Project = 'src/Modules/Events/Evently.Modules.Events.Infrastructure/Evently.Modules.Events.Infrastructure.csproj'
    }
    [ordered]@{
        Name    = 'Ticketing'
        Schema  = 'ticketing'
        Bundle  = 'efbundle-ticketing'
        Context = 'Evently.Modules.Ticketing.Infrastructure.Database.TicketingDbContext'
        Project = 'src/Modules/Ticketing/Evently.Modules.Ticketing.Infrastructure/Evently.Modules.Ticketing.Infrastructure.csproj'
    }
    [ordered]@{
        Name    = 'Attendance'
        Schema  = 'attendance'
        Bundle  = 'efbundle-attendance'
        Context = 'Evently.Modules.Attendance.Infrastructure.Database.AttendanceDbContext'
        Project = 'src/Modules/Attendance/Evently.Modules.Attendance.Infrastructure/Evently.Modules.Attendance.Infrastructure.csproj'
    }
    [ordered]@{
        Name    = 'Audit'
        Schema  = 'audit'
        Bundle  = 'efbundle-audit'
        Context = 'Evently.Modules.Audit.Infrastructure.Database.AuditDbContext'
        Project = 'src/Modules/Audit/Evently.Modules.Audit.Infrastructure/Evently.Modules.Audit.Infrastructure.csproj'
    }
)

function Write-Utf8LfFile {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Path,

        [Parameter(Mandatory = $true)]
        [string]$Content
    )

    $normalized = $Content -replace "`r`n", "`n"
    [System.IO.File]::WriteAllText($Path, $normalized, [System.Text.UTF8Encoding]::new($false))
}

function Invoke-Dotnet {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed with exit code ${LASTEXITCODE}: dotnet $($Arguments -join ' ')"
    }
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$startupProjectFullPath = Join-Path $repoRoot $StartupProject

if (-not (Test-Path -LiteralPath $startupProjectFullPath)) {
    throw "Startup project not found: $startupProjectFullPath"
}

# Verify dotnet-ef CLI tool is installed
$null = & dotnet ef --version 2>$null
if ($LASTEXITCODE -ne 0) {
    throw "dotnet-ef CLI tool was not found. Install it with: dotnet tool install --global dotnet-ef --version `"10.*`""
}

# Filter modules if -Modules was supplied
$selectedModules = @()
if ($Modules.Count -gt 0) {
    $requested = $Modules | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' }
    foreach ($moduleName in $requested) {
        $match = $ModuleDefinitions | Where-Object { $_.Name -ieq $moduleName }
        if (-not $match) {
            $validNames = ($ModuleDefinitions | ForEach-Object { $_.Name }) -join ', '
            throw "Unknown module '$moduleName'. Valid modules: $validNames"
        }
        $selectedModules += $match
    }
}
else {
    $selectedModules = $ModuleDefinitions
}

foreach ($module in $selectedModules) {
    $projectFullPath = Join-Path $repoRoot $module.Project
    if (-not (Test-Path -LiteralPath $projectFullPath)) {
        throw "Module infrastructure project not found for '$($module.Name)': $projectFullPath"
    }
}

$outputFullPath = if ([System.IO.Path]::IsPathRooted($OutputDir)) {
    $OutputDir
}
else {
    Join-Path $repoRoot $OutputDir
}

New-Item -ItemType Directory -Path $outputFullPath -Force | Out-Null

$binaryExtension = if ($Runtime -like 'win-*') { '.exe' } else { '' }

Push-Location $repoRoot
try {
    if (-not $NoBuild) {
        Write-Host "==> Building startup project ($Configuration): $StartupProject" -ForegroundColor Cyan
        Invoke-Dotnet -Arguments @(
            'build'
            $StartupProject
            '--configuration', $Configuration
        )
    }

    $manifestBundles = [System.Collections.Generic.List[object]]::new()
    $runnerEntries = [System.Collections.Generic.List[string]]::new()
    $order = 0

    foreach ($module in $selectedModules) {
        $order++
        $bundleFileName = "$($module.Bundle)$binaryExtension"
        $bundleOutputPath = Join-Path $outputFullPath $bundleFileName

        Write-Host "==> [$order/$($selectedModules.Count)] Building migration bundle for $($module.Name) ($($module.Context)) -> $bundleFileName" -ForegroundColor Cyan

        $efArgs = [System.Collections.Generic.List[string]]::new()
        $efArgs.AddRange([string[]]@(
            'ef', 'migrations', 'bundle',
            '--project', $module.Project,
            '--startup-project', $StartupProject,
            '--context', $module.Context,
            '--configuration', $Configuration,
            '--target-runtime', $Runtime,
            '--output', $bundleOutputPath,
            '--force',
            '--no-build'
        ))

        if ($SelfContained) {
            $efArgs.Add('--self-contained')
        }

        Invoke-Dotnet -Arguments $efArgs.ToArray()

        if (-not (Test-Path -LiteralPath $bundleOutputPath)) {
            throw "Expected migration bundle was not produced: $bundleOutputPath"
        }

        $fileInfo = Get-Item -LiteralPath $bundleOutputPath
        $hash = (Get-FileHash -LiteralPath $bundleOutputPath -Algorithm SHA256).Hash.ToLowerInvariant()

        $manifestBundles.Add([ordered]@{
            order     = $order
            module    = $module.Name
            schema    = $module.Schema
            dbContext = $module.Context
            project   = $module.Project
            file      = $bundleFileName
            sha256    = $hash
            sizeBytes = $fileInfo.Length
        })

        $runnerEntries.Add("run_bundle `"$($module.Name)`" `"$($module.Schema)`" `"$bundleFileName`"")
    }

    # Copy non-Development runtime configuration files needed by Evently.Api startup discovery
    $apiDir = Split-Path -Parent $startupProjectFullPath
    $configFiles = [System.Collections.Generic.List[string]]::new()
    $appsettingsPath = Join-Path $apiDir 'appsettings.json'
    if (Test-Path -LiteralPath $appsettingsPath) {
        Copy-Item -LiteralPath $appsettingsPath -Destination (Join-Path $outputFullPath 'appsettings.json') -Force
        $configFiles.Add('appsettings.json')
    }

    Get-ChildItem -LiteralPath $apiDir -Filter 'modules.*.json' -File |
        Where-Object { $_.Name -notlike '*.Development.json' } |
        Sort-Object Name |
        ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $outputFullPath $_.Name) -Force
            $configFiles.Add($_.Name)
        }

    # Generate POSIX fail-fast runner script (LF line endings for Linux containers)
    $runnerPath = Join-Path $outputFullPath 'run-migrations.sh'
    $runnerBody = ($runnerEntries -join "`n")
    $runnerContent = @"
#!/bin/sh
set -eu

SCRIPT_DIR=`$(CDPATH= cd -- "`$(dirname -- "`$0")" && pwd)
cd "`$SCRIPT_DIR"

timestamp() {
    date -u +"%Y-%m-%dT%H:%M:%SZ"
}

log() {
    printf '[%s] [evently-migrations] %s\n' "`$(timestamp)" "`$*"
}

if [ -z "`${ConnectionStrings__Database:-}" ]; then
    log "ERROR: ConnectionStrings__Database environment variable is required and cannot be empty." >&2
    exit 1
fi

# Ensure Evently.Api host configuration initializes cleanly when only ConnectionStrings__Database is provided
export ASPNETCORE_ENVIRONMENT="`${ASPNETCORE_ENVIRONMENT:-Production}"
export Database__ApplyMigrationsOnStartup="false"
export MessageBroker__Transport="`${MessageBroker__Transport:-InMemory}"
export ConnectionStrings__Cache="`${ConnectionStrings__Cache:-localhost:6379,abortConnect=true,connectTimeout=200}"
export KeyCloak__HealthUrl="`${KeyCloak__HealthUrl:-http://localhost:8080/health/}"
export DOTNET_BUNDLE_EXTRACT_BASE_DIR="`${DOTNET_BUNDLE_EXTRACT_BASE_DIR:-/tmp/dotnet-bundle}"

VERBOSE_FLAG=""
if [ "`${MIGRATIONS_VERBOSE:-false}" = "true" ] || [ "`${1:-}" = "--verbose" ]; then
    VERBOSE_FLAG="--verbose"
fi

run_bundle() {
    module_name="`$1"
    schema_name="`$2"
    bundle_file="`$3"
    bundle_path="`$SCRIPT_DIR/`$bundle_file"

    if [ ! -x "`$bundle_path" ]; then
        log "ERROR: Migration bundle not found or not executable: `$bundle_path" >&2
        exit 1
    fi

    start_epoch=`$(date +%s)
    log "Applying migrations for module '`$module_name' (schema: `$schema_name, bundle: `$bundle_file)..."

    if [ -n "`$VERBOSE_FLAG" ]; then
        "`$bundle_path" --connection "`${ConnectionStrings__Database}" "`$VERBOSE_FLAG"
    else
        "`$bundle_path" --connection "`${ConnectionStrings__Database}"
    fi

    end_epoch=`$(date +%s)
    elapsed=`$((end_epoch - start_epoch))
    log "Completed migrations for module '`$module_name' in `${elapsed}s."
}

total_start=`$(date +%s)
log "Starting Evently database migrations (environment: `${ASPNETCORE_ENVIRONMENT})..."

$runnerBody

total_end=`$(date +%s)
total_elapsed=`$((total_end - total_start))
log "All Evently module migrations applied successfully in `${total_elapsed}s."
"@

    Write-Utf8LfFile -Path $runnerPath -Content ($runnerContent + "`n")

    # Generate manifest.json
    $manifestPath = Join-Path $outputFullPath 'manifest.json'
    $manifest = [ordered]@{
        generatedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        runtime        = $Runtime
        configuration  = $Configuration
        selfContained  = $SelfContained
        startupProject = $StartupProject
        runner         = 'run-migrations.sh'
        configFiles    = $configFiles.ToArray()
        bundles        = $manifestBundles.ToArray()
    }

    $manifestJson = ($manifest | ConvertTo-Json -Depth 6) + "`n"
    Write-Utf8LfFile -Path $manifestPath -Content $manifestJson

    Write-Host ""
    Write-Host "Successfully generated $($manifestBundles.Count) EF Core migration bundle(s) in $outputFullPath" -ForegroundColor Green
    Write-Host "  Runner:   $runnerPath"
    Write-Host "  Manifest: $manifestPath"
}
finally {
    Pop-Location
}
