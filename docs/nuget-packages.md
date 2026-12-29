# NuGet Packages & Ecosystem

The `EricksonLopez.Specification` ecosystem is organized into modular packages adhering to Clean Architecture principles. Consumers only install what is needed for their target architectural layer and storage providers.

> **Core Principle**: Zero ORM dependency in domain core. Infrastructure complexity and storage dialects are opt-in extension packages.

---

## Central Package Management (CPM)

All external dependencies are centrally versioned in [`Directory.Packages.props`](../Directory.Packages.props).

| Dependency | Pinned Version | Scope |
|---|---|---|
| `Dapper` | 2.1.89 | Micro-ORM SQL execution |
| `Dapper.AOT` | 1.1.0 | Native AOT code generation for Dapper |
| `Npgsql` | 10.0.3 | PostgreSQL provider driver |
| `Microsoft.EntityFrameworkCore` | 10.0.12 | EF Core LINQ and relational engine |
| `Microsoft.EntityFrameworkCore.Relational` | 10.0.12 | EF Core relational extensions |
| `Microsoft.EntityFrameworkCore.InMemory` | 10.0.12 | In-memory testing provider |
| `Microsoft.EntityFrameworkCore.Sqlite` | 10.0.12 | SQLite EF Core provider |
| `MongoDB.Driver` | 3.12.0 | MongoDB document store driver |
| `Microsoft.Extensions.Hosting` | 10.0.11 | Generic host & runtime integration |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | 10.0.12 | Dependency Injection abstractions |
| `Microsoft.CodeAnalysis.CSharp` | 5.9.0 | Roslyn compiler API for analyzers & generators |
| `OpenTelemetry.Api` | 1.10.0 | Distributed tracing and metrics |
| `System.Diagnostics.DiagnosticSource` | 10.0.12 | Observability ActivitySource & Meter |
| `EricksonLopez.Result` | 4.0.0 | Functional Result pattern integration |
| `EricksonLopez.DapperExtensions` | 3.0.0 | Unit-of-Work Dapper execution integration |

---

## Dependency Graph

```mermaid
graph TD
    ABS[EricksonLopez.Specification.Abstractions]
    CORE[EricksonLopez.Specification]
    LINQ[EricksonLopez.Specification.Linq]
    SQL[EricksonLopez.Specification.Sql]
    
    PG[EricksonLopez.Specification.PostgreSql]
    MSSQL[EricksonLopez.Specification.MsSql]
    MYSQL[EricksonLopez.Specification.MySql]
    MARIADB[EricksonLopez.Specification.MariaDb]
    SQLITE[EricksonLopez.Specification.Sqlite]
    ORACLE[EricksonLopez.Specification.Oracle]
    
    DAPPER[EricksonLopez.Specification.Dapper]
    EFCORE[EricksonLopez.Specification.EntityFrameworkCore]
    MONGO[EricksonLopez.Specification.MongoDB]
    DAPPEREXT[EricksonLopez.Specification.DapperExtensions]
    RESULT[EricksonLopez.Specification.Result]
    
    ANA[EricksonLopez.Specification.Analyzers]
    GEN[EricksonLopez.Specification.Generators]

    CORE --> ABS
    LINQ --> ABS
    SQL --> CORE
    
    PG --> SQL
    MSSQL --> SQL
    MYSQL --> SQL
    MARIADB --> SQL
    SQLITE --> SQL
    ORACLE --> SQL
    
    DAPPER --> SQL
    EFCORE --> ABS
    EFCORE --> CORE
    EFCORE --> LINQ
    MONGO --> ABS
    DAPPEREXT --> CORE
    DAPPEREXT --> SQL
    DAPPEREXT --> DAPPER
    RESULT --> ABS
    
    ANA -.->|Build-time| ABS
    GEN -.->|Build-time| SQL
```

---

## Package Catalog

Shipping library packages target **.NET 10 LTS** (`TargetFramework=net10.0` with `LangVersion=14.0`). Tooling packages (`Analyzers` and `Generators`) target `.NET Standard 2.0` (`netstandard2.0`) for broad Roslyn IDE and build host compatibility.

### 1. `EricksonLopez.Specification.Abstractions`
- **Purpose**: Foundational contracts with zero external dependencies.
- **Public Surface**: `ISpecification<T>`, `IExpressionSpecification<T>`, `QuerySpec<T>`, `QuerySpec<T, TResult>`, `IReadRepository<T>`, `OrderClause<T>`, `OrderDirection`, `CursorClause<T>`, `CursorDirection`.
- **AOT Compatibility**: ✅ 100% Native AOT compatible.

