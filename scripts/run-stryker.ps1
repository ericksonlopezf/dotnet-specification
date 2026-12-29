# Copyright (c) Erickson Lopez. MIT License.
<#
.SYNOPSIS
    Runs Stryker.NET mutation testing locally across all or selected ecosystem packages.
.DESCRIPTION
    Executes Stryker with package-specific configuration files and designated output directories.
.PARAMETER Package
    Target package to mutate (default: "All"). Accepts any package key or "All".
.PARAMETER MutationLevel
    Mutation level to run (Basic, Standard, Advanced). Default is Standard.
#>

[CmdletBinding()]
param (
    [string]$Package = "All",
    [ValidateSet("Basic", "Standard", "Advanced")]
    [string]$MutationLevel = "Standard"
)

$ErrorActionPreference = "Stop"

$packages = [ordered]@{
    "Core"                = @{ config = "stryker-config.json"; output = "StrykerOutput/core"; testDir = "tests/EricksonLopez.Specification.Tests" }
    "Abstractions"        = @{ config = "stryker-abstractions-config.json"; output = "StrykerOutput/abstractions"; testDir = "tests/EricksonLopez.Specification.Tests" }
    "Analyzers"           = @{ config = "stryker-analyzers-config.json"; output = "StrykerOutput/analyzers"; testDir = "tests/EricksonLopez.Specification.Analyzers.Tests" }
    "Dapper"              = @{ config = "stryker-dapper-config.json"; output = "StrykerOutput/dapper"; testDir = "tests/EricksonLopez.Specification.Dapper.Tests" }
    "DapperExtensions"    = @{ config = "stryker-dapperextensions-config.json"; output = "StrykerOutput/dapperextensions"; testDir = "tests/EricksonLopez.Specification.DapperExtensions.Tests" }
    "EntityFrameworkCore" = @{ config = "stryker-efcore-config.json"; output = "StrykerOutput/efcore"; testDir = "tests/EricksonLopez.Specification.EntityFrameworkCore.Tests" }
    "Generators"          = @{ config = "stryker-generators-config.json"; output = "StrykerOutput/generators"; testDir = "tests/EricksonLopez.Specification.Generators.Tests" }
    "Linq"                = @{ config = "stryker-linq-config.json"; output = "StrykerOutput/linq"; testDir = "tests/EricksonLopez.Specification.Tests" }
    "MariaDb"             = @{ config = "stryker-mariadb-config.json"; output = "StrykerOutput/mariadb"; testDir = "tests/EricksonLopez.Specification.MariaDb.Tests" }
    "MongoDB"             = @{ config = "stryker-mongodb-config.json"; output = "StrykerOutput/mongodb"; testDir = "tests/EricksonLopez.Specification.MongoDB.Tests" }
    "MsSql"               = @{ config = "stryker-mssql-config.json"; output = "StrykerOutput/mssql"; testDir = "tests/EricksonLopez.Specification.MsSql.Tests" }
    "MySql"               = @{ config = "stryker-mysql-config.json"; output = "StrykerOutput/mysql"; testDir = "tests/EricksonLopez.Specification.MySql.Tests" }
    "Oracle"              = @{ config = "stryker-oracle-config.json"; output = "StrykerOutput/oracle"; testDir = "tests/EricksonLopez.Specification.Oracle.Tests" }
    "PostgreSql"          = @{ config = "stryker-postgresql-config.json"; output = "StrykerOutput/postgresql"; testDir = "tests/EricksonLopez.Specification.PostgreSql.Tests" }
    "Result"              = @{ config = "stryker-result-config.json"; output = "StrykerOutput/result"; testDir = "tests/EricksonLopez.Specification.Tests" }
    "Sql"                 = @{ config = "stryker-sql-config.json"; output = "StrykerOutput/sql"; testDir = "tests/EricksonLopez.Specification.Sql.Tests" }
    "Sqlite"              = @{ config = "stryker-sqlite-config.json"; output = "StrykerOutput/sqlite"; testDir = "tests/EricksonLopez.Specification.Sqlite.Tests" }
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Set-Location $repoRoot

$targets = @()
if ($Package -eq "All") {
    $targets = $packages.Keys
} elseif ($packages.Contains($Package)) {
    $targets = @($Package)
} else {
    Write-Error "Unknown package '$Package'. Available options: $($packages.Keys -join ', '), All"
    exit 1
}

Write-Host "==================================================" -ForegroundColor Cyan
Write-Host "  STRYKER.NET LOCAL MUTATION TESTING RUNNER       " -ForegroundColor Cyan
Write-Host "==================================================" -ForegroundColor Cyan
Write-Host "Target Packages: $($targets -join ', ')"
Write-Host "Mutation Level : $MutationLevel`n"

$failed = $false

foreach ($t in $targets) {
    $entry = $packages[$t]
    $configPath = Join-Path $repoRoot $entry.config
    $outputPath = Join-Path $repoRoot $entry.output
    $workDir = Join-Path $repoRoot $entry.testDir

    if (-not (Test-Path $configPath)) {
        Write-Warning "Configuration file '$($entry.config)' not found. Skipping $t."
        continue
    }

    $extraArgs = @()
    if ($env:OS -eq "Windows_NT") {
        $dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
        if ($dotnetCmd) {
            $dotnetDir = Split-Path -Parent $dotnetCmd.Source
            $msbuildDll = Get-ChildItem -Path (Join-Path $dotnetDir "sdk") -Filter "MSBuild.dll" -Recurse -ErrorAction SilentlyContinue |
                Sort-Object FullName -Descending |
                Select-Object -First 1
            if ($msbuildDll) {
                $extraArgs += "--msbuild-path"
                $extraArgs += $msbuildDll.FullName
            }
        }
    }

    Write-Host "Running Stryker for $t ($($entry.config))..." -ForegroundColor Yellow
    $env:STRYKER_MUTATION_RUN = "true"
    Push-Location $workDir
    try {
        dotnet tool run dotnet-stryker --config-file $configPath --mutation-level $MutationLevel --output $outputPath @extraArgs
        $exitCode = $LASTEXITCODE
    } finally {
        Pop-Location
        Remove-Item Env:STRYKER_MUTATION_RUN -ErrorAction SilentlyContinue
    }

    if ($exitCode -ne 0) {
        Write-Host "[FAIL] Stryker failed or fell below break threshold for $t" -ForegroundColor Red
        $failed = $true
    } else {
        Write-Host "[OK] $t passed Stryker mutation testing." -ForegroundColor Green
    }
}

if ($failed) {
    Write-Host "`nOne or more packages failed the mutation quality gate." -ForegroundColor Red
    exit 1
}

Write-Host "`nAll tested packages passed the Stryker mutation quality gate!" -ForegroundColor Green
exit 0
