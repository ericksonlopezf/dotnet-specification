# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [3.0.0] - 2026-12-29
### Breaking Changes

- **BC-012: Pure `.NET 10 LTS` (`net10.0`) Runtime Floor — Dropped `net8.0` and `net9.0` Multi-Targeting**
  - **Component**: All 15 runtime library packages (`Directory.Build.props`, `Directory.Packages.props`)
  - **Previous State**: Runtime packages multi-targeted `net8.0;net9.0;net10.0`, and `EricksonLopez.Specification.EntityFrameworkCore` referenced `Microsoft.EntityFrameworkCore` `9.0.2`.
  - **Current State**: Runtime packages target `net10.0` exclusively (`LangVersion=14.0`, `Microsoft.EntityFrameworkCore` `10.0.12`), while `EricksonLopez.Specification.Analyzers` and `EricksonLopez.Specification.Generators` remain on `netstandard2.0` (`Microsoft.CodeAnalysis` `5.9.0`).
  - **Impact**: Projects targeting `net8.0` or `net9.0` fail NuGet restore (`NU1202`) when referencing `3.0.0` runtime packages.
  - **Migration**: Retarget consuming projects to `net10.0` and align Entity Framework Core dependencies to `10.0.12` (see [Migration Guide v3](docs/migration-v3.md)).
    ```xml
    <!-- Before -->
    <TargetFramework>net8.0</TargetFramework>
    <PackageReference Include="EricksonLopez.Specification" Version="2.0.0" />

    <!-- After -->
    <TargetFramework>net10.0</TargetFramework>
    <PackageReference Include="EricksonLopez.Specification" Version="3.0.0" />
    ```

- **BC-013: Deleted Shadow `IUnitOfWork` and Adopted Canonical `EricksonLopez.DapperExtensions` `3.0.0`**
  - **Component**: `EricksonLopez.Specification.DapperExtensions` (`src/EricksonLopez.Specification.DapperExtensions/SpecificationDapperExtensions.cs`, `Directory.Packages.props`)
  - **Previous State**: `EricksonLopez.Specification.DapperExtensions` declared its own shadow `EricksonLopez.DapperExtensions.UnitOfWork.IUnitOfWork` interface with only `IDbTransaction Transaction { get; }` and had no dependency on `EricksonLopez.DapperExtensions`.
  - **Current State**: Removed the duplicate shadow `IUnitOfWork` file and added a direct `<PackageReference Include="EricksonLopez.DapperExtensions" />` resolved to `3.0.0`.
  - **Impact**: Precompiled binaries referencing the embedded `IUnitOfWork` identity in `EricksonLopez.Specification.DapperExtensions.dll` throw `TypeLoadException`, and custom implementations must satisfy the full canonical `EricksonLopez.DapperExtensions.UnitOfWork.IUnitOfWork` contract (`CS0535`).
  - **Migration**: Reference `EricksonLopez.DapperExtensions` `3.0.0` and consume `IUnitOfWork` from the canonical package.
    ```csharp
    // Before (Local Shadow IUnitOfWork Implementation)
    using System.Data;
    using EricksonLopez.DapperExtensions.UnitOfWork;

    public sealed class LegacyUnitOfWork(IDbTransaction transaction) : IUnitOfWork
    {
        public IDbTransaction Transaction { get; } = transaction;
    }

    // After (Canonical EricksonLopez.DapperExtensions 3.0.0 IUnitOfWork)
    using EricksonLopez.DapperExtensions.UnitOfWork;
    using EricksonLopez.Specification;
    using EricksonLopez.Specification.DapperExtensions;
    using EricksonLopez.Specification.PostgreSql;
    using EricksonLopez.Specification.Sql;

    // Resolve canonical IUnitOfWork from EricksonLopez.DapperExtensions 3.0.0 DI container:
    var translator = new QuerySpecTranslator<Customer>("customers");
    var customers = await unitOfWork.QueryAsync(QuerySpec<Customer>.Empty, translator, PostgreSqlDialect.Default);
    ```

- **BC-014: Upstream `MAJOR` Upgrade of `EricksonLopez.Result` (`3.0.0` to `4.0.0`) in `EricksonLopez.Specification.Result`**
  - **Component**: `EricksonLopez.Specification.Result` (`Directory.Packages.props`, `src/EricksonLopez.Specification.Result/ReadRepositoryResultExtensions.cs`)
  - **Previous State**: `EricksonLopez.Specification.Result` `2.0.0` depended on `EricksonLopez.Result` `3.0.0` and returned `Result<T>` from `3.0.0.0`.
  - **Current State**: `EricksonLopez.Specification.Result` `3.0.0` depends on `EricksonLopez.Result` `4.0.0` and exposes `Result<T>` from `4.0.0.0`.
  - **Impact**: Transitive `MAJOR` dependency floor bump; consumers pinned to `EricksonLopez.Result` `3.0.0` fail NuGet restore (`NU1107`/`NU1605`) or assembly binding when upgrading `EricksonLopez.Specification.Result`.
  - **Migration**: Upgrade `EricksonLopez.Result` to `4.0.0` and apply its `4.0.0` breaking change migrations in caller pipelines.
    ```csharp
    // Before (EricksonLopez.Result 3.0.0 Caller)
    using EricksonLopez.Result;
    using EricksonLopez.Specification;
    using EricksonLopez.Specification.Result;

    // Consuming Result<Customer> from EricksonLopez.Result 3.0.0:
    Result<Customer> result = await repository.GetByIdResultAsync(customerId, cancellationToken);

    // After (EricksonLopez.Result 4.0.0 Caller)
    using EricksonLopez.Result;
    using EricksonLopez.Specification;
    using EricksonLopez.Specification.Result;

    // Requires EricksonLopez.Result 4.0.0 package reference:
    Result<Customer> result = await repository.GetByIdResultAsync(customerId, cancellationToken);
    ```

- **BC-015: Removed Native AOT and Trimming Compatibility (`IsAotCompatible=false`) in `EricksonLopez.Specification.DapperExtensions`**
  - **Component**: `EricksonLopez.Specification.DapperExtensions` (`src/EricksonLopez.Specification.DapperExtensions/EricksonLopez.Specification.DapperExtensions.csproj`)
  - **Previous State**: Inherited `<IsAotCompatible>true</IsAotCompatible>` and `<EnableTrimAnalyzer>true</EnableTrimAnalyzer>` from `Directory.Build.props`.
  - **Current State**: Explicitly sets `<IsAotCompatible>false</IsAotCompatible>` and `<EnableTrimAnalyzer>false</EnableTrimAnalyzer>` because `Dapper` and `EricksonLopez.DapperExtensions` rely on runtime reflection.
  - **Impact**: Consumers publishing with `<PublishAot>true</PublishAot>` or `<PublishTrimmed>true</PublishTrimmed>` can no longer treat `EricksonLopez.Specification.DapperExtensions` as trimming/AOT-safe.
  - **Migration**: Replace `EricksonLopez.Specification.DapperExtensions` with `SqlConnectionExtensions` (`EricksonLopez.Specification.Sql`) and explicit `DbDataReader` materializers in Native AOT services.
    ```csharp
    // Before (DapperExtensions in Native AOT Service)
    using EricksonLopez.DapperExtensions.UnitOfWork;
    using EricksonLopez.Specification.DapperExtensions;

    var items = await unitOfWork.QueryAsync(spec, translator, dialect, cancellationToken: ct);

    // After (Reflection-Free ADO.NET SqlConnectionExtensions for Native AOT)
    using System.Data.Common;
    using EricksonLopez.Specification.Sql;

    var items = await dbConnection.QueryAsync(
        spec,
        translator,
        dialect,
        static reader => new Customer(reader.GetGuid(0), reader.GetString(1)),
        transaction: dbTransaction,
        cancellationToken: ct);
    ```

