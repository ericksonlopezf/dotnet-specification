# Copyright (c) Erickson Lopez. MIT License.
<#
.SYNOPSIS
    Detects which packages are affected by a Git diff (e.g. Pull Request vs main).
.DESCRIPTION
    Analyzes changed files between a base commit and head commit.
    Categorizes changes to determine:
    1. Whether production C# code or tests were modified (skipping Stryker if docs-only).
    2. Which specific package(s) were modified, building a targeted matrix for Stryker.
.PARAMETER BaseRef
    Base git reference (default: "origin/main").
.PARAMETER HeadRef
    Head git reference (default: "HEAD").
.PARAMETER RunAll
    Forces inclusion of all packages regardless of git diff (useful for main push, schedule, or manual release).
.PARAMETER RunAllMode
    String boolean flag for GitHub Actions workflows ("true" or "false").
#>

[CmdletBinding()]
param (
    [string]$BaseRef = "origin/main",
    [string]$HeadRef = "HEAD",
    [switch]$RunAll,
    [string]$RunAllMode = "false"
)

$ErrorActionPreference = "Stop"

$shouldRunAll = $RunAll.IsPresent -or ($RunAllMode -eq "true" -or $RunAllMode -eq "True" -or $RunAllMode -eq "1" -or $RunAllMode -eq "all")

