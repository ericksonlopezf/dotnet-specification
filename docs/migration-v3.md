# Migration Guide: v2.0.0 to v3.0.0

This guide covers all breaking changes, contract hardenings, and dependency upgrades when migrating from `EricksonLopez.Specification` `2.0.0` to `3.0.0`.

---

## 1. Target Framework & Upstream Ecosystem Dependency Convergence

- **Pure `.NET 10 LTS` (`net10.0`) Runtime Baseline**: All 15 runtime library packages now target `net10.0` exclusively (dropping `net8.0` and `net9.0` multi-targeting), with `Microsoft.EntityFrameworkCore` upgraded from `9.0.2` to **`10.0.12`**. Roslyn `Analyzers` and `Generators` continue targeting `netstandard2.0` (`Microsoft.CodeAnalysis` **`5.9.0`**).
- **`EricksonLopez.Specification.Result`**: Upgraded `EricksonLopez.Result` from `3.0.0` to **`4.0.0`**.
- **`EricksonLopez.Specification.DapperExtensions`**: Adopted canonical `EricksonLopez.DapperExtensions` **`3.0.0`**, deleted the duplicate shadow `EricksonLopez.DapperExtensions.UnitOfWork.IUnitOfWork` interface, and marked the package `<IsAotCompatible>false</IsAotCompatible>` / `<EnableTrimAnalyzer>false</EnableTrimAnalyzer>`.

**Migration:** Upgrade consuming projects to `<TargetFramework>net10.0</TargetFramework>`, upgrade `EricksonLopez.Result` (`4.0.0`) and `EricksonLopez.DapperExtensions` (`3.0.0`), and import `IUnitOfWork` from `EricksonLopez.DapperExtensions.UnitOfWork` in the canonical package.

---

## 2. Repository Contracts & EF Core / MongoDB Alignment

- **Reference-Type Constraint (`where T : class`)**: `IReadRepository<T>` (`EricksonLopez.Specification.Abstractions`), `ReadRepositoryResultExtensions` (`EricksonLopez.Specification.Result`), and `MongoReadRepository<TDocument>` (`EricksonLopez.Specification.MongoDB`) now constrain `where T : class` / `where TDocument : class`.
- **`IReadRepository<T>.GetByIdAsync<TId>` Fail-Closed Default**: The default interface method now throws `NotSupportedException` instead of silently returning `null`. Override `GetByIdAsync<TId>` explicitly on custom `IReadRepository<T>` implementations.
- **`EfReadRepository<TDbContext, TEntity>.GetByIdAsync<TId>`**: Replaced `DbSet.FindAsync(...)` with `DbSet.AsNoTracking().FirstOrDefaultAsync(...)` over single-column primary keys. Composite or shadow primary keys throw `NotSupportedException`, and incompatible key CLR types throw `ArgumentException`.
- **`MongoReadRepository<TDocument>` Return Types**: `ListAsync(QuerySpec<TDocument>, CancellationToken)` now returns `Task<IReadOnlyList<TDocument>>` (previously `Task<List<TDocument>>`), and `CountAsync(QuerySpec<TDocument>, CancellationToken)` returns `Task<int>` (previously `Task<long>`, now exposed via `LongCountAsync`).
- **`ReadRepositoryResultExtensions` Error Sanitization & Exception Propagation**: `Database.Error` returns a sanitized message without leaking raw exception details, while `OperationCanceledException`, `ArgumentException`, `NotSupportedException`, and `ObjectDisposedException` propagate rather than converting into `Result.Failure`.

---

## 3. Ordering Clauses & Core Engine Surface

- **`QuerySpec<T>.OrderClauses` and `QuerySpec<T, TResult>.OrderClauses`**: Property type changed from `ImmutableArray<OrderClause<T>>` to `ImmutableArray<IOrderClause<T>>` (supporting unboxed `OrderClause<T, TKey>` alongside `OrderClause<T>`). Use `IOrderClause<T>` (`KeySelector`, `Direction`, `ApplyOrderBy`, `ApplyThenBy`).
- **Internalized Low-Level AST Utilities**: `ExpressionSimplifier`, `ExpressionEqualityComparer`, `ExpressionHasher`, and `ExpressionDebugFormatter` in `EricksonLopez.Specification` are now `internal sealed` / `internal static`. Use `Specification<T>`, `Spec`, `ExpressionDebugFormatterRegistry`, and `ExpressionCompilationCache` instead.
- **`ExpressionComposer.MaxDepth = 64`**: Composing expression trees deeper than `64` nested levels via `.And()` / `.Or()` throws `InvalidOperationException`. Use `Spec.All(...)` / `Spec.Any(...)` for wide predicate lists.
- **`ExpressionInterpreter` Strict `SafeAllowedTypes` Allowlist**: Replaced the 4-namespace denylist with a strict immutable type allowlist (`SafeAllowedTypes`), throwing `InvalidOperationException` on non-allowlisted method calls in interpreted mode.

---

## 4. Roslyn Analyzers & Incremental Source Generators

- **Diagnostics `SPEC012` & `SPEC013`**: `BooleanContextSpecificationAnalyzer` (`SPEC012`) and `BitwisePrecedenceSpecificationAnalyzer` (`SPEC013`) are enabled by default at `DiagnosticSeverity.Warning`. Fix flagged `if (spec)` boolean conditions (`spec.IsSatisfiedBy(entity)`) and parenthesize mixed `&` / `|` compositions.
- **Embedded `[Spec]`, `[SpecColumnResolver]`, and `NamingConvention`**: `EricksonLopez.Specification.Generators` now emits `SpecAttribute`, `SpecColumnResolverAttribute`, and `NamingConvention` as `internal` `[Microsoft.CodeAnalysis.Embedded]` types per compilation to prevent `CS0436` conflicts across multi-project solutions.

---

## 5. SQL AST, Translator & Dialect Contracts

- **`QuerySpecTranslator<T>` Constructor**: Replaced the 2-parameter constructor `(string tableName, IColumnNameResolver? columnNameResolver = null)` with `(string tableName, IColumnNameResolver? columnNameResolver = null, string? schemaName = null)`. Recompile binary callers.
- **`OracleDialect` Constructor**: Replaced the parameterless `OracleDialect()` constructor with `OracleDialect(bool uppercaseIdentifiers = false, bool coerceBooleanToNumber = false)`. Recompile binary callers or use `OracleDialect.Default` / `OracleDialect.Uppercase`.
- **`FullTextPredicateNode`**: Changed constructor parameters to `camelCase` (`columnName`, `parameterName`, `language = "english"`), removed positional `Deconstruct`, and enforced strict ASCII identifier validation (`[A-Za-z_][A-Za-z0-9_]*`) throwing `ArgumentException`.
- **Fail-Closed SQL Translation & NUL Rejection**: Non-constant RHS expressions, unsupported string method overloads (`StringComparison`), `null` arguments/collections in `Contains`/`Spec.Between`/`Spec.FullText` throw `NotSupportedException` instead of emitting `IS NULL` or `LIKE '%%'`, and NUL characters (`'\0'`) in SQL identifiers, schema names, or tags throw `ArgumentException`.
