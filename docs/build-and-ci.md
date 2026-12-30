# Build, CI/CD, and Quality Gates

This document describes the GitHub Actions workflows, build process, quality tools, and release strategy for `EricksonLopez.Specification`.

---

## CI/CD Pipeline Overview

The repository maintains 10 GitHub Actions workflows providing automated Continuous Integration, NativeAOT verification, Benchmark regression tracking, Mutation testing quality gates, and automated release publishing:

```mermaid
flowchart TD
    subgraph Triggers["Triggers"]
        PushPR["Push / PR\n(main, develop)"]
        TagOrDispatch["Tag v*.*.* or\nRelease Please Dispatch"]
        Scheduled["Scheduled\n(Weekly Crons)"]
        PRBenchmark["PR modifying\nsrc/** or benchmarks/**"]
    end

    subgraph CI_Pipelines["Continuous Integration & Quality Gates"]
        CI["ci.yml\n(Main Orchestrator)"]
        BuildTest["dotnet-build-test.yml\n(Reusable Build, Test, SonarCloud, Codecov)"]
        AOT["aot-smoke-test.yml\n(NativeAOT Publish & Smoke Test)"]
        BenchGate["benchmark-regression-gate.yml\n(Max 5% Latency Regression & 0B Alloc)"]
        Compliance["repo-compliance.yml\n(verify-compliance.ps1 & Architecture Rules)"]
    end

    subgraph LongRunning["Performance & Mutation Testing"]
        Mutation["mutation-testing.yml\n(17 Stryker.NET jobs in parallel)"]
        WeeklyBench["weekly-benchmarks.yml\n(Deep benchmarks: net10.0)"]
        OnDemandBench["benchmarks.yml\n(On-demand BenchmarkDotNet)"]
    end

    subgraph Release_Pipelines["Release & Packaging"]
        RP["release-please.yml\n(Conventional Commits -> Release PR)"]
        Publish["publish.yml\n(Pack, Sigstore Attest, OIDC NuGet Push)"]
    end

    PushPR --> CI
    CI --> BuildTest
    CI --> AOT
    PushPR --> Compliance
    PRBenchmark --> BenchGate

    TagOrDispatch --> Publish
    Publish -->|"Freshness & Drift Gate"| Mutation
    RP -->|"On Release PR Merge"| Publish

    Scheduled -->|"Sunday 02:00 UTC"| WeeklyBench
    Scheduled -->|"Monday 04:00 UTC"| Mutation
```

---

## GitHub Actions Workflows

### 1. `ci.yml` — Continuous Integration Orchestrator

**File**: `.github/workflows/ci.yml`  
**Triggers**:
- Push to `main`, `develop`
- Pull Request targeting `main`, `develop`

**Jobs**:

| Job | Description | Reusable Workflow Called |
|-----|-------------|--------------------------|
| `build-and-test` | Restores, builds Release, runs full test suite with coverage, analyzes via SonarCloud | `.github/workflows/dotnet-build-test.yml` |
| `aot-smoke-test` | Publishes AotSmokeTest with NativeAOT and runs native binary | `.github/workflows/aot-smoke-test.yml` |

**Secrets forwarded**: `SNK_KEY`, `CODECOV_TOKEN`, `SONAR_TOKEN`  
**Artifacts produced**: `test-results`

---

### 2. `dotnet-build-test.yml` — Reusable .NET Build & Test

**File**: `.github/workflows/dotnet-build-test.yml`  
**Type**: Reusable workflow (`workflow_call`)  
**Inputs**:

| Input | Default | Description |
|-------|---------|-------------|
| `dotnet-version` | `10.0.x` | .NET SDK version |
| `test-filter` | `""` | Test filter expression (e.g. `Category!=Integration`) |
| `test-project` | `""` | Specific test project path |
| `upload-coverage` | `true` | Whether to upload coverage to Codecov |
| `artifact-name` | `test-results` | Name of test results artifact |