### 2. `EricksonLopez.Specification` (Core)
- **Purpose**: Core specification engine, AST expression composition, in-memory interpretation, and diagnostic formatting.
- **Public Surface**: `Specification<T>`, `Specification`, `Spec` static factories/combinators (`Spec.All`, `Spec.Any`, `Spec.Between`, `Spec.FullText`, `Spec.InRange`, `Spec.Search`), `ExpressionComposer`, `ExpressionInterpreter`, `ExpressionCompilationCache`, `SpecificationDiagnostics`. *(Note: low-level `ExpressionSimplifier`, `ExpressionHasher`, `ExpressionEqualityComparer`, and `ExpressionDebugFormatter` are `internal` in v3.0.0.)*
- **AOT Compatibility**: ✅ Full Native AOT compatible via `ExpressionInterpreter` (JIT compilation cache is annotated `[RequiresDynamicCode]`).

### 3. `EricksonLopez.Specification.Linq`
- **Purpose**: Adapter applying `QuerySpec<T>` onto standard `IQueryable<T>` data sources.
- **Public Surface**: `QuerySpecLinqExtensions.Apply()` (two overloads: `QuerySpec<T>` and `QuerySpec<T, TResult>`), `ApplyCriteriaOnly(QuerySpec<T>)`, `Any`, `Count`, `Where`, `All`, `FirstOrDefault`.
- **AOT Compatibility**: ✅ Full Native AOT compatible.

### 4. `EricksonLopez.Specification.Sql`
- **Purpose**: Provider-agnostic SQL AST generation, bounded LRU query plan caching, and Native AOT ADO.NET execution.
- **Public Surface**: `QuerySpecTranslator<T>`, `QueryModel`, `ISqlDialect`, `SqlDialectBase`, `SqlQuery`, `IColumnNameResolver`, `SnakeCaseColumnNameResolver`, `VerbatimColumnNameResolver`, `QueryPlanCache`, `SqlConnectionExtensions`.
- **AOT Compatibility**: ✅ `IsAotCompatible=true` (`QuerySpecTranslator<T>` carries `[RequiresUnreferencedCode]` on closure extraction; `SqlConnectionExtensions` is 100% Native AOT compatible).

### 5. `EricksonLopez.Specification.PostgreSql`
- **Purpose**: PostgreSQL native dialect.
- **Features**: `@pn` named parameters, `"column"` double-quote identifiers, `LIMIT/OFFSET`, opt-in `ILIKE`, native array binding (`= ANY(@p)`), PostgreSQL full-text search (`to_tsvector @@ plainto_tsquery`).
- **AOT Compatibility**: ✅ Full Native AOT compatible.

### 6. `EricksonLopez.Specification.MsSql`
- **Purpose**: Microsoft SQL Server (T-SQL) native dialect.
- **Features**: Bracket quoting (`[column]`), `@pn` parameters, `OFFSET @_skip ROWS FETCH NEXT @_take ROWS ONLY`, `TOP (@_take)` limits, `LIKE` escaping.
- **AOT Compatibility**: ✅ Full Native AOT compatible.

### 7. `EricksonLopez.Specification.MySql`
- **Purpose**: MySQL native dialect.
- **Features**: Backtick quoting (`` `column` ``), `@pn` parameters, `LIMIT @_take OFFSET @_skip`, expanded `IN` clauses.
- **AOT Compatibility**: ✅ Full Native AOT compatible.

### 8. `EricksonLopez.Specification.MariaDb`
- **Purpose**: MariaDB native dialect.
- **Features**: Backtick quoting, `@pn` parameters, `LIMIT @_take OFFSET @_skip`, expanded `IN` clauses.
- **AOT Compatibility**: ✅ Full Native AOT compatible.

### 9. `EricksonLopez.Specification.Sqlite`
- **Purpose**: SQLite native dialect.
- **Features**: Standard identifier escaping (`"column"`), `@pn` parameters, `LIMIT @_take OFFSET @_skip`.
- **AOT Compatibility**: ✅ Full Native AOT compatible.

### 10. `EricksonLopez.Specification.Oracle`
- **Purpose**: Oracle Database dialect.
- **Features**: Double-quote identifier quoting (`"column"` or `Uppercase`), `:pn` named parameters, `OFFSET :_skip ROWS FETCH NEXT :_take ROWS ONLY`, >1000 `IN`-list chunking (`ORA-01795`).
- **AOT Compatibility**: ✅ Full Native AOT compatible.

### 11. `EricksonLopez.Specification.Dapper`
- **Purpose**: High-performance Dapper execution extensions over `IDbConnection`.
- **Public Surface**: `QueryAsync<T>`, `QueryFirstOrDefaultAsync<T>`, `QuerySingleOrDefaultAsync<T>`, `CountAsync`, `AnyAsync`.
- **AOT Compatibility**: ❌ Incompatible (`EX-AOT-PARTIAL`: `<IsAotCompatible>false</IsAotCompatible>` because Dapper uses runtime IL emit; use `SqlConnectionExtensions` or `Dapper.AOT` for Native AOT).

### 12. `EricksonLopez.Specification.EntityFrameworkCore`
- **Purpose**: Asynchronous `IReadRepository<T>` implementation and evaluator for Entity Framework Core DbContexts.
- **Public Surface**: `ISpecificationEvaluator`, `EfSpecificationEvaluator`, `EfReadRepository<T>`, `EfReadRepository<TDbContext, TEntity>`, `QuerySpecEfCoreExtensions`, `SpecificationDbContextOptionsExtensions.UseSpecification`, `SpecificationEntityFrameworkServiceCollectionExtensions`.
- **AOT Compatibility**: ✅ Full compatibility (compatible with EF Core 10 compiled models).