- **BC-016: Reference-Type Constraint `where T : class` on `IReadRepository<T>` and `ReadRepositoryResultExtensions`**
  - **Component**: `IReadRepository<T>` (`src/EricksonLopez.Specification.Abstractions/IReadRepository.cs`), `ReadRepositoryResultExtensions` (`src/EricksonLopez.Specification.Result/ReadRepositoryResultExtensions.cs`)
  - **Previous State**: Generic type parameter `T` had no reference-type constraint on `IReadRepository<T>` or `ReadRepositoryResultExtensions`.
  - **Current State**: `IReadRepository<T>` and all `*ResultAsync<T>` extension methods enforce `where T : class`.
  - **Impact**: Passing value-type `T` arguments (`struct` or `record struct`) to `IReadRepository<T>` or `ReadRepositoryResultExtensions` fails compilation with `CS0452`.
  - **Migration**: Use reference-type (`class` or `record class`) entity or projection models with `IReadRepository<T>`, or use `QuerySpec<T, TValueType>` projections when querying scalar/struct DTOs.
    ```csharp
    // Before (Value-Type Repository Entity)
    using EricksonLopez.Specification;

    public readonly record struct CustomerSummary(Guid Id, string Name);
    IReadRepository<CustomerSummary> repo = GetSummaryRepository();

    // After (Reference-Type Entity with Projected QuerySpec<T, TResult>)
    using EricksonLopez.Specification;

    public sealed record CustomerEntity(Guid Id, string Name);
    public readonly record struct CustomerSummary(Guid Id, string Name);

    IReadRepository<CustomerEntity> repo = GetEntityRepository();
    var spec = QuerySpec<CustomerEntity, CustomerSummary>.Empty
        .Select(c => new CustomerSummary(c.Id, c.Name));
    var summaries = await repo.ListAsync(spec, cancellationToken);
    ```

- **BC-017: `IReadRepository<T>.GetByIdAsync<TId>` Default Interface Method Throws `NotSupportedException`**
  - **Component**: `IReadRepository<T>.GetByIdAsync<TId>` (`src/EricksonLopez.Specification.Abstractions/IReadRepository.cs`)
  - **Previous State**: The default interface method on `IReadRepository<T>.GetByIdAsync<TId>` silently returned `Task.FromResult<T?>(default)` (`null`), masking unimplemented repository lookups as entity-not-found.
  - **Current State**: The default interface method throws `NotSupportedException`.
  - **Impact**: Custom `IReadRepository<T>` implementations that did not override `GetByIdAsync<TId>` throw `NotSupportedException` at runtime instead of returning `null`.
  - **Migration**: Explicitly implement `GetByIdAsync<TId>` on custom `IReadRepository<T>` classes.
    ```csharp
    // Before (DIM Silently Returned null for Unimplemented GetByIdAsync)
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using EricksonLopez.Specification;

    public sealed class InMemoryCustomerRepository : IReadRepository<Customer>
    {
        public Task<Customer?> FirstOrDefaultAsync(QuerySpec<Customer> spec, CancellationToken ct = default) => ...;
        // Omitted GetByIdAsync<TId> and silently returned null
    }

    // After (Explicit GetByIdAsync Implementation Required)
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using EricksonLopez.Specification;

    public sealed class InMemoryCustomerRepository(Dictionary<object, Customer> store) : IReadRepository<Customer>
    {
        public Task<Customer?> FirstOrDefaultAsync(QuerySpec<Customer> spec, CancellationToken ct = default) => ...;

        public Task<Customer?> GetByIdAsync<TId>(TId id, CancellationToken ct = default) where TId : notnull
            => Task.FromResult(store.TryGetValue(id, out var entity) ? entity : null);
    }
    ```

- **BC-018: Changed `QuerySpec<T>.OrderClauses` and `QuerySpec<T, TResult>.OrderClauses` Element Type from `OrderClause<T>` to `IOrderClause<T>`**
  - **Component**: `QuerySpec<T>.OrderClauses` (`src/EricksonLopez.Specification.Abstractions/QuerySpec.cs`), `QuerySpec<T, TResult>.OrderClauses` (`src/EricksonLopez.Specification.Abstractions/QuerySpecProjected.cs`), `IOrderClause<T>` (`src/EricksonLopez.Specification.Abstractions/IOrderClause.cs`)
  - **Previous State**: `OrderClauses` exposed `ImmutableArray<OrderClause<T>>`, boxing value-type sort keys (`int`, `DateTime`, `Guid`) into `Expression<Func<T, object?>>`.
  - **Current State**: `OrderClauses` exposes `ImmutableArray<IOrderClause<T>>`, storing unboxed `OrderClause<T, TKey>` instances alongside `OrderClause<T>` and exposing `ApplyOrderBy(IQueryable<T>)` and `ApplyThenBy(IOrderedQueryable<T>)`.
  - **Impact**: Callers and custom evaluators typing loop variables as `OrderClause<T>`, indexing `OrderClauses` into `OrderClause<T>`, or passing `ImmutableArray<OrderClause<T>>` fail compilation (`CS0029`/`CS0030`) and precompiled callers throw `MissingMethodException`.
  - **Migration**: Program against `IOrderClause<T>` and invoke `ApplyOrderBy`/`ApplyThenBy` (or inspect `LambdaExpression KeySelector` and `OrderDirection Direction`).
    ```csharp
    // Before (Consuming Concrete OrderClause<T>)
    using System.Linq;
    using EricksonLopez.Specification;

    foreach (OrderClause<Customer> clause in querySpec.OrderClauses)
    {
        query = clause.Direction == OrderDirection.Ascending
            ? query.OrderBy(clause.KeySelector)
            : query.OrderByDescending(clause.KeySelector);
    }

    // After (Consuming IOrderClause<T> Interface)
    using System.Linq;
    using EricksonLopez.Specification;

    IOrderedQueryable<Customer>? ordered = null;
    foreach (IOrderClause<Customer> clause in querySpec.OrderClauses)
    {
        ordered = ordered is null
            ? clause.ApplyOrderBy(query)
            : clause.ApplyThenBy(ordered);
    }
    ```