**Secrets**: `SNK_KEY`, `CODECOV_TOKEN`, `SONAR_TOKEN`  
**Key Steps**:
1. Restore Strong Name key (`SNK_KEY` decoded to `EricksonLopez.snk`).
2. Setup Java 17 Zulu and install `dotnet-sonarscanner`.
3. Begin SonarCloud analysis (conditional on `SONAR_TOKEN`).
4. Build solution in `Release` configuration.
5. Run tests with `XPlat Code Coverage` (opencover and cobertura formats).
6. End SonarCloud analysis.
7. Upload `test-results.trx` artifact and Codecov coverage reports.

---

### 3. `aot-smoke-test.yml` — NativeAOT Smoke Test

**File**: `.github/workflows/aot-smoke-test.yml`  
**Triggers**:
- Push / PR to `main`, `develop`
- Reusable call (`workflow_call`)
- Manual dispatch (`workflow_dispatch`)

**Purpose**: Validates genuine NativeAOT compatibility (`PublishAot=true`). Emits compilation warnings as errors (`DOTNET_EnableAotCompilationWarningsAsErrors=true`).  
**Key Steps**:
1. Setup .NET (10.0.x).
2. Install NativeAOT build prerequisites (`clang`, `lld`, `zlib1g-dev`).
3. Publish `tests/EricksonLopez.Specification.AotSmokeTest/EricksonLopez.Specification.AotSmokeTest.csproj` with `--runtime linux-x64 --self-contained`.
4. Run `./aot-output/EricksonLopez.Specification.AotSmokeTest` and assert zero exit code.

---

### 4. `benchmark-regression-gate.yml` — PR Performance Regression Gate

**File**: `.github/workflows/benchmark-regression-gate.yml`  
**Triggers**:
- Pull Request targeting `main` or `develop` modifying `src/**` or `benchmarks/**`
- Manual dispatch (`workflow_dispatch`) with configurable `threshold` (default `5`%)

**Enforced Quality Gates**:
1. **Heap Invariant**: Zero-allocation on hot-path combinators (0 B allocated).
2. **Latency Invariant**: Mean latency regression must not exceed 5% against baseline.

**Execution**:
- Runs BenchmarkDotNet in `Release` configuration under `net10.0` (`--job short --filter "*"`).
- Evaluates results using `scripts/verify-benchmark-gate.ps1` comparing against `benchmarks/results/baseline.json`.
- Uploads `pr-benchmark-results-${{ github.run_id }}` artifact.

---

### 5. `benchmarks.yml` — On-Demand Benchmarking

**File**: `.github/workflows/benchmarks.yml`  
**Triggers**: Reusable call (`workflow_call`), manual dispatch (`workflow_dispatch`).  
**Inputs**: `benchmark-filter` (default `*`).  
**Purpose**: Executes BenchmarkDotNet suites, exports JSON and Markdown summaries, syncs artifacts to `benchmarks/results/`, and appends Markdown summaries to `$GITHUB_STEP_SUMMARY`.

---

### 6. `weekly-benchmarks.yml` — Weekly Deep Performance Review

**File**: `.github/workflows/weekly-benchmarks.yml`  
**Triggers**:
- Weekly schedule: Every Sunday at `02:00 UTC` (`cron: '0 2 * * 0'`)
- Manual dispatch (`workflow_dispatch`)

**Behavior**:
- Runs BenchmarkDotNet with the full Default Job (statistically rigorous) on `.NET 10.0` (`net10.0`).
- Commits updated baseline files to `benchmarks/results/` with `chore(benchmarks): update weekly performance baseline [skip ci]`.
- Uploads 90-day retained artifact `weekly-benchmark-results-${{ github.run_id }}`.

---

### 7. `mutation-testing.yml` — Stryker Mutation Testing

**File**: `.github/workflows/mutation-testing.yml`  
**Triggers**:
- Weekly schedule: Every Monday at `04:00 UTC` (`cron: '0 4 * * 1'`)
- Reusable call (`workflow_call`) from release orchestration
- Manual dispatch (`workflow_dispatch`) with mutation level selection (`Basic`, `Standard`, `Advanced`)

**Architecture**:
- Runs 17 parallel matrix jobs covering all 17 projects in `src/`:
  - `Core`, `Abstractions`, `Analyzers`, `Dapper`, `DapperExtensions`, `EntityFrameworkCore`, `Generators`, `Linq`, `MariaDb`, `MongoDB`, `MsSql`, `MySql`, `Oracle`, `PostgreSql`, `Sql`, `Sqlite`, `Result`.
