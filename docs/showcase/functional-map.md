# Functional Map & Invariant Model — EricksonLopez.Specification

End-to-end behavioral specification for **EricksonLopez.Specification** (**Archetype I — Functional Primitives, Domain Modeling & Compile-Time Metaprogramming**), grounded strictly in the public contracts of `docs/showcase/api-inventory.md`.

---

## 1. End-to-End Archetype I Lifecycle

```mermaid
flowchart LR
    S1["Stage 1: Construction & Precondition Guard\n(Specification&lt;T&gt;, Spec, QuerySpec&lt;T&gt;)"]
    S2["Stage 2: Immutable Invariant Representation\n(Lazy Expression&lt;Func&lt;T, bool&gt;&gt;, QuerySpec&lt;T&gt;)"]
    S3["Stage 3: Expression & Descriptor Composition\n(ExpressionComposer, ParameterReplacer, OrderClause)"]
    S4["Stage 4: Compile-Time Generation & Analyzers\n(SPEC001-SPEC013, SPEC100, [SpecColumnResolver])"]
    S5["Stage 5: Persistence & Transport Boundary\n(ExpressionInterpreter, QuerySpecTranslator&lt;T&gt;, LINQ, MongoDB)"]
    S6["Stage 6: Deterministic Consumer Matching\n(bool IsSatisfiedBy, SqlQuery, Result&lt;T&gt;)"]

    S1 --> S2 --> S3 --> S4 --> S5 --> S6
```

---

## 2. The 5 Formal Invariant Axes

### Axis (a): Caller Preconditions
- **Non-null domain contracts**: `Specification<T>.IsSatisfiedBy(T)` throws `ArgumentNullException` for `null` reference candidates. `Spec.For`, `Spec.All`, `Spec.Any`, `Spec.Between`, `Spec.Search`, and `QuerySpec<T>.Where` / `OrderBy` / `Select` reject `null` delegates or `null` collection elements synchronously at call time.
- **Range & pagination bounds**: `Spec.Between` enforces `lower.CompareTo(upper) <= 0` at construction (`ArgumentException`). `QuerySpec<T>.Page(page, pageSize)` enforces `page >= 1`, `pageSize >= 1`, and checked `Int32.MaxValue` skip calculation (`ArgumentOutOfRangeException`). `Take(count)` and `WithCursor(..., take)` enforce `take >= 1`; `Skip(count)` enforces `count >= 0`.
- **Injection & identifier safety**: `QuerySpec<T>.TagWith`, `QuerySpecTranslator<T>`, and `SqlDialectBase.QuoteIdentifier` reject `null`, whitespace, and embedded NUL (`\0`) characters (`ArgumentException`). `FullTextPredicateNode.ValidateLanguageIdentifier` strictly enforces `[A-Za-z_][A-Za-z0-9_]*`.
- **Composition depth ceiling**: `ExpressionComposer` enforces `MaxDepth = 64` for binary composition chains and `ExpressionInterpreter` / `ParameterReplacer` enforce `MaxDepth = 512` during AST traversal (`InvalidOperationException`), preventing stack exhaustion from adversarial or unbounded dynamic trees.

### Axis (b): Atomicity & Consistency Boundary
- **Immutable value descriptors**: `QuerySpec<T>` and `QuerySpec<T, TResult>` are `sealed record` types backed by `ImmutableArray<T>`. Combinator methods (`Where`, `OrderBy`, `ResetOrderBy`, `ClearOrdering`, `Page`, `SeekAfter`, `SeekBefore`, `Select`) return new instances without mutating prior references.
- **Read-only query consistency**: Per ADR-001, the ecosystem exposes strictly read-only repository contracts (`IReadRepository<T>`). Transactional consistency across reads and writes is delegated to the caller's unit of work (`IUnitOfWork` in `EricksonLopez.Specification.DapperExtensions` or `DbTransaction` in `SqlConnectionExtensions` / `QuerySpecDapperExtensions`).
- **Lazy single-initialization expression caching**: `Specification<T>` builds `BuildExpression()` at most once via `Lazy<Expression<Func<T, bool>>>(..., isThreadSafe: true)`, guaranteeing structural consistency between in-memory evaluation (`IsSatisfiedBy`) and provider translation (`ToExpression()`).

