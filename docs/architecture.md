# Architecture — EricksonLopez.Specification

This document describes the architectural design of the `EricksonLopez.Specification` library ecosystem.

> **Core Principle**: A Specification expresses *what* to query. Providers decide *how* to execute it.

---

## 1. Three Non-Negotiable Design Constraints

| Constraint | Consequence |
|---|---|
| **AOT-First** | `ExpressionInterpreter` is the default evaluator on Native AOT (`!RuntimeFeature.IsDynamicCodeCompiled`). `ExpressionCompilationCache` / `ToCompiledPredicate()` are opt-in, JIT-only, and annotated `[RequiresDynamicCode]`. |
| **Dapper/SQL-First** | Expression trees translate to parameterized SQL AST (`QueryModel`) without EF Core. The `EricksonLopez.Specification.Sql` package has zero ORM dependencies. |
| **DDD Correct** | `Specification<T>` is predicate-only (Domain layer). `QuerySpec<T>` and `QuerySpec<T, TResult>` carry query concerns (Application layer). They are strictly separated types. |

---

## 2. Package Dependency Graph

No circular dependencies. Zero upward dependencies. All 17 `src/` package references follow strict Clean Architecture layers:

```mermaid
flowchart TD
    ABS["EricksonLopez.Specification.Abstractions"]
    CORE["EricksonLopez.Specification"]
    LINQ["EricksonLopez.Specification.Linq"]
    SQL["EricksonLopez.Specification.Sql"]

    PG["EricksonLopez.Specification.PostgreSql"]
    MSSQL["EricksonLopez.Specification.MsSql"]
    MYSQL["EricksonLopez.Specification.MySql"]
    MARIADB["EricksonLopez.Specification.MariaDb"]
    SQLITE["EricksonLopez.Specification.Sqlite"]
    ORACLE["EricksonLopez.Specification.Oracle"]

    DAPPER["EricksonLopez.Specification.Dapper"]
    EFCORE["EricksonLopez.Specification.EntityFrameworkCore"]
    MONGO["EricksonLopez.Specification.MongoDB"]
    DAPPEREXT["EricksonLopez.Specification.DapperExtensions"]
    RESULT["EricksonLopez.Specification.Result"]

    ANA["EricksonLopez.Specification.Analyzers"]
    GEN["EricksonLopez.Specification.Generators"]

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
    EFCORE --> LINQ
    MONGO --> ABS
    DAPPEREXT --> CORE
    DAPPEREXT --> SQL
    DAPPEREXT --> DAPPER
    RESULT --> ABS

    ANA -.->|"Build-Time Analysis"| ABS
    GEN -.->|"Build-Time Generation"| SQL
```

---

## 3. Layer Mapping (Clean Architecture)

```mermaid
flowchart TD
    subgraph Domain["Domain Layer"]
        Spec["Specification&lt;T&gt; (pure predicate)"]
        SpecFactory["Spec.For / Spec.True / Spec.False / Spec.All / Spec.Any"]
    end

    subgraph Application["Application Layer"]
        QS["QuerySpec&lt;T&gt; / QuerySpec&lt;T, TResult&gt; (filter, order, pagination, projection)"]
        Repo["IReadRepository&lt;T&gt;"]
        Res["ReadRepositoryResultExtensions"]
    end

    subgraph Infrastructure["Infrastructure Layer"]
        direction TB
        subgraph LinqProvider["LINQ & ORM Adapters"]
            LINQ_P["QuerySpecLinqExtensions.Apply()"]
            EF_REPO["EfReadRepository&lt;TDbContext, TEntity&gt;"]
            MONGO_P["MongoSpecificationEvaluator / MongoReadRepository&lt;TDocument&gt;"]
        end
        subgraph SqlProvider["SQL AST & Dapper Adapters"]
            SQL_TRANS["QuerySpecTranslator&lt;T&gt;"]
            SQL_DIALECT["ISqlDialect (PostgreSQL, MsSql, MySql, MariaDb, Sqlite, Oracle)"]
            DAPPER_P["QuerySpecDapperExtensions / SqlConnectionExtensions / SpecificationDapperExtensions"]
        end
    end

    subgraph External["Persistence Engines"]
        DB_REL["Relational DB (PostgreSQL, MSSQL, MySQL, MariaDB, SQLite, Oracle)"]
        DB_DOC["Document DB (MongoDB)"]
    end

    Spec -->|".And() / .Or() / .Not()"| QS
    Spec -->|".ToQuerySpec()"| QS
    QS -->|"Apply()"| LINQ_P
    QS -->|"Translate()"| SQL_TRANS
    QS -->|"GetFilter() / GetSort()"| MONGO_P
    Repo --> Res
    SQL_TRANS --> SQL_DIALECT
    SQL_DIALECT --> DAPPER_P
    LINQ_P --> EF_REPO
    EF_REPO --> DB_REL
    DAPPER_P --> DB_REL
    MONGO_P --> DB_DOC
```