- Timeout: 360 minutes (6 hours) per runner.
- Enforced Thresholds (from `stryker-*.json`):
  - High: ≥ 100%
  - Low: ≥ 98%
  - Warn: ≥ 95%
  - Break: < 95% (exits with non-zero code, failing the gate)
- Outputs results to `StrykerOutput/<name>` and uploads individual artifacts.

---

### 8. `publish.yml` — Pack & Publish NuGet

**File**: `.github/workflows/publish.yml`  
**Triggers**:
- Git tag push matching `v*.*.*` (legacy manual release)
- `workflow_dispatch` with optional `version` input (invoked by Release Please)

**Permissions**: `id-token: write`, `contents: write`, `attestations: write`, `statuses: read`, `actions: read`  
**Jobs**:
1. **`evaluate-mutation-gate`**: Evaluates freshness (≤ 7 days) and checks for code drift in `src/` via `scripts/verify-mutation-gate.js`.
2. **`run-mutation-testing`** *(Conditional)*: Invokes `mutation-testing.yml` if results are missing or code has drifted.
3. **`publish`**:
   - Enforces mutation gate threshold (≥ 95%).
   - Restores Strong Name key from `SNK_KEY` secret.
   - Builds in `Release` configuration and runs full test suite with coverage.
   - Packs all 17 packages to `./nupkgs/`.
   - Generates Sigstore provenance attestations via `actions/attest-build-provenance@4d101475d8b20a2381f78447822ac1eab6504dd8` (`v4.2.2`).
   - Authenticates to NuGet.org via OIDC federated login (`NuGet/login@8d196754b4036150537f80ac539e15c2f1028841`, `v1.2.0`).
   - Pushes packages with `--skip-duplicate`.
   - Generates a GitHub Release on tag-triggered runs.

---

### 9. `release-please.yml` — Automated Release Management

**File**: `.github/workflows/release-please.yml`  
**Triggers**: Push to `main`  
**Action**: `googleapis/release-please-action@27f1e904f8f8f51ba798e71484ab92895a74d0dc` (`v4.4.1`)  
**Flow**:
1. Evaluates Conventional Commits on `main`.
2. Creates or updates Release PR with release notes and version bump.
3. Upon merge of Release PR, cuts tag `vX.Y.Z`, generates GitHub Release, and dispatches `publish.yml` via GitHub REST API with the new version.

---

### 10. `repo-compliance.yml` — Architecture & Compliance Gate

**File**: `.github/workflows/repo-compliance.yml`  
**Triggers**: Push/PR to `main`, manual dispatch (`workflow_dispatch`)  
**Key Steps**:
1. Executes `scripts/verify-compliance.ps1` checking Clean Architecture layer rules, CPM consistency, and naming conventions.
2. Restores and builds with `TreatWarningsAsErrors=true`.
3. Runs unit tests excluding slow integration tests (`--filter "FullyQualifiedName!~IntegrationTests"`).
4. Validates NuGet packaging with `dotnet pack EricksonLopez.Specifications.slnx --no-build -c Release`.

---

## Build Process

### Configuration

| Property | Value | Source |
|----------|-------|--------|
| Target Frameworks | `net10.0` (Libraries)<br>`netstandard2.0` (Analyzers & Generators) | `Directory.Build.props` |
| SDK Version | `10.0.100` | `global.json` |
| Language Version | `14.0` | `Directory.Build.props` |
| Nullable | `enable` | `Directory.Build.props` |
| Implicit Usings | `disable` | `Directory.Build.props` |
| Treat Warnings As Errors | `true` (global) | `Directory.Build.props` |
| Analysis Mode | `All` | `Directory.Build.props` |
| Analysis Level | `10.0-recommended` | `Directory.Build.props` |
| Generate Documentation | `true` | `Directory.Build.props` |
| AOT Compatible | `true` (shipping src) | `Directory.Build.props` |
| Enable Trim Analyzer | `true` (shipping src) | `Directory.Build.props` |

### Per-Project Overrides