### Axis (c): Failure Model (`Result`/`Error` vs. Guard Exceptions)
- **Programming & precondition faults (Fast-Fail Exceptions)**: Invalid developer arguments (`ArgumentNullException`, `ArgumentOutOfRangeException`, `ArgumentException`), unsupported AST expressions in SQL translation (`NotSupportedException`), depth limit breaches (`InvalidOperationException`), and non-allowlisted interpreter calls (`InvalidOperationException`) fail fast synchronously.
- **Expected query outcomes (`EricksonLopez.Specification.Result`)**: `ReadRepositoryResultExtensions` converts repository outcomes into explicit Railway-Oriented `Result<T>` values:
  - Missing entity (`FirstOrDefaultResultAsync`, `SingleOrDefaultResultAsync`, `GetByIdResultAsync`) -> `Error.NotFound("{Entity}.NotFound", ...)`
  - Multiple matches (`SingleOrDefaultResultAsync`) -> `Error.Conflict("Database.MultipleMatches", ...)`
  - Unexpected infrastructure failure -> sanitized `Error.Failure("Database.Error", "An unexpected database error occurred while executing the specification.")` (never leaking raw database exception messages or connection details).
  - Cooperative cancellation and developer faults (`OperationCanceledException`, `ArgumentException`, `NotSupportedException`, `ObjectDisposedException`) propagate unchanged.

### Axis (d): Temporal Semantics
- **Bounded LRU plan & delegate retention**:
  - `ExpressionCompilationCache` retains compiled JIT delegates up to bounded `Capacity` (default `512`), evicting least-recently-accessed entries via monotonic `Interlocked.Increment` access sequences.
  - `QueryPlanCache` retains translated `QueryModel` SQL plans up to bounded `Capacity` (default `512`) using an $O(1)$ dictionary + doubly-linked LRU list.
- **Stateless predicate freshness**: Specifications capturing time bounds (such as `DateTime.UtcNow.AddDays(-daysBack)`) capture the instant at construction or read dynamic parameters safely without mutating shared cached plans—`QuerySpecTranslator<T>` extracts fresh `SqlParameter` values on every cache hit so cached `QueryModel` ASTs never leak stale parameter values across requests.

### Axis (e): Safety & Liveness Guarantees Under Concurrency
- **Zero shared mutable state**: Concrete `Specification<T>` subclasses (`SPEC001`/`SPEC002`) and `QuerySpec<T>` descriptors are safe to register as `Singleton` services and evaluate concurrently across threads.
- **Thread-safe caches & registries**: `ExpressionCompilationCache` (`ConcurrentDictionary` + `System.Threading.Lock` eviction), `QueryPlanCache` (`Lock`-synchronized LRU), `Specification<T>._cachedPredicate` (`Volatile.Read` / `Interlocked.CompareExchange`), and `ExpressionDebugFormatterRegistry` (`Volatile.Read` / `Volatile.Write`) guarantee data-race-free execution.
- **AOT & Sandboxed Interpreter Safety**: When `RuntimeFeature.IsDynamicCodeCompiled == false`, `ExpressionInterpreter` evaluates predicates without `Reflection.Emit` and enforces a strict `SafeAllowedTypes` allowlist, preventing arbitrary method invocation (`Activator.CreateInstance`, `Process.Start`, reflection, or I/O) inside untrusted expression trees.

---

## 3. Per-Transition Contracts