$packageMap = [ordered]@{
    "Core" = @{
        patterns = @("src/EricksonLopez.Specification/", "tests/EricksonLopez.Specification.Tests/")
        config = "stryker-config.json"
        outputDir = "StrykerOutput/core"
        artifact = "stryker-report-core"
        testDir = "tests/EricksonLopez.Specification.Tests"
    }
    "Abstractions" = @{
        patterns = @("src/EricksonLopez.Specification.Abstractions/", "tests/EricksonLopez.Specification.Tests/")
        config = "stryker-abstractions-config.json"
        outputDir = "StrykerOutput/abstractions"
        artifact = "stryker-report-abstractions"
        testDir = "tests/EricksonLopez.Specification.Tests"
    }
    "Analyzers" = @{
        patterns = @("src/EricksonLopez.Specification.Analyzers/", "tests/EricksonLopez.Specification.Analyzers.Tests/")
        config = "stryker-analyzers-config.json"
        outputDir = "StrykerOutput/analyzers"
        artifact = "stryker-report-analyzers"
        testDir = "tests/EricksonLopez.Specification.Analyzers.Tests"
    }
    "Dapper" = @{
        patterns = @("src/EricksonLopez.Specification.Dapper/", "tests/EricksonLopez.Specification.Dapper.Tests/")
        config = "stryker-dapper-config.json"
        outputDir = "StrykerOutput/dapper"
        artifact = "stryker-report-dapper"
        testDir = "tests/EricksonLopez.Specification.Dapper.Tests"
    }
    "DapperExtensions" = @{
        patterns = @("src/EricksonLopez.Specification.DapperExtensions/", "tests/EricksonLopez.Specification.DapperExtensions.Tests/")
        config = "stryker-dapperextensions-config.json"
        outputDir = "StrykerOutput/dapperextensions"
        artifact = "stryker-report-dapperextensions"
        testDir = "tests/EricksonLopez.Specification.DapperExtensions.Tests"
    }
    "EntityFrameworkCore" = @{
        patterns = @("src/EricksonLopez.Specification.EntityFrameworkCore/", "tests/EricksonLopez.Specification.EntityFrameworkCore.Tests/")
        config = "stryker-efcore-config.json"
        outputDir = "StrykerOutput/efcore"
        artifact = "stryker-report-efcore"
        testDir = "tests/EricksonLopez.Specification.EntityFrameworkCore.Tests"
    }
    "Generators" = @{
        patterns = @("src/EricksonLopez.Specification.Generators/", "tests/EricksonLopez.Specification.Generators.Tests/")
        config = "stryker-generators-config.json"
        outputDir = "StrykerOutput/generators"
        artifact = "stryker-report-generators"
        testDir = "tests/EricksonLopez.Specification.Generators.Tests"
    }
    "Linq" = @{
        patterns = @("src/EricksonLopez.Specification.Linq/", "tests/EricksonLopez.Specification.Tests/")
        config = "stryker-linq-config.json"
        outputDir = "StrykerOutput/linq"
        artifact = "stryker-report-linq"
        testDir = "tests/EricksonLopez.Specification.Tests"
    }
    "MariaDb" = @{
        patterns = @("src/EricksonLopez.Specification.MariaDb/", "tests/EricksonLopez.Specification.MariaDb.Tests/")
        config = "stryker-mariadb-config.json"
        outputDir = "StrykerOutput/mariadb"
        artifact = "stryker-report-mariadb"
        testDir = "tests/EricksonLopez.Specification.MariaDb.Tests"
    }
    "MongoDB" = @{
        patterns = @("src/EricksonLopez.Specification.MongoDB/", "tests/EricksonLopez.Specification.MongoDB.Tests/")
        config = "stryker-mongodb-config.json"
        outputDir = "StrykerOutput/mongodb"
        artifact = "stryker-report-mongodb"
        testDir = "tests/EricksonLopez.Specification.MongoDB.Tests"
    }
    "MsSql" = @{
        patterns = @("src/EricksonLopez.Specification.MsSql/", "tests/EricksonLopez.Specification.MsSql.Tests/")
        config = "stryker-mssql-config.json"
        outputDir = "StrykerOutput/mssql"
        artifact = "stryker-report-mssql"
        testDir = "tests/EricksonLopez.Specification.MsSql.Tests"
    }
    "MySql" = @{
        patterns = @("src/EricksonLopez.Specification.MySql/", "tests/EricksonLopez.Specification.MySql.Tests/")
        config = "stryker-mysql-config.json"
        outputDir = "StrykerOutput/mysql"
        artifact = "stryker-report-mysql"
        testDir = "tests/EricksonLopez.Specification.MySql.Tests"
    }
    "Oracle" = @{
        patterns = @("src/EricksonLopez.Specification.Oracle/", "tests/EricksonLopez.Specification.Oracle.Tests/")
        config = "stryker-oracle-config.json"
        outputDir = "StrykerOutput/oracle"
        artifact = "stryker-report-oracle"
        testDir = "tests/EricksonLopez.Specification.Oracle.Tests"
    }
    "PostgreSql" = @{
        patterns = @("src/EricksonLopez.Specification.PostgreSql/", "tests/EricksonLopez.Specification.PostgreSql.Tests/")
        config = "stryker-postgresql-config.json"
        outputDir = "StrykerOutput/postgresql"
        artifact = "stryker-report-postgresql"
        testDir = "tests/EricksonLopez.Specification.PostgreSql.Tests"
    }
    "Result" = @{
        patterns = @("src/EricksonLopez.Specification.Result/", "tests/EricksonLopez.Specification.Tests/")
        config = "stryker-result-config.json"
        outputDir = "StrykerOutput/result"
        artifact = "stryker-report-result"
        testDir = "tests/EricksonLopez.Specification.Tests"
    }
    "Sql" = @{
        patterns = @("src/EricksonLopez.Specification.Sql/", "tests/EricksonLopez.Specification.Sql.Tests/")
        config = "stryker-sql-config.json"
        outputDir = "StrykerOutput/sql"
        artifact = "stryker-report-sql"
        testDir = "tests/EricksonLopez.Specification.Sql.Tests"
    }
    "Sqlite" = @{
        patterns = @("src/EricksonLopez.Specification.Sqlite/", "tests/EricksonLopez.Specification.Sqlite.Tests/")
        config = "stryker-sqlite-config.json"
        outputDir = "StrykerOutput/sqlite"
        artifact = "stryker-report-sqlite"
        testDir = "tests/EricksonLopez.Specification.Sqlite.Tests"
    }
}

$globalTriggers = @("Directory.Build.props", "Directory.Packages.props", "EricksonLopez.Specifications.slnx", ".editorconfig")

$hasCodeChanges = $false
$allAffected = $false
$affectedPackages = [System.Collections.Generic.HashSet[string]]::new()