| Condition | `TreatWarningsAsErrors` | `IsAotCompatible` | Suppressed Warnings |
|-----------|-------------------------|-------------------|---------------------|
| `*.Tests` / `*.IntegrationTests` | `true` | `false` | `CS1591`, `CA1707`, `IDE1006` (Osherove naming) |
| `*.Benchmarks` | `true` | `false` | `CS1591`, `CA1707`, `IDE1006` |
| `*.Analyzers` / `*.Generators` | `true` | `false` | `RS1038` (Analyzers), `CA1062` |
| `samples/*` | `true` | `true` (default) | `IDE1006`, `CA1707`, `CA1852`, `CA1305`, `CA1515`, `CS1591` |

### Build Commands

```bash
# Full solution build
dotnet build EricksonLopez.Specifications.slnx

# Build individual package
dotnet build src/EricksonLopez.Specification/EricksonLopez.Specification.csproj

# Build Release configuration (as CI does)
dotnet build EricksonLopez.Specifications.slnx --configuration Release

# Pack packages (Release)
dotnet pack src/EricksonLopez.Specification/EricksonLopez.Specification.csproj -c Release
```

### Strong Name Signing

Assembly signing uses `EricksonLopez.snk` (`596 B`, `PublicKeyToken=f3a287785b2818a1`) committed at the repository root (`PublicSign=true` locally in `Directory.Build.props`, `PublicSign=false` in `publish.yml` with optional `SNK_KEY` secret decode override).

---

## Quality Gates

### Mutation Testing (Stryker.NET)

**Tool**: Stryker.NET (`dotnet-stryker` from `dotnet-tools.json`)

**Configuration**: `stryker-config.json` (default) + per-package configs (`stryker-abstractions-config.json`, etc.)

| Setting | Value |
|---------|-------|
| Solution | `EricksonLopez.Specifications.slnx` |
| Threshold High | 100% |
| Threshold Low | 98% |
| Threshold Break | 95% |
| Coverage Analysis | `perTest` |
| Ignored Mutation Types | `Block`, `Checked` |
| Ignored Methods | `*EnableConcurrentExecution*`, `*ConfigureGeneratedCodeAnalysis*` |

**Mutation gate at publish**: `publish.yml` runs `scripts/verify-mutation-gate.js` before packing. If any package is below 95%, the publish job is aborted.

**Commands**:

```bash
dotnet tool restore                      # Install stryker from dotnet-tools.json
dotnet stryker                           # Full solution (default config)
dotnet stryker --project EricksonLopez.Specification.csproj  # Specific project
```

**Reporters**: HTML, JSON, Cleartext, Progress

### Code Coverage (Coverlet)

Coverlet collects coverage during `dotnet test` via the `XPlat Code Coverage` data collector.

| Aspect | Detail |
|--------|--------|
| Format | `opencover` and `cobertura` |
| Report destination | `./test-results/` |
| Codecov integration | ✅ Active — `codecov/codecov-action@303a32d7a59b442fa8d48b6a1cc6825c09c847a5` (`v7.1.1`) in `dotnet-build-test.yml` |
| Codecov token | `CODECOV_TOKEN` secret |
| Upload flags | `unittests` (CI), `publish-gate` (publish workflow) |

**Local collection**:

```bash
dotnet test EricksonLopez.Specifications.slnx --collect:"XPlat Code Coverage" --results-directory ./coverage
```

### Static Analysis (SonarCloud + Roslyn)

- **SonarCloud**: `SONAR_TOKEN` secret. Analysis via `dotnet sonarscanner` in `dotnet-build-test.yml`. Organization: `ericksonlopezf`. Conditional — only runs when `SONAR_TOKEN` is present.
- **Roslyn**: `AnalysisMode=All` and `AnalysisLevel=10.0-recommended` activate all available .NET 10 analyzers globally.
- **Custom Analyzers**: `EricksonLopez.Specification.Analyzers` provides diagnostics `SPEC001`–`SPEC013` (`DevelopmentDependency=true`).

### Dependency Scanning (Dependabot)

**File**: `.github/dependabot.yml`

| Ecosystem | Directory | Schedule | Groups |
|-----------|-----------|----------|--------|
| `nuget` | `/` | Weekly (Monday) | `roslyn`, `testing`, `benchmarks` |
| `github-actions` | `/` | Weekly (Monday) | — |

