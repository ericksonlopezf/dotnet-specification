# Roslyn Analyzers & Source Generator Rules (`EricksonLopez.Specification`)

`EricksonLopez.Specification.Analyzers` and `EricksonLopez.Specification.Generators` enforce Domain-Driven Design purity, Native AOT safety, and SQL-translatable expression construction at compile time.

---

## Diagnostic Rules Summary

| Rule ID | Component | Default Severity | CodeFix | Description | Documentation |
|---|---|---|---|---|---|
| `SPEC001` | `SpecificationSealedAnalyzer` | `Warning` | ✅ `SpecificationSealedCodeFixProvider` | Specification classes must be declared `sealed` or `abstract` | [analyzers/spec001.md](analyzers/spec001.md) |
| `SPEC002` | `SpecificationMutableStateAnalyzer` | `Warning` | ❌ Manual | Specifications must not contain mutable state, fields, or properties | [analyzers/spec002.md](analyzers/spec002.md) |
| `SPEC003` | `ExpressionInvokeAnalyzer` | `Error` | ❌ Manual | `Expression.Invoke` is prohibited in specification expression trees | [analyzers/spec003.md](analyzers/spec003.md) |
| `SPEC004` | `UnboundedQueryAnalyzer` | `Info` | ❌ Manual | `QuerySpec` has no `Take`/`Page` limit (potential unbounded query) | [analyzers/spec004.md](analyzers/spec004.md) |
| `SPEC005` | `OrderingWithoutPaginationAnalyzer` | `Info` | ❌ Manual | `QuerySpec` has ordering without pagination limits | [analyzers/spec005.md](analyzers/spec005.md) |
| `SPEC006` | `DomainSpecificationLayerAnalyzer` | `Info` | ❌ Manual | Domain specification declared outside Domain layer boundary | [analyzers/spec006.md](analyzers/spec006.md) |
| `SPEC007` | `PotentialClientSideEvaluationAnalyzer` | `Warning` | ❌ Manual | Expression contains non-translatable method call | [analyzers/spec007.md](analyzers/spec007.md) |
| `SPEC008` | `InfrastructureInSpecAnalyzer` | `Warning` | ❌ Manual | Infrastructure service injected into domain specification constructor | [analyzers/spec008.md](analyzers/spec008.md) |
| `SPEC009` | `AsyncInExpressionAnalyzer` | `Error` | ❌ Manual | Async lambda or `await` expression inside `BuildExpression` | [analyzers/spec009.md](analyzers/spec009.md) |
| `SPEC010` | `IsSatisfiedByInExpressionAnalyzer` | `Error` | ❌ Manual | `IsSatisfiedBy` called inside `BuildExpression` | [analyzers/spec010.md](analyzers/spec010.md) |
| `SPEC011` | `ArdalisMigrationAnalyzer` | `Info` | ✅ `ArdalisMigrationCodeFixProvider` | Legacy `Ardalis.Specification` usage detected | [analyzers/spec011.md](analyzers/spec011.md) |
| `SPEC012` | `BooleanContextSpecificationAnalyzer` | `Warning` | ❌ Manual | `Specification<T>` evaluated directly as a boolean condition (`if (spec)`) | [analyzers/spec012.md](analyzers/spec012.md) |
| `SPEC013` | `BitwisePrecedenceSpecificationAnalyzer` | `Warning` | ❌ Manual | Unparenthesized mixed `&` and `\|` specification composition | [analyzers/spec013.md](analyzers/spec013.md) |
| `SPEC100` | `SpecificationGenerator` | `Error` | ❌ Manual | Types decorated with `[Spec]` / `[SpecColumnResolver]` must be `partial` | [analyzers/spec100.md](analyzers/spec100.md) |

---

## Descriptor & Generator Infrastructure

- **`SpecificationDiagnosticDescriptors`**: Central catalog of `DiagnosticDescriptor` instances for `SPEC001`–`SPEC013`, each setting `helpLinkUri` to its corresponding `docs/analyzers/spec*.md` page.
- **`SpecificationGenerator`**: Roslyn incremental source generator (`EricksonLopez.Specification.Generators`) producing Native AOT-safe column resolvers and emitting `SPEC100`.