---

## 4. Main Query Execution Flow

```mermaid
sequenceDiagram
    participant App as "Application Handler"
    participant Spec as "QuerySpec<T>"
    participant Trans as "QuerySpecTranslator<T>"
    participant AST as "QueryModel"
    participant Dialect as "ISqlDialect"
    participant DB as "Database (Dapper / ADO.NET)"

    App->>Spec: "Instantiate (Where, OrderBy, Page)"
    App->>Trans: "Translate(spec)"
    activate Trans
    Trans->>Spec: "Read Expressions (Criteria, OrderClauses)"
    Trans->>Trans: "Transform to SqlPredicateNode AST"
    Trans-->>AST: "Return QueryModel"
    deactivate Trans

    App->>Dialect: "Render(queryModel)"
    activate Dialect
    Dialect->>Dialect: "Traverse AST to parameterized SQL"
    Dialect-->>App: "Return SqlQuery (Sql + Parameters)"
    deactivate Dialect

    App->>DB: "QueryAsync(spec, translator, dialect)"
    DB-->>App: "Return entities"
```

---

## 5. Expression Lifecycle

```mermaid
stateDiagram-v2
    [*] --> ExpressionTree: "Specification<T> instantiation"

    state ExpressionTree {
        [*] --> Constructed
        Constructed --> Composed: "And / Or / Not / AndAll / OrAny"
        Composed --> [*]
    }

    ExpressionTree --> IQueryable: "QuerySpecLinqExtensions.Apply()"
    ExpressionTree --> SqlAST: "QuerySpecTranslator<T>.Translate()"
    ExpressionTree --> InMemoryAOT: "ExpressionInterpreter.Evaluate()"
    ExpressionTree --> InMemoryJIT: "ExpressionCompilationCache.GetOrCompile()"
    ExpressionTree --> MongoFilter: "MongoSpecificationEvaluator.GetFilter()"

    IQueryable --> Executed: "EF Core / LINQ provider"
    SqlAST --> SqlString: "ISqlDialect.Render()"
    SqlString --> Executed: "Dapper / SqlConnectionExtensions"
    MongoFilter --> Executed: "MongoReadRepository<TDocument>"

    Executed --> [*]
```

---

## 6. Error & Fault Decision Tree

```mermaid
flowchart TD
    Entry["Caller Invokes Specification / QuerySpec / Repository"] --> CheckArg{"Valid Arguments & Bounds?"}
    CheckArg -->|"No (null / lower > upper / page < 1 / NUL char)"| GuardEx["Throw ArgumentNullException / ArgumentOutOfRangeException / ArgumentException"]
    CheckArg -->|"Yes"| Path{"Execution Path?"}
    Path -->|"In-Memory AOT"| Interp["ExpressionInterpreter.Evaluate()"]
    Path -->|"SQL Translation"| Trans["QuerySpecTranslator&lt;T&gt;.Translate()"]
    Path -->|"Result Repository"| ResExt["ReadRepositoryResultExtensions"]
    Interp -->|"Depth > 512 or Non-Allowlisted Type"| InvalidOp["Throw InvalidOperationException"]
    Interp -->|"Supported AST"| BoolOut["Return bool"]
    Trans -->|"Unsupported Method"| NotSup["Throw NotSupportedException"]
    Trans -->|"Supported AST"| QueryOut["Return QueryModel -> ISqlDialect.Render()"]
    ResExt -->|"0 Matches"| NotFound["Result.Failure(Error.NotFound)"]
    ResExt -->|"Multiple Matches (SingleOrDefault)"| Conflict["Result.Failure(Error.Conflict)"]
    ResExt -->|"DB Exception"| Sanitized["Result.Failure(Error.Failure Database.Error)"]
    ResExt -->|"Cancellation / Argument Fault"| Propagate["Rethrow OperationCanceledException / ArgumentException"]
    ResExt -->|"Success"| Ok["Result.Success(value)"]
```

---

## 7. Key Components

### Contracts & Domain Layer

| Component | Package | Type | Responsibility |
|---|---|---|---|
| `ISpecification<T>` | `Abstractions` | Interface | Minimal marker and predicate contract for specifications |
| `IExpressionSpecification<T>` | `Abstractions` | Interface | Exposes strongly-typed expression tree |
| `Specification<T>` | `Specification` | Abstract class | Encapsulates a business rule as `Expression<Func<T,bool>>` |
| `Specification` | `Specification` | Static class | Non-generic CA1000 companion (`BitwiseAnd`, `BitwiseOr`, `LogicalNot`, `For`, `True`, `False`, `All`) |
| `Spec` | `Specification` | Static factory | Creates inline specifications (`For`, `True`, `False`, `All`, `Any`, `Between`, `InRange`, `FullText`, `MatchesFullText`, `Search`) |
| `ExpressionDebugFormatterRegistry` | `Abstractions` | Static registry | Global registry for pluggable expression debug formatting |