- **BC-019: Internalized Low-Level AST Engine Utilities (`ExpressionSimplifier`, `ExpressionEqualityComparer`, `ExpressionHasher`, `ExpressionDebugFormatter`)**
  - **Component**: `ExpressionSimplifier`, `ExpressionEqualityComparer`, `ExpressionHasher`, `ExpressionDebugFormatter` (`src/EricksonLopez.Specification/Engine/`)
  - **Previous State**: Exported as `public` types in namespace `EricksonLopez.Specification`.
  - **Current State**: Changed visibility to `internal sealed` / `internal static` to encapsulate AST simplification, hashing, and formatting internals.
  - **Impact**: External callers directly referencing `ExpressionSimplifier`, `ExpressionEqualityComparer`, `ExpressionHasher`, or `ExpressionDebugFormatter` fail compilation with `CS0122` and precompiled callers throw `TypeLoadException`.
  - **Migration**: Use `Specification<T>`, `Spec`, `ExpressionDebugFormatterRegistry`, and `ExpressionCompilationCache` public entry points.
    ```csharp
    // Before (Direct Invocation of Internal Engine Helpers)
    using EricksonLopez.Specification;

    bool equal = ExpressionEqualityComparer.Default.Equals(expr1, expr2);
    string debugText = ExpressionDebugFormatter.Format(expr1);

    // After (Public Specification Contracts and Debug Formatter Registry)
    using EricksonLopez.Specification;

    var spec = Spec.For<Customer>(c => c.IsActive);
    string debugText = ExpressionDebugFormatterRegistry.Format(spec.ToExpression());
    ```

- **BC-020: Enforced Composition Depth Ceiling (`ExpressionComposer.MaxDepth = 64`)**
  - **Component**: `ExpressionComposer` (`src/EricksonLopez.Specification/Engine/ExpressionComposer.cs`)
  - **Previous State**: Chaining `.And(...)` / `.Or(...)` or `ExpressionComposer.And/Or/Not` accepted unbounded AST depths until process `StackOverflowException`.
  - **Current State**: Enforces `ExpressionComposer.MaxDepth = 64`, throwing `InvalidOperationException` when composed expression depth exceeds `64`.
  - **Impact**: Dynamic loops chaining more than `64` nested specification levels throw `InvalidOperationException`.
  - **Migration**: Combine dynamic specification lists via balanced collection factories `Spec.All(...)` / `Spec.Any(...)`.
    ```csharp
    // Before (Unbounded Dynamic Loop Chaining)
    using EricksonLopez.Specification;

    var spec = Spec.True<Customer>();
    foreach (var filter in filterSpecs) // > 64 items causes depth > MaxDepth
    {
        spec = spec.And(filter);
    }

    // After (Balanced Tree Composition via Spec.All / Spec.Any)
    using EricksonLopez.Specification;

    Specification<Customer> combined = Spec.All(filterSpecs);
    ```

- **BC-021: Replaced `ExpressionInterpreter` 4-Namespace Denylist with Strict Immutable Type Allowlist (`SafeAllowedTypes`)**
  - **Component**: `ExpressionInterpreter` (`src/EricksonLopez.Specification/Engine/ExpressionInterpreter.cs`)
  - **Previous State**: Only blocked 4 namespaces (`System.Diagnostics`, `System.IO`, `System.Reflection`, `System.Environment`), permitting arbitrary calls such as `Activator.CreateInstance` or `Type.GetType` during interpreted evaluation.
  - **Current State**: Enforces an immutable `SafeAllowedTypes` allowlist (`String`, `Math`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `Guid`, `Convert`, `Enumerable`, `MemoryExtensions`, `Regex`, primitive types, and standard collection interfaces), throwing `InvalidOperationException` on any non-allowlisted method call.
  - **Impact**: Specifications evaluated via `IsSatisfiedBy` invoking custom static helpers or non-allowlisted BCL APIs throw `InvalidOperationException`.
  - **Migration**: Restrict specification predicates to allowlisted pure operations, or use `ToCompiledPredicate()` in trusted JIT environments.
    ```csharp
    // Before (Custom Static Helper Invoked in Interpreted Mode)
    using EricksonLopez.Specification;

    public static class TaxHelper { public static decimal Gross(decimal net) => net * 1.18m; }
    var spec = Spec.For<Order>(o => TaxHelper.Gross(o.NetTotal) > 100m);
    bool match = spec.IsSatisfiedBy(order); // Throws InvalidOperationException in v3.0.0

    // After (Allowlisted Pure Expressions or JIT Compilation)
    using EricksonLopez.Specification;

    var spec = Spec.For<Order>(o => o.NetTotal * 1.18m > 100m);
    bool match = spec.IsSatisfiedBy(order);
    ```

- **BC-022: Enabled Roslyn Diagnostics `SPEC012` and `SPEC013` by Default at `Warning` Severity**
  - **Component**: `BooleanContextSpecificationAnalyzer` (`SPEC012`), `BitwisePrecedenceSpecificationAnalyzer` (`SPEC013`), `SpecificationDiagnosticDescriptors` (`src/EricksonLopez.Specification.Analyzers/`)
  - **Previous State**: `EricksonLopez.Specification.Analyzers` shipped 11 diagnostics (`SPEC001`–`SPEC011`); `if (spec)` and unparenthesized `a | b & c` compiled without diagnostic warnings.
  - **Current State**: Introduces `SPEC012` (`SpecificationInBooleanContext`) and `SPEC013` (`UnparenthesizedBitwiseSpecificationComposition`), both enabled by default at `DiagnosticSeverity.Warning`.
  - **Impact**: Projects referencing `EricksonLopez.Specification.Analyzers` with `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` fail compilation on `if (spec)` (`SPEC012`) or unparenthesized mixed `&` and `|` compositions (`SPEC013`).
  - **Migration**: Replace direct boolean evaluation with `spec.IsSatisfiedBy(candidate)` (`SPEC012`) and add explicit parentheses or use `.And(...)`/`.Or(...)` (`SPEC013`).
    ```csharp
    // Before (Triggers SPEC012 and SPEC013 Warnings/Errors)
    using EricksonLopez.Specification;

    if (activeSpec) { /* dead branch */ }
    var combined = specA | specB & specC;

    // After (Explicit Candidate Evaluation and Parenthesized Composition)
    using EricksonLopez.Specification;

    if (activeSpec.IsSatisfiedBy(customer)) { /* valid evaluation */ }
    var combined = specA | (specB & specC);
    ```

