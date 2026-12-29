# Security Policy

## Supported Versions

Only the current major release line is actively supported with security updates.

| Version | Supported | Notes |
|---------|-----------|-------|
| 3.0.x   | ✅        | Current active release line (`VersionPrefix=3.0.0`, pure `.NET 10 LTS` in `Directory.Build.props`) |
| 2.0.x   | ⚠️        | Prior release line; critical security patches only |
| < 2.0   | ❌        | Legacy iterations are not supported |

> **Note**: `v3.0.0` is the active `.NET 10 LTS` release line. Automated releases and patch versioning are managed via Release Please (`.release-please-manifest.json`).

---

## Reporting a Vulnerability

If you discover a security vulnerability in this project, please report it **privately**:

- **Email**: ericksonlopezf@gmail.com
- **GitHub Private Advisory**: Use [GitHub's private vulnerability reporting](https://docs.github.com/en/code-security/security-advisories/guidance-on-reporting-and-writing/privately-reporting-a-security-vulnerability) if available for this repository

Please **do not** disclose security-related issues publicly until a fix has been announced.

**Response SLA**: All security reports are reviewed within 72 hours. A fix timeline will be communicated within that window.

---

## Supply Chain Security

The following supply chain security mechanisms are configured and active:

| Mechanism | Status | Source |
|-----------|--------|--------|
| Strong Name Signing | ✅ Configured | `publish.yml` / `Directory.Build.props` — `EricksonLopez.snk` (`PublicSign=true` locally; `PublicSign=false` in CI with `SNK_KEY`) |
| NuGet Trusted Publishing (OIDC) | ✅ Configured | `publish.yml` — `NuGet/login@v1` action, no static API key required |
| Sigstore Provenance Attestation | ✅ Configured | `publish.yml` — `actions/attest-build-provenance@v4` on all `.nupkg` files |
| NuGet Vulnerability Auditing | ✅ Enforced | `Directory.Build.props` — `NuGetAudit=true`, `NuGetAuditMode=all`, `NuGetAuditLevel=low` |
| Central Package Management (CPM) | ✅ Active | All versions pinned in `Directory.Packages.props` |
| Dependabot | ✅ Active | `.github/dependabot.yml` — weekly NuGet + GitHub Actions scanning |
| Mutation Quality Gate | ✅ Active | `publish.yml` calls `verify-mutation-gate.js`; break threshold ≥ 95% |

### Strong Name Key Recovery

Assembly signing is enforced across all shipping assemblies via `Directory.Build.props`. In local development and OSS PRs, assemblies are public-signed (`<PublicSign>true</PublicSign>`) using the tracked `EricksonLopez.snk` artifact (which currently retains a legacy 596-byte `RSA2` key pair until owner rotation). In official release pipelines (`publish.yml`), `PublicSign` is overridden to `false` and the signing key is restored ephemerally from the repository secret `SNK_KEY` (base64-encoded) for full Strong-Name signing, then shredded immediately after publishing.

> **Owner Key-Rotation Action**: Planned key-hygiene hardening—replacing the tracked 596-byte `RSA2` `EricksonLopez.snk` artifact with a 160-byte `RSA1` public-only key blob (`sn -p`), rotating `SNK_KEY` in CI secrets, and scrubbing Git history—is tracked as a dedicated repository-owner key-rotation operation.

### NuGet Trusted Publishing (OIDC)

Packages are published to NuGet.org using OpenID Connect (OIDC) federated identity (`NuGet/login@v1`). This eliminates the need for long-lived static API keys. The workflow requires `id-token: write` permissions.

### Sigstore Provenance Attestation

Every `.nupkg` file produced by the publish workflow receives a Sigstore-signed SLSA provenance attestation via `actions/attest-build-provenance` on all `.nupkg` files. Consumers can verify provenance locally via GitHub CLI:

```bash
gh attestation verify ./EricksonLopez.Specification.<version>.nupkg --owner ericksonlopezf
```

### Mutation Testing Quality Gate at Publish

The `publish.yml` workflow runs `scripts/verify-mutation-gate.js` before packing. If any package falls below the configured break threshold (≥ 95% mutation score), the publish is aborted.

---

## Dependency Management

All external dependencies are centrally managed in [`Directory.Packages.props`](Directory.Packages.props) using .NET's [Central Package Management](https://learn.microsoft.com/en-us/nuget/consume-packages/central-package-management). This prevents version drift between projects.

Key runtime dependencies:

| Package | Pinned Version |
|---------|---------------|
| `Dapper` | 2.1.89 |
| `Dapper.AOT` | 1.1.0 |
| `Npgsql` | 10.0.3 |
| `Microsoft.EntityFrameworkCore` | 10.0.12 |
| `MongoDB.Driver` | 3.12.0 |
| `OpenTelemetry.Api` | 1.10.0 |

---

## Known Security Boundaries

### SQL Transpiler (`EricksonLopez.Specification.Sql`)

The translation engine generates parameterized SQL **only**. It does not concatenate raw user-provided values into SQL strings. All dynamic values are emitted as named parameters (e.g., `@p1`, `:p1`) and bound via Dapper's `DynamicParameters` or `SqlConnectionExtensions`. Additionally, `SqlDialectBase` and `QuerySpecTranslator<T>` reject embedded NUL (`\0`) characters in table names, schema names, column identifiers, and query tags (`ArgumentException`), escape LIKE wildcards (`%`, `_`, `\`), and `FullTextPredicateNode.ValidateLanguageIdentifier` strictly enforces `[A-Za-z_][A-Za-z0-9_]*`.

**This is a critical security boundary.** If you encounter an edge case where a value is concatenated directly into a SQL string by any dialect class, that is a **critical security vulnerability** and must be reported immediately via the private disclosure process above.

### Expression Engine & Interpreter Sandbox

`Specification<T>` constructs C# `Expression<Func<T, bool>>` trees. These trees are:

- **Immutable** after construction (`ExpressionComposer.MaxDepth = 64`)
- **Not evaluated as dynamic code by default** — interpreted by `ExpressionInterpreter` via AST traversal (depth limit `512`)
- **Sandboxed via `SafeAllowedTypes`** — `ExpressionInterpreter` enforces a strict immutable allowlist of pure BCL types and throws `InvalidOperationException` on non-allowlisted method calls (such as `Activator.CreateInstance`, I/O, or reflection)
- **Sanitized at the `Result` boundary** — `ReadRepositoryResultExtensions` returns a fixed sanitized message for `Database.Error` without leaking raw exception details

### Reflection Annotations

Components that use reflection are annotated:

- `ExpressionInterpreter`: `[DynamicallyAccessedMembers]` on `PropertyInfo.GetValue`
- `QuerySpecTranslator<T>`: `[RequiresUnreferencedCode]` on closure extraction via `FieldInfo`
- `ExpressionCompilationCache`: `[RequiresDynamicCode]` (JIT-only path; cannot be used in Native AOT)

These annotations ensure the .NET linker/trimmer warns consumers when these paths are used in NativeAOT scenarios.