### Expression Engine (`EricksonLopez.Specification`)

| Component | AOT | Responsibility |
|---|---|---|
| `ExpressionComposer` | ✅ Full | Invoke-free `And/Or/Not` (`MaxDepth = 64`) and balanced `AndAll/OrAny` composition |
| `ExpressionInterpreter` | ✅ Annotated | AOT-safe in-memory evaluation via AST tree walk (zero `Reflection.Emit`, `SafeAllowedTypes` sandbox) |
| `ExpressionCompilationCache` | ❌ JIT only | Bounded LRU compiled delegate cache (`[RequiresDynamicCode]`, default `Capacity = 512`) |

### Application Layer (`EricksonLopez.Specification.Abstractions`)

| Component | AOT | Responsibility |
|---|---|---|
| `QuerySpec<T>` | ✅ Full | Immutable sealed record: filter + order + pagination + cursor + tag |
| `QuerySpec<T, TResult>` | ✅ Full | Projected query descriptor with strongly-typed `Select` |
| `IOrderClause<T>` / `OrderClause<T, TKey>` | ✅ Full | Zero-boxing strongly-typed ordering clauses |
| `CursorClause<T>` | ✅ Full | Immutable keyset seek cursor descriptor |
| `IReadRepository<T>` | ✅ Full | Pure asynchronous read repository contract (`where T : class`) |
| `QuerySpecExtensions` | ✅ Full | Fluent extensions (`And`, `Where`, `BuildCombinedPredicate`, `HasOrdering`, `HasPagination`, `HasCriteria`) |

### Infrastructure — LINQ & ORM

| Component | Package | AOT | Responsibility |
|---|---|---|---|
| `QuerySpecLinqExtensions` | `Linq` | ✅ Full | `.Apply(spec)`, `.ApplyCriteriaOnly(spec)`, `.Any(spec)`, `.Count(spec)` on `IQueryable<T>` and `IEnumerable<T>` |
| `EfSpecificationEvaluator` | `EntityFrameworkCore` | ✅ Full | Evaluates `QuerySpec` over EF Core `IQueryable<T>` with diagnostic tagging |
| `EfReadRepository<TDbContext, TEntity>` | `EntityFrameworkCore` | ✅ Full | Concrete `AsNoTracking()` EF Core implementation of `IReadRepository<T>` |
| `QuerySpecEfCoreExtensions` | `EntityFrameworkCore` | ✅ Full | `.Apply(spec, asSplitQuery, ignoreAutoIncludes)` |
| `MongoSpecificationEvaluator` | `MongoDB` | ❌ Driver | Compiles specifications to `FilterDefinition<T>` and `SortDefinition<T>` |
| `MongoReadRepository<TDocument>` | `MongoDB` | ❌ Driver | Full `IReadRepository<TDocument>` + `LongCountAsync` for MongoDB |

### Infrastructure — SQL & Micro-ORMs

| Component | Package | AOT | Responsibility |
|---|---|---|---|
| `QuerySpecTranslator<T>` | `Sql` | ✅ Annotated | Translates `QuerySpec<T>` to `QueryModel` AST with `QueryPlanCache` |
| `QueryModel` / `SqlPredicateNode` | `Sql` | ✅ Full | Provider-agnostic SQL AST (`SqlQuery.Empty`, `FullTextPredicateNode.ValidateLanguageIdentifier`) |
| `ISqlDialect` / `SqlDialectBase` | `Sql` | ✅ Full | Pluggable SQL rendering strategy |
| `QueryPlanCache` | `Sql` | ✅ Full | Bounded $O(1)$ LRU cache (default `512` entries) for translated SQL query models |
| `SqlConnectionExtensions` | `Sql` | ✅ Full | Native AOT `DbConnection` execution with explicit `Func<DbDataReader, T>` materializers |
| `PostgreSqlDialect` | `PostgreSql` | ✅ Full | PostgreSQL rendering (`"col"`, `@pn`, `= ANY(@p)`, `ILIKE`, `LIMIT/OFFSET`) |
| `MsSqlDialect` | `MsSql` | ✅ Full | Microsoft SQL Server rendering (`[col]`, `@pn`, `TOP`, `OFFSET FETCH`) |
| `MySqlDialect` | `MySql` | ✅ Full | MySQL rendering (`` `col` ``, `@pn`, `LIMIT/OFFSET`) |
| `MariaDbDialect` | `MariaDb` | ✅ Full | MariaDB rendering (`` `col` ``, `@pn`, `LIMIT/OFFSET`) |
| `SqliteDialect` | `Sqlite` | ✅ Full | SQLite rendering (`"col"`, `@pn`, `LIMIT/OFFSET`) |
| `OracleDialect` | `Oracle` | ✅ Full | Oracle Database rendering (`"col"`/`Uppercase`, `:pn`, `OFFSET FETCH`, >1000 `IN` chunking) |
| `QuerySpecDapperExtensions` | `Dapper` | ❌ Dapper | `QueryAsync`, `QueryFirstOrDefaultAsync`, `QuerySingleOrDefaultAsync`, `CountAsync`, `AnyAsync` via `IDbConnection` |
| `SpecificationDapperExtensions` | `DapperExtensions` | ❌ Dapper | Executes `QuerySpec<T>` over canonical `EricksonLopez.DapperExtensions.UnitOfWork.IUnitOfWork` |
| `ReadRepositoryResultExtensions` | `Result` | ✅ Full | Railway-oriented `Result<T>` queries (`FirstOrDefaultResultAsync`, `ListResultAsync`, `SingleOrDefaultResultAsync`, `GetByIdResultAsync`, `CountResultAsync`, `AnyResultAsync`) |