- **BC-023: Emitted `[Spec]`, `[SpecColumnResolver]`, and `NamingConvention` as `internal` `[Embedded]` Types**
  - **Component**: `SpecificationGenerator` (`src/EricksonLopez.Specification.Generators/SpecificationGenerator.cs`)
  - **Previous State**: Emitted `SpecAttribute`, `SpecColumnResolverAttribute`, and `NamingConvention` as `public` types in namespace `EricksonLopez.Specification` inside each consuming assembly.
  - **Current State**: Emits all three generated types as `internal` annotated with `[Microsoft.CodeAnalysis.Embedded]` to prevent `CS0436` cross-project conflicts.
  - **Impact**: Code referencing `SpecAttribute`, `SpecColumnResolverAttribute`, or `NamingConvention` across assembly boundaries or exposing them in `public` member signatures fails compilation (`CS0122` / `CS0050`).
  - **Migration**: Apply `[Spec]` and `[SpecColumnResolver]` locally within the declaring assembly and avoid exposing the generated attribute or enum types in public API signatures.
    ```csharp
    // Before (Cross-Assembly or Public Exposure of Generated Attribute/Enum)
    using EricksonLopez.Specification;

    public static NamingConvention DefaultConvention => NamingConvention.SnakeCase; // CS0050 in v3.0.0

    // After (Assembly-Local Attribute Usage with Internal/Private Scope)
    using EricksonLopez.Specification;

    [SpecColumnResolver(typeof(Customer), Convention = NamingConvention.SnakeCase)]
    public sealed partial class CustomerColumnResolver;
    ```

- **BC-024: Added `where TDocument : class` Constraint and Changed `ListAsync` and `CountAsync` Return Types on `MongoReadRepository<TDocument>`**
  - **Component**: `MongoReadRepository<TDocument>` (`src/EricksonLopez.Specification.MongoDB/MongoReadRepository.cs`)
  - **Previous State**: `MongoReadRepository<TDocument>` had no `class` constraint, `ListAsync` returned `Task<List<TDocument>>`, and `CountAsync` returned `Task<long>`.
  - **Current State**: Implements `IReadRepository<TDocument>` with `where TDocument : class`, returns `Task<IReadOnlyList<TDocument>>` from `ListAsync`, returns `Task<int>` from `CountAsync`, and provides `LongCountAsync` returning `Task<long>`.
  - **Impact**: Passing struct `TDocument` types fails with `CS0452`; callers mutating the returned `List<TDocument>` (`.Add()`, `.Sort()`) or assigning `CountAsync` to `long` variables requiring `long` precision fail compilation (`CS0029`/`CS1061`) and precompiled callers throw `MissingMethodException`.
  - **Migration**: Consume `IReadOnlyList<TDocument>` from `ListAsync` and invoke `LongCountAsync` when 64-bit document counts are required.
    ```csharp
    // Before (Concrete List<T> and 64-bit CountAsync)
    using System.Collections.Generic;
    using EricksonLopez.Specification.MongoDB;

    List<CustomerDoc> docs = await repository.ListAsync(querySpec, cancellationToken);
    long total = await repository.CountAsync(querySpec, cancellationToken);

    // After (IReadOnlyList<T> and LongCountAsync)
    using System.Collections.Generic;
    using EricksonLopez.Specification.MongoDB;

    IReadOnlyList<CustomerDoc> docs = await repository.ListAsync(querySpec, cancellationToken);
    long total = await repository.LongCountAsync(querySpec, cancellationToken);
    ```

- **BC-025: Replaced Parameterless `OracleDialect()` Constructor with 2-Parameter Optional Signature**
  - **Component**: `OracleDialect` (`src/EricksonLopez.Specification.Oracle/OracleDialect.cs`)
  - **Previous State**: Exposed a parameterless `public OracleDialect()` constructor.
  - **Current State**: Replaced with `public OracleDialect(bool uppercaseIdentifiers = false, bool coerceBooleanToNumber = false)` without retaining a 0-argument overload.
  - **Impact**: Precompiled binaries invoking `OracleDialect..ctor()` throw `MissingMethodException` at runtime.
  - **Migration**: Recompile against `3.0.0` or use the shared `OracleDialect.Default` / `OracleDialect.Uppercase` singletons.
    ```csharp
    // Before (Precompiled Call to 0-Parameter Constructor)
    using EricksonLopez.Specification.Oracle;

    var dialect = new OracleDialect();

    // After (Singleton or Recompiled Constructor)
    using EricksonLopez.Specification.Oracle;

    var dialect = OracleDialect.Default;
    var uppercaseDialect = OracleDialect.Uppercase;
    ```

- **BC-026: Replaced 2-Parameter `QuerySpecTranslator<T>` Constructor with 3-Parameter Optional Signature (`schemaName`)**
  - **Component**: `QuerySpecTranslator<T>` (`src/EricksonLopez.Specification.Sql/QuerySpecTranslator.cs`)
  - **Previous State**: Exposed `public QuerySpecTranslator(string tableName, IColumnNameResolver? columnNameResolver = null)`.
  - **Current State**: Replaced with `public QuerySpecTranslator(string tableName, IColumnNameResolver? columnNameResolver = null, string? schemaName = null)` without retaining a 2-parameter overload.
  - **Impact**: Precompiled binaries invoking the 2-parameter constructor throw `MissingMethodException` at runtime.
  - **Migration**: Recompile consuming assemblies against `EricksonLopez.Specification.Sql` `3.0.0` (optionally passing `schemaName`).
    ```csharp
    // Before (2-Parameter Constructor Binary Call)
    using EricksonLopez.Specification.Sql;

    var translator = new QuerySpecTranslator<Customer>("customers", SnakeCaseColumnNameResolver.Default);

    // After (Recompiled Call with Optional schemaName)
    using EricksonLopez.Specification.Sql;

    var translator = new QuerySpecTranslator<Customer>("customers", SnakeCaseColumnNameResolver.Default, schemaName: "sales");
    ```

- **BC-027: Changed `FullTextPredicateNode` Constructor Parameter Casing, Removed `Deconstruct`, and Enforced Language Identifier Validation**
  - **Component**: `FullTextPredicateNode` (`src/EricksonLopez.Specification.Sql/FullTextPredicateNode.cs`)
  - **Previous State**: Positional record `FullTextPredicateNode(string ColumnName, string ParameterName, string Language = "english")` with `Deconstruct(out string, out string, out string)` and no language identifier validation.
  - **Current State**: Standard record with `camelCase` constructor parameters (`columnName`, `parameterName`, `language`), no positional `Deconstruct` method, and strict ASCII identifier validation (`[A-Za-z_][A-Za-z0-9_]*`) throwing `ArgumentException`.
  - **Impact**: Positional deconstruction (`var (col, param, lang) = node;`), named constructor arguments (`ColumnName:`), and non-identifier language values fail compilation (`CS8129`/`CS1739`) or throw `ArgumentException`.
  - **Migration**: Access properties directly (`ColumnName`, `ParameterName`, `Language`), update named constructor arguments to `camelCase`, and supply valid ASCII identifier language names.
    ```csharp
    // Before (PascalCase Named Args and Deconstruction)
    using EricksonLopez.Specification.Sql;

    var node = new FullTextPredicateNode(ColumnName: "bio", ParameterName: "p1", Language: "english");
    var (col, param, lang) = node;

    // After (camelCase Named Args and Property Access)
    using EricksonLopez.Specification.Sql;

    var node = new FullTextPredicateNode(columnName: "bio", parameterName: "p1", language: "english");
    string col = node.ColumnName;
    string param = node.ParameterName;
    string lang = node.Language;
    ```