if ($shouldRunAll) {
    Write-Host "Forced RunAll mode enabled: running Stryker across all $($packageMap.Count) packages." -ForegroundColor Cyan
    $hasCodeChanges = $true
    $allAffected = $true
    foreach ($pkg in $packageMap.Keys) {
        [void]$affectedPackages.Add($pkg)
    }
} else {
    $changedFiles = @()
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"

    try {
        # Attempt 1: 3-dot diff between BaseRef and HeadRef (standard PR comparison)
        $rawOutput = git diff --name-only "$BaseRef...$HeadRef" 2>&1
        $changedFiles = @($rawOutput | Where-Object { $_ -is [string] -and $_ -notmatch '^(warning:|fatal:)' -and $_.Trim() -ne "" })

        if ($LASTEXITCODE -ne 0 -or $changedFiles.Count -eq 0) {
            # Attempt 2: 2-dot diff
            $rawOutput2 = git diff --name-only "$BaseRef" "$HeadRef" 2>&1
            $changedFiles = @($rawOutput2 | Where-Object { $_ -is [string] -and $_ -notmatch '^(warning:|fatal:)' -and $_.Trim() -ne "" })
        }
    } catch {
        $changedFiles = @()
    }

    if ($changedFiles.Count -eq 0) {
        try {
            # Fallback to local unstaged/staged diff
            $rawOutput3 = git diff --name-only HEAD 2>&1
            $changedFiles = @($rawOutput3 | Where-Object { $_ -is [string] -and $_ -notmatch '^(warning:|fatal:)' -and $_.Trim() -ne "" })
        } catch {
            $changedFiles = @()
        }
    }
    $ErrorActionPreference = $prevEap

    Write-Host "Evaluating $(($changedFiles | Measure-Object).Count) changed file(s)..." -ForegroundColor Cyan

    foreach ($file in $changedFiles) {
        $norm = $file.Replace("\", "/")

        # Check global build triggers
        foreach ($gt in $globalTriggers) {
            if ($norm -eq $gt) {
                $hasCodeChanges = $true
                $allAffected = $true
                Write-Host "  Trigger: Global file modified -> $norm" -ForegroundColor Yellow
            }
        }

        # Check package-specific paths
        foreach ($pkg in $packageMap.Keys) {
            foreach ($pat in $packageMap[$pkg].patterns) {
                if ($norm.StartsWith($pat)) {
                    $hasCodeChanges = $true
                    [void]$affectedPackages.Add($pkg)
                    Write-Host "  Trigger: $pkg affected by -> $norm" -ForegroundColor Green
                }
            }
        }

        # Check stryker profile changes directly
        foreach ($pkg in $packageMap.Keys) {
            if ($norm -eq $packageMap[$pkg].config) {
                $hasCodeChanges = $true
                [void]$affectedPackages.Add($pkg)
                Write-Host "  Trigger: $pkg Stryker config modified -> $norm" -ForegroundColor Green
            }
        }
    }

    if ($allAffected) {
        foreach ($pkg in $packageMap.Keys) {
            [void]$affectedPackages.Add($pkg)
        }
    }
}

$matrixInclude = @()
foreach ($pkg in $packageMap.Keys) {
    if ($affectedPackages.Contains($pkg)) {
        $info = $packageMap[$pkg]
        $matrixInclude += [ordered]@{
            name = $pkg
            config = $info.config
            "output-dir" = $info.outputDir
            "artifact-name" = $info.artifact
            "test-dir" = $info.testDir
        }
    }
}

if ($matrixInclude.Count -eq 0) {
    $matrixJson = "[]"
} elseif ($matrixInclude.Count -eq 1) {
    $singleJson = $matrixInclude[0] | ConvertTo-Json -Compress
    $matrixJson = "[$singleJson]"
} else {
    $matrixJson = $matrixInclude | ConvertTo-Json -Compress
}

Write-Host "`nSummary:" -ForegroundColor Cyan
Write-Host "  Has code changes        : $hasCodeChanges"
Write-Host "  Affected packages count : $($affectedPackages.Count)"
Write-Host "  Matrix JSON             : $matrixJson"

if ($env:GITHUB_OUTPUT) {
    $hasChangesStr = if ($hasCodeChanges) { "true" } else { "false" }
    $hasPkgsStr = if ($affectedPackages.Count -gt 0) { "true" } else { "false" }

    "has_code_changes=$hasChangesStr" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8
    "has_affected_packages=$hasPkgsStr" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8
    "affected_count=$($affectedPackages.Count)" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8
    "matrix=$matrixJson" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8
}