---

## Branch Strategy

Based on CI trigger configuration (`ci.yml`):

| Branch | CI Trigger | Purpose |
|--------|------------|---------|
| `main` | Push + PR | Production-ready code; releases are cut from here via Release Please |
| `develop` | Push + PR | Integration branch for feature work |

Short-lived branches (`feature/*`, `bugfix/*`, `docs/*`) are merged to `develop` first, then `develop` is promoted to `main` for release.

---

## Release Strategy

| Aspect | State |
|--------|-------|
| Versioning | `3.0.0` across `Directory.Build.props` and `.release-please-manifest.json` (`PUBLISHED_IN_SYNC` on NuGet.org) |
| Versioning tool | [Release Please](https://github.com/googleapis/release-please) — reads Conventional Commits |
| Git tags | `v3.0.0` (published NuGet.org baseline across all `17` packages), `v2.0.0` (prior major) |
| NuGet packages | All 17 packages configured for publishing via OIDC Trusted Publishing |
| Pre-release detection | `contains(version, '-')` → `prerelease: true` in GitHub Release |
| Skip-duplicate | `--skip-duplicate` on `dotnet nuget push` |

**Automated release flow**:

```mermaid
flowchart LR
    Commit["Conventional Commit\n(feat:, fix:, etc.)"] --> RPR["Release Please\nOpens/Updates Release PR"]
    RPR --> Merge["Maintainer\nmerges Release PR"]
    Merge --> Tag["Release Please\ncreates tag vX.Y.Z"]
    Tag --> Dispatch["workflow_dispatch\ntriggers publish.yml"]
    Dispatch --> Pack["dotnet pack\n17 packages"]
    Pack --> Attest["Sigstore Attestation"]
    Attest --> Push["NuGet OIDC push"]
    Push --> GitHubRelease["GitHub Release\ncreated"]
```

---

## Supply Chain Security

| Mechanism | Status | Source |
|-----------|--------|--------|
| Strong Name Signing | ✅ Configured | `EricksonLopez.snk` (`PKT=f3a287785b2818a1`), `PublicSign=false` in `publish.yml` (optional `SNK_KEY` override) |
| NuGet Trusted Publishing (OIDC) | ✅ Configured | `publish.yml` — `NuGet/login@8d196754b4036150537f80ac539e15c2f1028841` (`v1.2.0`), no static API key |
| Sigstore Provenance Attestation | ✅ Configured | `publish.yml` — `actions/attest-build-provenance@4d101475d8b20a2381f78447822ac1eab6504dd8` (`v4.2.2`) on all `.nupkg` |
| Mutation Quality Gate at Publish | ✅ Configured | `publish.yml` — `scripts/verify-mutation-gate.js`, break ≥ 95% |
| Central Package Management | ✅ Active | `Directory.Packages.props` — all dependencies version-pinned |
| Dependabot | ✅ Active | `.github/dependabot.yml` — weekly NuGet + GitHub Actions |
| SonarCloud SAST | ✅ Configured | `dotnet-build-test.yml` — conditional on `SONAR_TOKEN` |
| Codecov Coverage Gate | ✅ Active | CI + publish gate both upload coverage |

---

## AOT Publish Gate

The `aot-smoke-test` job in `ci.yml` invokes `.github/workflows/aot-smoke-test.yml`, compiling and executing `tests/EricksonLopez.Specification.AotSmokeTest` as a genuine NativeAOT binary. This is a hard gate that prevents merging if the core library introduces trimming or reflection warnings:

```bash
dotnet publish tests/EricksonLopez.Specification.AotSmokeTest/EricksonLopez.Specification.AotSmokeTest.csproj \
  --configuration Release \
  --runtime linux-x64 \
  --self-contained \
  -p:TreatWarningsAsErrors=true \
  -p:WarningLevel=5 \
  --output ./aot-output

# Run native binary and assert zero exit code:
./aot-output/EricksonLopez.Specification.AotSmokeTest
# Expected: Zero IL2026/IL3050 warnings and clean exit
```

This validates the AOT compatibility claim on every push and PR.