- **BC-028: Fail-Closed `QuerySpecTranslator<T>` Expression Guards and NUL-Character Identifier Rejection**
  - **Component**: `QuerySpecTranslator<T>` (`src/EricksonLopez.Specification.Sql/QuerySpecTranslator.cs`), `SqlDialectBase` (`src/EricksonLopez.Specification.Sql/SqlDialectBase.cs`)
  - **Previous State**: Unsupported or non-constant expressions, multi-argument `StringComparison` string overloads, and `null` arguments in `Contains`/`Spec.Between`/`Spec.FullText` could degrade silently to `IS NULL` or unescaped patterns, and NUL (`'\0'`) characters in identifiers/tags were not rejected.
  - **Current State**: Throws `NotSupportedException` for non-constant RHS expressions, unsupported string method overloads, custom `IEqualityComparer` in `Contains`, and `null` collections/bounds; throws `ArgumentException` when SQL table names, schema names, column identifiers, or query tags contain NUL (`'\0'`) characters.
  - **Impact**: Queries relying on unsupported expressions or passing `null` collections/bounds into `QuerySpecTranslator<T>` fail fast with `NotSupportedException` or `ArgumentException`.
  - **Migration**: Evaluate dynamic inputs and non-null collections before constructing specifications, and use single-argument `Contains`/`StartsWith`/`EndsWith` or `Spec.FullText` for case-insensitive matching.
    ```csharp
    // Before (StringComparison Overload and Nullable Collection in SQL Translation)
    using System;
    using System.Collections.Generic;
    using EricksonLopez.Specification;

    List<string>? allowedCodes = null;
    var spec = QuerySpec<Customer>.Empty
        .Where(c => c.Name.Contains("vip", StringComparison.OrdinalIgnoreCase))
        .Where(c => allowedCodes!.Contains(c.CountryCode));

    // After (Validated Non-Null Collection and Spec.FullText)
    using System.Collections.Generic;
    using EricksonLopez.Specification;

    IReadOnlyList<string> allowedCodes = ["US", "CA"];
    var spec = QuerySpec<Customer>.Empty
        .Where(Spec.FullText<Customer>(c => c.Name, "vip"))
        .Where(c => allowedCodes.Contains(c.CountryCode));
    ```

- **BC-029: Sanitized `Database.Error` Messages and Propagated Non-Infrastructure Exceptions in `ReadRepositoryResultExtensions`**
  - **Component**: `ReadRepositoryResultExtensions` (`src/EricksonLopez.Specification.Result/ReadRepositoryResultExtensions.cs`)
  - **Previous State**: Caught every non-`OperationCanceledException` exception and returned `Error.Failure("Database.Error", ex.Message)`, leaking raw exception messages and swallowing caller bugs.
  - **Current State**: Returns a constant sanitized message (`"An unexpected database error occurred while executing the specification."`) for `Database.Error` and propagates `OperationCanceledException`, `ArgumentException`, `NotSupportedException`, and `ObjectDisposedException` without wrapping them in `Result.Failure`.
  - **Impact**: Callers inspecting `error.Description` for database exception substrings no longer see raw `ex.Message`, and callers passing invalid arguments or disposed contexts receive thrown exceptions instead of `Result.Failure`.
  - **Migration**: Match on `error.Code == "Database.Error"` rather than exception message strings, and handle programming/disposal exceptions outside the repository `Result` boundary.
    ```csharp
    // Before (Inspecting Raw Exception Message in Database.Error)
    using EricksonLopez.Result;
    using EricksonLopez.Specification.Result;

    var res = await repository.ListResultAsync(spec, ct);
    if (res.IsFailure && res.Error.Description.Contains("timeout")) { /* matched raw ex.Message */ }

    // After (Matching Error Code Only)
    using EricksonLopez.Result;
    using EricksonLopez.Specification.Result;

    var res = await repository.ListResultAsync(spec, ct);
    if (res.IsFailure && res.Error.Code == "Database.Error") { /* handle sanitized failure */ }
    ```

- **BC-030: `EfReadRepository<TDbContext, TEntity>.GetByIdAsync` Enforces `AsNoTracking()` and Rejects Composite or Shadow Primary Keys**
  - **Component**: `EfReadRepository<TDbContext, TEntity>.GetByIdAsync<TId>` (`src/EricksonLopez.Specification.EntityFrameworkCore/EfReadRepository.cs`)
  - **Previous State**: Delegated to `DbSet.FindAsync([id], cancellationToken)`, returning change-tracked entities and supporting composite/shadow primary keys.
  - **Current State**: Executes `DbSet.AsNoTracking().FirstOrDefaultAsync(...)` over single-column CLR primary keys, throwing `NotSupportedException` for composite or shadow primary keys and `ArgumentException` for incompatible key CLR types.
  - **Impact**: Callers mutating entities returned by `GetByIdAsync` expecting EF Core change tracking see no persisted updates unless re-attached, and entities with composite or shadow keys throw `NotSupportedException`.
  - **Migration**: Explicitly attach/track entities when performing writes, and use `FirstOrDefaultAsync` with a `QuerySpec<TEntity>` predicate for composite or shadow keys.
    ```csharp
    // Before (Relied on Implicit Change Tracking from FindAsync)
    using EricksonLopez.Specification.EntityFrameworkCore;

    var entity = await efReadRepository.GetByIdAsync(customerId, ct);
    entity!.Deactivate();
    await dbContext.SaveChangesAsync(ct); // Tracked automatically in v2.0.0

    // After (No-Tracking Read Repository; Use FirstOrDefaultAsync or Explicit Attach for Writes)
    using EricksonLopez.Specification;
    using EricksonLopez.Specification.EntityFrameworkCore;

    var entity = await efReadRepository.FirstOrDefaultAsync(
        QuerySpec<Customer>.Empty.Where(c => c.Id == customerId),
        ct);
    ```

### Added