### Build-Time Governance & Generation

| Component | Target | Responsibility |
|---|---|---|
| `EricksonLopez.Specification.Analyzers` | `netstandard2.0` | 13 Roslyn analyzers (`SPEC001`–`SPEC013`) & CodeFix providers |
| `EricksonLopez.Specification.Generators` | `netstandard2.0` | Source generator (`SPEC100`) for `[SpecColumnResolver]` (`NamingConvention`) and `[Spec]` ordering |

---

## 8. AOT / Trimming Policy Summary

| Package | Status | Notes |
|---|---|---|
| `Abstractions` | ✅ Full AOT | Pure BCL contracts, zero reflection |
| `Specification` | ✅ Full AOT | Core engine is NativeAOT-safe; JIT cache marked `[RequiresDynamicCode]` |
| `Linq` | ✅ Full AOT | Pure expression passing to LINQ providers |
| `Sql` | ✅ Full AOT | `SqlConnectionExtensions` provides zero-reflection ADO.NET execution |
| `PostgreSql` / `MsSql` / `MySql` / `MariaDb` / `Sqlite` / `Oracle` | ✅ Full AOT | Pure AST string formatters and builders |
| `Dapper` / `DapperExtensions` | ⚠️ JIT / Dapper.AOT | Runtime Dapper reflection; use `SqlConnectionExtensions` or `Dapper.AOT` for Native AOT |
| `EntityFrameworkCore` | ✅ Full AOT | Compatible with EF Core compiled models and AOT-safe `GetByIdAsync` |
| `MongoDB` | ❌ Driver | `MongoDB.Driver` requires JIT runtime |
| `Result` | ✅ Full AOT | Zero-allocation struct `Result` extensions |
| `Analyzers` / `Generators` | N/A | Roslyn compile-time only (`netstandard2.0`) |

See [aot.md](aot.md) for the complete AOT compatibility table and guidance.

---

## 9. Architecture Decision Records

Significant architectural decisions are documented as ADRs in [adr/](adr/).

Key decisions:
- [adr-001](adr/adr-001-no-write-repository.md): No `IRepository<T>` write contract
- [adr-002](adr/adr-002-no-include-theninclude.md): No `Include/ThenInclude` in core
- [adr-006](adr/adr-006-specification-queryspec-separation.md): Specification/QuerySpec separation
- [adr-008](adr/adr-008-expression-trees-as-internal-representation.md): Expression trees as internal representation
- [adr-009](adr/adr-009-aot-first-design.md): AOT-First design
- [adr-010](adr/adr-010-no-efcore-in-core.md): No EF Core in core package
- [adr-013](adr/adr-013-no-raw-sql.md): No raw SQL / `WhereRaw()`
- [adr-018](adr/adr-018-remove-asnotracking-splitquery-from-queryspec.md): Remove AsNoTracking/SplitQuery from QuerySpec
- [adr-019](adr/adr-019-expression-compilation-cache-key-strategy.md): Compilation cache key strategy (structural equality)
- [adr-021](adr/adr-021-queryplancache-lru-bounded.md): QueryPlanCache bounded LRU strategy
- [adr-022](adr/adr-022-spec-all-any-combinators.md): Spec.All / Spec.Any static combinators
- [adr-023](adr/adr-023-ispecification-in-abstractions.md): ISpecification placement in Abstractions
- [adr-027](adr/adr-027-mariadb-and-mysql-dialect-strategy.md): MariaDB and MySQL native dialect strategy
- [adr-028](adr/adr-028-sql-infrastructure-layer-and-dialect-package-decomposition.md): SQL infrastructure layer isolation & dialect decomposition