### 13. `EricksonLopez.Specification.MongoDB`
- **Purpose**: MongoDB driver filter/sort evaluator and read repository implementation.
- **Public Surface**: `MongoSpecificationEvaluator`, `MongoSpecificationExtensions`, `MongoReadRepository<TDocument>`.
- **AOT Compatibility**: ❌ Incompatible (`EX-AOT-PARTIAL`: `<IsAotCompatible>false</IsAotCompatible>` due to `MongoDB.Driver` runtime reflection).

### 14. `EricksonLopez.Specification.DapperExtensions`
- **Purpose**: Adapter executing specifications over the canonical `EricksonLopez.DapperExtensions` `3.0.0` `IUnitOfWork` interface.
- **Public Surface**: `SpecificationDapperExtensions` (`QueryAsync`, `QueryFirstOrDefaultAsync`, `QuerySingleOrDefaultAsync`, `CountAsync`, `AnyAsync`).
- **AOT Compatibility**: ❌ Incompatible (`EX-AOT-PARTIAL`: `<IsAotCompatible>false</IsAotCompatible>` due to Dapper runtime reflection).
- **Publish status**: ✅ Included in `publish.yml`.

### 15. `EricksonLopez.Specification.Result`
- **Purpose**: Functional `Result<T>` query extensions over `IReadRepository<T>` using `EricksonLopez.Result` `4.0.0`.
- **Public Surface**: `ReadRepositoryResultExtensions` (`FirstOrDefaultResultAsync`, `SingleOrDefaultResultAsync`, `ListResultAsync`, `GetByIdResultAsync`, `CountResultAsync`, `AnyResultAsync`).
- **AOT Compatibility**: ✅ Full compatibility.
- **Publish status**: ✅ Included in `publish.yml`.

### 16. `EricksonLopez.Specification.Analyzers`
- **Purpose**: Compile-time Roslyn diagnostic analyzers and CodeFix providers (`SPEC001`–`SPEC013`).
- **AOT Compatibility**: N/A (Build-time only, `netstandard2.0`).

### 17. `EricksonLopez.Specification.Generators`
- **Purpose**: Roslyn incremental source generator for compile-time zero-reflection column resolvers (`[SpecColumnResolver]`, `NamingConvention`) and strongly-typed ordering (`[Spec]`), with diagnostic `SPEC100`.
- **AOT Compatibility**: N/A (Build-time only, `netstandard2.0`).
- **Publish status**: ✅ Included in `publish.yml`.

---

## Compatibility Matrix

| Package | Target Framework | Native AOT | Entity Framework Core | Dapper | MongoDB |
|---|:---:|:---:|:---:|:---:|:---:|
| `Abstractions` | `net10.0` | ✅ Full | ✅ Yes | ✅ Yes | ✅ Yes |
| `Specification` (Core) | `net10.0` | ✅ Full (Interpreted) | ✅ Yes | ✅ Yes | ✅ Yes |
| `Linq` | `net10.0` | ✅ Full | ✅ Yes | ❌ N/A | ❌ N/A |
| `Sql` | `net10.0` | ⚠️ Annotated | ❌ N/A | ✅ Yes | ❌ N/A |
| `PostgreSql` | `net10.0` | ✅ Full | ❌ N/A | ✅ Yes | ❌ N/A |
| `MsSql` | `net10.0` | ✅ Full | ❌ N/A | ✅ Yes | ❌ N/A |
| `MySql` | `net10.0` | ✅ Full | ❌ N/A | ✅ Yes | ❌ N/A |
| `MariaDb` | `net10.0` | ✅ Full | ❌ N/A | ✅ Yes | ❌ N/A |
| `Sqlite` | `net10.0` | ✅ Full | ❌ N/A | ✅ Yes | ❌ N/A |
| `Oracle` | `net10.0` | ✅ Full | ❌ N/A | ✅ Yes | ❌ N/A |
| `Dapper` | `net10.0` | ❌ Incompatible | ❌ N/A | ✅ Yes | ❌ N/A |
| `EntityFrameworkCore` | `net10.0` | ✅ Full | ✅ Yes | ❌ N/A | ❌ N/A |
| `MongoDB` | `net10.0` | ❌ Incompatible | ❌ N/A | ❌ N/A | ✅ Yes |
| `DapperExtensions` | `net10.0` | ❌ Incompatible | ❌ N/A | ✅ Yes | ❌ N/A |
| `Result` | `net10.0` | ✅ Full | ✅ Yes | ✅ Yes | ✅ Yes |
| `Analyzers` | `netstandard2.0` (Roslyn 5.9) | N/A (Dev) | N/A | N/A | N/A |
| `Generators` | `netstandard2.0` (Roslyn 5.9) | N/A (Dev) | N/A | N/A | N/A |