- **Native AOT ADO.NET Execution (`SqlConnectionExtensions`):** Added 100% reflection-free `DbConnection.QueryAsync`, `QueryFirstOrDefaultAsync`, `CountAsync`, and `AnyAsync` extensions in `EricksonLopez.Specification.Sql` accepting explicit `DbDataReader` materializers.
- **Roslyn Diagnostics `SPEC012` & `SPEC013`:** Added `BooleanContextSpecificationAnalyzer` (`SPEC012`) flagging direct boolean evaluation of `Specification<T>` instances (`if (spec)`) and `BitwisePrecedenceSpecificationAnalyzer` (`SPEC013`) flagging unparenthesized mixed `&` and `|` specification compositions.
- **Ordering, Repository & Result Extensions:** Added `IOrderClause<T>`, `OrderClause<T, TKey>`, `QuerySpec<T>.ClearOrdering()`, `ResetOrderBy<TKey>()`, `ResetOrderByDescending<TKey>()`, `QuerySpecLinqExtensions.Count`/`Any`/`ApplyCriteriaOnly` on `QuerySpec<T>`, `QuerySpecDapperExtensions.QuerySingleOrDefaultAsync<T>`, `SpecificationDapperExtensions.QuerySingleOrDefaultAsync<T>`/`AnyAsync<T>`, `MongoReadRepository<TDocument>.ListAsync<TResult>`/`SingleOrDefaultAsync`/`AnyAsync`/`GetByIdAsync`/`LongCountAsync`, and `ReadRepositoryResultExtensions.ListResultAsync<T, TResult>`/`CountResultAsync<T>`/`AnyResultAsync<T>`.
- **Core & EF Core Contracts:** Added `Specification` static companion class, `ISpecification<T>.And/Or/Not` and `IExpressionSpecification<T>.ToCompiledPredicate()` default interface implementations, `QuerySpecExtensions` overloads for `QuerySpec<T, TResult>`, and `SpecificationDbContextOptionsExtensions.UseSpecification()`.
- **SQL AST Nodes & Oracle Catalog Support:** Added `BooleanConstantPredicateNode`, `ColumnComparisonPredicateNode`, `QueryModel.SchemaName`/`Tag`, `OracleDialect.Uppercase`, `coerceBooleanToNumber`, automatic `> 1000` `IN`-list chunking (`ORA-01795`), and optional `schemaName` support on `QuerySpecTranslator<T>`.

### Changed

- **Canonical Ecosystem Integration:** Adopted canonical `EricksonLopez.DapperExtensions` (`3.0.0`) `IUnitOfWork` and upgraded `EricksonLopez.Result` (`4.0.0`).
- **Incremental Source Generator Caching & Isolation:** Refactored `SpecificationGenerator` to pure value-equatable models (`ColumnResolverTargetModel`, `SpecTargetModel`) with `[Microsoft.CodeAnalysis.Embedded]` `internal` attributes, inherited base-entity property discovery, nested/generic partial class support, and acronym-aware `snake_case`.

### Removed

- **Internal Raw SQL AST Node:** Removed the `internal` `RawPredicateNode` record from `EricksonLopez.Specification.Sql` in accordance with `ADR-013`.
- **Duplicate Shadow `IUnitOfWork`:** Removed `src/EricksonLopez.Specification.DapperExtensions/IUnitOfWork.cs` in favor of `EricksonLopez.DapperExtensions` `3.0.0`.

### Fixed