| Stage Transition | Input Type | Responsible Component | Observable Mutation / Effect | Output Type |
|---|---|---|---|---|
| `1 -> 2` Construction Guard | Domain values, `Expression<Func<T, bool>>` | `Specification<T>`, `Spec`, `QuerySpec<T>` | Validates non-null arguments, bounds (`lower <= upper`, `page >= 1`), and builds immutable `Lazy` AST / `ImmutableArray`. | `Specification<T>`, `QuerySpec<T>` |
| `2 -> 3` Algebraic Composition | `Specification<T>`, `QuerySpec<T>` | `ExpressionComposer`, `ParameterReplacer`, `OrderClause<T, TKey>` | Rebinds lambda parameters without `Expression.Invoke`, folds boolean identities, enforces `MaxDepth = 64`. | `CompositeSpecification<T>`, `QuerySpec<T, TResult>` |
| `3 -> 4` Compile-Time Tooling | Annotated C# syntax (`[Spec]`, `[SpecColumnResolver]`) | `Specification.Analyzers` (`SPEC001`–`SPEC013`), `Specification.Generators` (`SPEC100`) | Emits compile-time diagnostics/CodeFixes and generates zero-reflection `IColumnNameResolver` + `OrderBy*` expressions. | `.g.cs` source + compiler diagnostics |
| `4 -> 5` Boundary Translation | `QuerySpec<T>`, `QuerySpec<T, TResult>` | `ExpressionInterpreter`, `QuerySpecLinqExtensions`, `QuerySpecTranslator<T>`, `MongoSpecificationEvaluator` | Evaluates AST in memory, chains `IQueryable` clauses, builds parameterized `QueryModel` AST (cached in `QueryPlanCache`), or compiles Mongo `FilterDefinition`/`SortDefinition`. | `bool`, `IQueryable<T>`, `QueryModel`, `SqlQuery` |
| `5 -> 6` Consumer Execution | `SqlQuery`, `IQueryable<T>`, `IReadRepository<T>` | `ISqlDialect`, `SqlConnectionExtensions`, `QuerySpecDapperExtensions`, `SpecificationDapperExtensions`, `EfReadRepository<TDbContext, TEntity>`, `MongoReadRepository<TDocument>`, `ReadRepositoryResultExtensions` | Executes parameterized SQL/EF/Mongo queries with cooperative `CancellationToken`, maps rows without reflection (AOT path), or wraps results into `Result<T>`. | `IReadOnlyList<T>`, `T?`, `int`, `bool`, `Result<T>` |

---

## 4. Runtime Sequence & State Diagrams

```mermaid
sequenceDiagram
    participant App as "Application Handler"
    participant Spec as "Specification<T>"
    participant Trans as "QuerySpecTranslator<T>"
    participant Cache as "QueryPlanCache"
    participant Dialect as "ISqlDialect"
    participant Db as "DbConnection / IReadRepository<T>"

    App->>Spec: "ToQuerySpec().OrderBy(...).Page(1, 20)"
    App->>Trans: "Translate(querySpec)"
    Trans->>Cache: "TryGetPlan(criteria, table, resolver)"
    alt "Cache Hit"
        Cache-->>Trans: "Cached QueryModel AST"
        Trans->>Trans: "Re-extract fresh SqlParameter values"
    else "Cache Miss"
        Trans->>Trans: "TranslateExpression -> SqlPredicateNode AST"
        Trans->>Cache: "SetPlan(criteria, table, resolver, baseModel)"
    end
    Trans-->>App: "QueryModel"
    App->>Dialect: "Render(queryModel)"
    Dialect-->>App: "SqlQuery (Parameterized SQL + Parameters)"
    App->>Db: "QueryAsync(spec, translator, dialect, map)"
    Db-->>App: "IReadOnlyList<T> or Result<T>"
```

```mermaid
stateDiagram-v2
    [*] --> Constructed: "new Specification<T>() / Spec.For()"
    Constructed --> ExpressionBuilt: "ToExpression() lazily invokes BuildExpression()"
    ExpressionBuilt --> Composed: "And / Or / Not / Spec.All / Spec.Any"
    Composed --> InterpretedAot: "IsSatisfiedBy(candidate) when !IsDynamicCodeCompiled"
    Composed --> CompiledJit: "ToCompiledPredicate() via ExpressionCompilationCache"
    ExpressionBuilt --> QueryDescriptor: "ToQuerySpec() -> QuerySpec<T>"
    QueryDescriptor --> TranslatedSql: "QuerySpecTranslator<T>.Translate()"
    QueryDescriptor --> LinqPipeline: "QuerySpecLinqExtensions.Apply()"
    QueryDescriptor --> MongoPipeline: "MongoSpecificationEvaluator.Find()"
    TranslatedSql --> RenderedQuery: "ISqlDialect.Render(QueryModel)"
    RenderedQuery --> [*]
    LinqPipeline --> [*]
    MongoPipeline --> [*]
    InterpretedAot --> [*]
    CompiledJit --> [*]
```
