# Contributing to EricksonLopez.Specification

Thank you for considering contributing to `EricksonLopez.Specification`. Contributions of all kinds are welcome — bug reports, fixes, documentation improvements, and new features.

---

## Development Environment

### Prerequisites

- [.NET 10.0.100 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (pinned in `global.json`, `rollForward: latestFeature`)
- Docker — required for running containerized integration tests (`tests/EricksonLopez.Specification.PostgreSql.IntegrationTests` and `tests/EricksonLopez.Specification.MongoDB.IntegrationTests`) via Testcontainers
- Node.js `22.23.4` (used by `scripts/verify-standards.js` and `scripts/verify-mutation-gate.js`)
- .NET local tools (installed via `dotnet tool restore`): **Stryker.NET** for mutation testing

### Clone and Restore

```bash
git clone https://github.com/ericksonlopezf/dotnet-specification.git
cd dotnet-specification
dotnet tool restore          # installs stryker
dotnet restore EricksonLopez.Specifications.slnx
```

---

## Build

```bash
dotnet build EricksonLopez.Specifications.slnx -c Release
```

> **Note**: `TreatWarningsAsErrors=true` is set globally in `Directory.Build.props`. The build will fail on any compiler warning, including missing XML documentation (`CS1591`) on public members.

### Ecosystem Compliance & Standards Gates

```bash
node ./scripts/verify-standards.js
pwsh ./scripts/verify-compliance.ps1
```

---

## Running Tests

### Unit and Integration Tests

```bash
dotnet test EricksonLopez.Specifications.slnx --verbosity normal
```

Integration tests for PostgreSQL and MongoDB use **Testcontainers** and spin up containers automatically when Docker is active:

```bash
dotnet test tests/EricksonLopez.Specification.PostgreSql.IntegrationTests -c Release --verbosity normal
dotnet test tests/EricksonLopez.Specification.MongoDB.IntegrationTests -c Release --verbosity normal
```

### Mutation Testing

We use [Stryker.NET](https://stryker-mutator.io/docs/stryker-net/introduction) to ensure test quality.

**Thresholds** (from `stryker-config.json`):
- High: 100% — target
- Low: 98% — warning
- Break: 95% — pipeline failure

```bash
dotnet tool restore
dotnet stryker
```

> Stryker runs can take 10–30 minutes depending on the machine. Running with `--project` limits to a specific package.

---

## Running Benchmarks

If modifying performance-critical code (`ExpressionHasher`, `ExpressionSimplifier`, `ExpressionComposer`, SQL translation), run benchmarks before and after your change:

```bash
cd benchmarks/EricksonLopez.Specification.Benchmarks
dotnet run -c Release
```

See [docs/benchmarks.md](docs/benchmarks.md) for scenario descriptions and interpretation guidance.

---

## Branching Strategy

| Branch type | Pattern | Example |
|---|---|---|
| Feature | `feature/*` | `feature/sqlite-dialect` |
| Bug fix | `bugfix/*` | `bugfix/like-translation` |
| Documentation | `docs/*` | `docs/update-aot-guide` |

| Long-lived branch | CI Trigger | Purpose |
|---|---|---|
| `main` | Push + PR (`ci.yml`, `repo-compliance.yml`, `mutation-testing.yml`, `release-please.yml`) | Production-ready code; releases are cut from here via Release Please |
| `develop` | Push + PR (`ci.yml`, `benchmark-regression-gate.yml`) | Integration branch for feature work |

Feature and bugfix branches target `develop` or `main` via Pull Request; releases are cut exclusively from `main`.

---

## Commit Convention

Please follow [Conventional Commits](https://www.conventionalcommits.org/):

```
feat(sql): add MsSqlDialect for SQL Server
fix(core): correct StartsWith LIKE pattern escaping
docs(aot): update .NET 10 AOT sample configuration
test(dapper): add integration tests for QueryAsync
```

Types: `feat`, `fix`, `docs`, `test`, `refactor`, `perf`, `chore`

---

## Pull Request Checklist

Before opening a PR, ensure:

- [ ] `dotnet build EricksonLopez.Specifications.slnx -c Release` passes with zero warnings (`TreatWarningsAsErrors=true`, `CS1591=0`)
- [ ] `dotnet test EricksonLopez.Specifications.slnx -c Release` — all unit tests pass (using Roy Osherove `Method_Scenario_Result` naming)
- [ ] `./scripts/verify-compliance.ps1` and `node ./scripts/verify-standards.js` pass with 0 violations (`ImplicitUsings=disable`, `Count == 1` top-level type per `.cs` file in `src/`, 100% English, ASCII `Erickson Lopez`)
- [ ] If modifying query/expression logic — run `dotnet stryker` and verify mutation score ≥ 95% break threshold (target ≥ 98%)
- [ ] If modifying performance-critical code — run benchmarks and confirm no regression
- [ ] New public members have XML documentation (`///` comments)
- [ ] Corresponding documentation in `docs/` is updated if applicable
- [ ] The PR description is filled out using the provided template

---

## Code Style

- The project uses `.editorconfig` for code style enforcement.
- `EnforceCodeStyleInBuild=true` and `AnalysisMode=All` are active.
- `LangVersion=14.0`, `ImplicitUsings=disable`, and `AnalysisLevel=10.0-recommended` are configured globally in `Directory.Build.props`.
- `Nullable=enable` is required everywhere.
- Every `.cs` file under `src/` must declare strictly one top-level type matching the file name (`Count == 1`).

---

## Code of Conduct & Security

This project follows the [Contributor Covenant v2.1](CODE_OF_CONDUCT.md). By participating, you agree to abide by its terms.

Report Code of Conduct violations to `ericksonlopezf@gmail.com`.

For security vulnerability reporting, please follow the responsible disclosure process in [SECURITY.md](SECURITY.md).