- **Lexical De Bruijn Parameter Coordinates & Cache Isolation:** Fixed nested same-type lambda parameter collisions in `ExpressionEqualityComparer` and `ExpressionHasher`, removed side-effecting static getter evaluation during hashing, and extracted `Specification<T>` instance fields in `ClosureConstantExtractor`.
- **100% `Reflection.Emit`-Free `ExpressionInterpreter`:** Replaced `LambdaExpression.Compile()` inside `ExpressionInterpreter` with native scoped AST evaluation for nested LINQ sub-lambdas (`Any`, `All`, `Count`, `Where`, `Select`), C# 14 `MemoryExtensions.Contains`, lifted `bool?` `Not`, Kleene 3-valued `&`/`|`/`^`, IEEE 754 `NaN`, and value-object operators.
- **SQL 3VL, `QueryPlanCache` Parameter-Shape Safety & Wildcard Escaping:** Keyed `QueryPlanCache` by `(CriteriaShape, TableName, ColumnNameResolver)` distinguishing `null` vs non-`null` constants (`IS NULL` vs `= @p`), escaped `%`, `_`, and `\` wildcards across SQL dialects and EF Core `FullTextMethodCallTranslator`, and normalized `IEnumerable<T>` parameters to typed arrays for PostgreSQL `= ANY(@p)`.
- **Keyset `SeekBefore`, Projected `Distinct`, and `Count`/`Any` Parity:** Fixed `SeekBefore` descending window ordering across `Linq`, `Sql`, and `MongoDB`, applied projected `Distinct` after `Select`, stripped pagination/ordering in `EfReadRepository.CountAsync`/`AnyAsync`, and eliminated false `Database.MultipleMatches` conflicts in `ReadRepositoryResultExtensions.SingleOrDefaultResultAsync`.

### Security

- **Strict Interpreter Allowlist & SQL Identifier Validation:** Replaced the 4-namespace denylist in `ExpressionInterpreter` with the immutable `SafeAllowedTypes` allowlist, enforced `ExpressionComposer.MaxDepth = 64`, validated `FullTextPredicateNode.Language` against `[A-Za-z_][A-Za-z0-9_]*`, rejected NUL (`'\0'`) characters in SQL identifiers/tags, and sanitized `Database.Error` descriptions in `ReadRepositoryResultExtensions`.

---

## [2.0.0] - 2026-09-21

### Breaking Changes

- **BC-001: Relocation of `IExpressionSpecification<T>` to `EricksonLopez.Specification.Abstractions` (Binary Compatibility Preserved)**
  - **Component**: `EricksonLopez.Specification.IExpressionSpecification<T>` (`src/EricksonLopez.Specification.Abstractions/IExpressionSpecification.cs:12`, `src/EricksonLopez.Specification/EricksonLopez.Specification.csproj:16-20`)
  - **Previous State**: Resided in assembly `EricksonLopez.Specification.dll` (package `EricksonLopez.Specification`).
  - **Current State**: Relocated to assembly `EricksonLopez.Specification.Abstractions.dll` (package `EricksonLopez.Specification.Abstractions`) with runtime type forwarding (`[assembly: TypeForwardedTo(typeof(IExpressionSpecification<>))]`) in `EricksonLopez.Specification`.
  - **Impact**: Source projects compiling with `<DisableTransitiveProjectReferences>true</DisableTransitiveProjectReferences>` or reflection callers inspecting `typeof(IExpressionSpecification<>).Assembly` observe `EricksonLopez.Specification.Abstractions` instead of `EricksonLopez.Specification` (precompiled binaries remain compatible via `[TypeForwardedTo]`).
  - **Migration**: Reference `EricksonLopez.Specification.Abstractions` directly in contracts-only projects or update reflection assembly assertions to expect `EricksonLopez.Specification.Abstractions`.

- **BC-002: Removal of Transitive Dependency on `EricksonLopez.Specification` in `EricksonLopez.Specification.Linq`**
  - **Component**: `EricksonLopez.Specification.Linq` (`src/EricksonLopez.Specification.Linq/EricksonLopez.Specification.Linq.csproj:12`)
  - **Previous State**: Referenced `EricksonLopez.Specification`, transitively exposing `Specification<T>`, `Spec`, and core domain specification types.
  - **Current State**: References `EricksonLopez.Specification.Abstractions` directly; project and package dependency on `EricksonLopez.Specification` has been eliminated.
  - **Impact**: Projects referencing only `EricksonLopez.Specification.Linq` that implicitly consumed core specification classes (`Specification<T>`, `Spec.For<T>`) fail compilation with `CS0246`.
  - **Migration**: Explicitly install the `EricksonLopez.Specification` NuGet package in consumer projects that construct specifications.

- **BC-003: Construction-Time Range Validation in `Spec.Between`**
  - **Component**: `Spec.Between<T, TProperty>` (`src/EricksonLopez.Specification/Spec.cs`)
  - **Previous State**: Allowed `lower.CompareTo(upper) > 0` without throwing at construction, building an expression tree `(x >= lower && x <= upper)` that evaluated to `false` at query/evaluation time.
  - **Current State**: Validates `lower` and `upper` during factory invocation, throwing `ArgumentException` if `lower.CompareTo(upper) > 0`.
  - **Impact**: Callers passing inverted range bounds (`lower > upper`) to `Spec.Between` synchronously receive `ArgumentException`.
  - **Migration**: Ensure `lower <= upper` before invoking `Spec.Between`, or normalize/swap dynamic user input bounds first.

- **BC-004: Cancellation Exception Re-throw in `ReadRepositoryResultExtensions`**
  - **Component**: `ReadRepositoryResultExtensions` (`src/EricksonLopez.Specification.Result/ReadRepositoryResultExtensions.cs`)
  - **Previous State**: Caught all exceptions including `OperationCanceledException` and returned `Result.Failure(Error.Failure("Database.Error", ex.Message))`.
  - **Current State**: Explicitly catches and rethrows `OperationCanceledException` to preserve cooperative cancellation semantics.
  - **Impact**: Callers awaiting `*ResultAsync` with cancelled tokens receive `OperationCanceledException` instead of a failed `Result<T>`.
  - **Migration**: Catch `OperationCanceledException` at the caller boundary or propagate cooperative cancellation per standard .NET TAP conventions.

- **BC-005: Security Namespace Restrictions in In-Memory `ExpressionInterpreter`**
  - **Component**: `ExpressionInterpreter` (`src/EricksonLopez.Specification/Engine/ExpressionInterpreter.cs`)
  - **Previous State**: Invoked any method call in expressions via reflection without security sandboxing.
  - **Current State**: Blocked execution of methods in `System.Diagnostics`, `System.IO`, `System.Reflection`, and `System.Environment`.
  - **Impact**: Specifications invoking diagnostic tracing, I/O path manipulation, reflection, or environment APIs throw `InvalidOperationException` during interpreted evaluation.
  - **Migration**: Extract external I/O, diagnostic, or environment state evaluation outside of specification expression trees before constructing the predicate.

- **BC-006: AST Traversal Depth Limit (DoS Guard) in `ExpressionEqualityComparer` and `ExpressionHasher`**
  - **Component**: `ExpressionEqualityComparer.Equals` (`src/EricksonLopez.Specification/Engine/ExpressionEqualityComparer.cs`), `ExpressionHasher.Hash` (`src/EricksonLopez.Specification/Engine/ExpressionHasher.cs`)
  - **Previous State**: Traversed unbounded expression tree depths until process `StackOverflowException`.
  - **Current State**: Enforces a maximum recursion depth of `512` nodes (`MaxDepth = 512`) inside the AST equality and hashing engines.
  - **Impact**: Expression trees deeper than `512` nodes evaluated via `ExpressionCompilationCache` or `QueryPlanCache` throw `InvalidOperationException`.
  - **Migration**: Simplify or rebalance deep AST expressions into flattened specifications within the `512` node depth ceiling.

- **BC-007: Keyset Pagination Type Guard in `QuerySpecLinqExtensions`**
  - **Component**: `QuerySpecLinqExtensions.Apply` (`src/EricksonLopez.Specification.Linq/QuerySpecLinqExtensions.cs`)
  - **Previous State**: Permitted any property type selector for cursor pagination, deferring validation to the underlying query provider.
  - **Current State**: Validates that cursor property expressions implement `IComparable` (or nullable underlying), throwing `NotSupportedException` otherwise.
  - **Impact**: Keyset cursor pagination queries targeting non-comparable properties throw `NotSupportedException`.
  - **Migration**: Select cursor properties implementing `IComparable` (e.g., `int`, `long`, `Guid`, `DateTime`, `string`).

- **BC-008: AOT / Trimming Generic Annotations `[DynamicallyAccessedMembers]` on `Any<T>` and `Count<T>`**
  - **Component**: `QuerySpecLinqExtensions.Any<T>` and `QuerySpecLinqExtensions.Count<T>` (`src/EricksonLopez.Specification.Linq/QuerySpecLinqExtensions.cs`)
  - **Previous State**: Generic type parameter `T` had no trimming annotations.
  - **Current State**: `T` is annotated with `[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)]`.
  - **Impact**: Native AOT or trim-enabled callers passing unannotated generic `T` parameters emit `IL2091` warnings (breaking builds when `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`).
  - **Migration**: Propagate `[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)]` to generic caller type parameters.

- **BC-009: Query Filter Chaining Structure in `QuerySpecLinqExtensions.Apply`**
  - **Component**: `QuerySpecLinqExtensions.Apply<T>` (`src/EricksonLopez.Specification.Linq/QuerySpecLinqExtensions.cs`)
  - **Previous State**: Combined multiple criteria into a single `ExpressionComposer.AndAll` lambda passed to one `.Where()` call.
  - **Current State**: Applies criteria as sequential chained `.Where(criterion)` calls directly on `IQueryable<T>` and removes `BuildCombinedPredicate()`.
  - **Impact**: Custom LINQ providers, query interceptors, or test assertions inspecting the `IQueryable` expression tree observe chained `Where` calls instead of a single combined `AndAlso` lambda.
  - **Migration**: Update custom LINQ expression visitors or test assertions to handle sequential `.Where(...)` invocations.

- **BC-010: Query Filter Application in `MongoSpecificationEvaluator.ApplySpecification`**
  - **Component**: `MongoSpecificationEvaluator.ApplySpecification<TDocument>` (`src/EricksonLopez.Specification.MongoDB/MongoSpecificationEvaluator.cs`)
  - **Previous State**: Ignored `specification.Criteria`, applying only `Sort`, `Skip`, and `Limit`.
  - **Current State**: Builds `FilterDefinition<TDocument>` from `specification.Criteria` and assigns or `And`-combines `findFluent.Filter`.
  - **Impact**: MongoDB queries calling `ApplySpecification` now filter documents by `specification.Criteria` instead of returning unfiltered results.
  - **Migration**: Verify `specification.Criteria` on MongoDB `QuerySpec<TDocument>` instances and remove redundant manual filter workarounds.

- **BC-011: AST Evaluation Depth Limit (DoS Guard) in In-Memory `ExpressionInterpreter`**
  - **Component**: `ExpressionInterpreter.Evaluate` (`src/EricksonLopez.Specification/Engine/ExpressionInterpreter.cs`)
  - **Previous State**: Evaluated arbitrary expression tree depths recursively until process `StackOverflowException`.
  - **Current State**: Enforces a maximum recursion depth of `512` nodes (`MaxDepth = 512`), throwing `InvalidOperationException` when exceeded.
  - **Impact**: In-memory specification evaluations (`IsSatisfiedBy`) with AST depth exceeding `512` throw `InvalidOperationException`.
  - **Migration**: Flatten deeply nested composite specifications or use `Spec.All(...)` / `Spec.Any(...)` over balanced predicates.

### Added

- `ExpressionDebugFormatterRegistry` in `EricksonLopez.Specification.Abstractions`: Global thread-safe registry providing pluggable expression AST debug formatting across NativeAOT and JIT environments.
- `ReadRepositoryResultExtensions` in `EricksonLopez.Specification.Result`: Functional result query methods (`ListResultAsync`, `FirstOrDefaultResultAsync`, `SingleOrDefaultResultAsync`, `GetByIdResultAsync`) over `IReadRepository<T>` returning `Result<T>`. Included in the primary build solution for official NuGet distribution.
- C# logical operators on `Specification<T>`: overloaded `&`, `|`, `!`, `true`, `false`, `BitwiseAnd`, `BitwiseOr`, and `LogicalNot`.
- Multi-targeting expansion across all library projects: `.NET 8.0` and `.NET 9.0` support alongside `.NET 10.0`.
- New `Spec.Between` overload supporting nullable property selectors (`Expression<Func<T, TProperty?>>`).
- Collection-based `Spec.All` and `Spec.Any` overloads accepting `IEnumerable<Specification<T>>`.
- LINQ extension overloads in `QuerySpecLinqExtensions`: `Where`, `All`, `FirstOrDefault` over `IQueryable<T>` with `IExpressionSpecification<T>`, and `Where`, `Any`, `All`, `Count`, `FirstOrDefault` over `IEnumerable<T>` with `ISpecification<T>`.
- Fluent `collection.Find(specification)` extension method in `MongoSpecificationEvaluator`.
- `stryker-result-config.json` for dedicated mutation testing of `EricksonLopez.Specification.Result`.
- Comprehensive test suites: `AdversarialRegressionTests`, `ConcurrencyAuditTests`, `FuzzingEngineTests`, `ReadRepositoryResultExtensionsTests`, and `SpecificationLinqExtensionsTests`.

### Changed

- Hardened in-memory `ExpressionInterpreter` and `ExpressionEqualityComparer` node traversal for adversarial expression patterns.
- Parameter re-binding and caching fix in `QuerySpecTranslator`: cached query plans now correctly reparameterize current query arguments rather than retaining stale parameter values.

---

## [1.0.0] - 2026-08-28

### Added

- **Initial Release** of the `EricksonLopez.Specification` ecosystem:
  - **Domain Specifications (`EricksonLopez.Specification` / `EricksonLopez.Specification.Abstractions`):**
    - Pure, immutable, and thread-safe domain predicates via `Specification<T>` and `ISpecification<T>`.
    - 100% Native AOT-safe in-memory evaluation engine (`ExpressionInterpreter`) without runtime IL generation.
    - Parameter-rebinding AST composition (`And`, `Or`, `Not`, `AndAll`, `OrAny`) without `Expression.Invoke`.
    - Fluent specification factory (`Spec.For<T>`, `Spec.True<T>`, `Spec.False<T>`, `Spec.All`, `Spec.Any`).
    - Opt-in AST structural equality cache (`ExpressionCompilationCache`) with `ExpressionEqualityComparer.Default`.
  - **Application Query Descriptors (`QuerySpec<T>` / `QuerySpec<T, TResult>`):**
    - Immutable value descriptors encapsulating filtering (`Where`), projection (`Select`), ordering (`OrderBy`, `OrderByDescending`, `ThenBy`, `ThenByDescending`), and diagnostic query tagging (`TagWith`).
    - First-class pagination support for both standard offset (`Page`, `Skip`, `Take`) and keyset/cursor seek pagination (`SeekAfter`, `SeekBefore`, `WithCursor`).
  - **SQL AST Translation Engine (`EricksonLopez.Specification.Sql`):**
    - Provider-agnostic LINQ expression-to-SQL AST translator (`QuerySpecTranslator<T>`) rendering parameterized SQL query models (`QueryModel`).
    - Bounded LRU query plan caching (`QueryPlanCache`) and structural expression hashing (`ExpressionHasher`).
    - Extensible column mapping via `IColumnNameResolver` (with built-in PascalCase, SnakeCase, and custom resolvers).
  - **SQL Database Dialects:**
    - Dedicated dialect packages for **PostgreSQL** (`EricksonLopez.Specification.PostgreSql`), **Microsoft SQL Server** (`EricksonLopez.Specification.MsSql`), **MySQL** (`EricksonLopez.Specification.MySql`), **MariaDB** (`EricksonLopez.Specification.MariaDb`), **SQLite** (`EricksonLopez.Specification.Sqlite`), and **Oracle Database** (`EricksonLopez.Specification.Oracle`).
  - **ORM & Data Access Integrations:**
    - **Entity Framework Core & LINQ** (`EricksonLopez.Specification.EntityFrameworkCore`, `EricksonLopez.Specification.Linq`): `IQueryable<T>.Apply(querySpec)` extension, generic `IReadRepository<T>` implementation, and Dependency Injection extensions.
    - **Dapper & Micro-ORMs** (`EricksonLopez.Specification.Dapper`, `EricksonLopez.Specification.DapperExtensions`): Parameterized SQL execution extensions (`QueryAsync`, `CountAsync`, `AnyAsync`) over `IDbConnection`.
    - **MongoDB** (`EricksonLopez.Specification.MongoDB`): Direct specification translation to native MongoDB `FilterDefinition<T>` and `SortDefinition<T>`.
    - **Railway-Oriented Result Extensions** (`EricksonLopez.Specification.Result`): Functional query extensions (`ListResultAsync`, `FirstOrDefaultResultAsync`) integrated with `EricksonLopez.Result`.
  - **Compile-Time Roslyn Analyzers & Code Fixes (`EricksonLopez.Specification.Analyzers`):**
    - 11 static diagnostic analyzers (`SPEC001` through `SPEC011`) enforcing sealed specifications, immutability, pure domain expressions, non-translatable method checks, and migration from legacy patterns.
    - Automated CodeFix providers for `SPEC001` (`sealed` modifier) and `SPEC011` (Ardalis migration).
  - **Incremental Source Generators (`EricksonLopez.Specification.Generators`):**
    - Compile-time zero-reflection column name resolvers (`[SpecColumnResolver]`) and strongly-typed specification ordering helpers.
  - **Enterprise Observability & Quality:**
    - Native OpenTelemetry instrumentation via dedicated `ActivitySource` and `Meter` instruments.
    - Comprehensive test suite with $\ge 99\%$ Stryker.NET mutation testing score and full Native AOT trimming verification.

---

[Unreleased]: https://github.com/ericksonlopezf/dotnet-specification/compare/v3.0.0...HEAD
[3.0.0]: https://github.com/ericksonlopezf/dotnet-specification/compare/v2.0.0...v3.0.0
[2.0.0]: https://github.com/ericksonlopezf/dotnet-specification/compare/v1.0.0...v2.0.0
[1.0.0]: https://github.com/ericksonlopezf/dotnet-specification/releases/tag/v1.0.0
