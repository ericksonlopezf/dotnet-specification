# EricksonLopez.Specification — Enterprise Cookbook

Practical, production-grade recipes grounded exclusively in the verified public API surface (`docs/showcase/api-inventory.md`), covering Domain-Driven Design (DDD), Entity Framework Core, Dapper, Native AOT ADO.NET, Source Generation, MongoDB, and `EricksonLopez.Result`.

---

## Recipe 1: Define a Reusable Sealed Domain Specification

### Problem
Business rules (such as active-customer eligibility or credit thresholds) are frequently duplicated across services, EF Core queries, and validation checks, making them impossible to unit-test in isolation without database mocks.

### Solution
Encapsulate each rule in a `sealed` subclass of `Specification<T>` inside the Domain layer, implementing `BuildExpression()` with pure predicate logic and zero ORM dependencies.

### Complete Code
```csharp
using System;
using System.Linq.Expressions;
using EricksonLopez.Specification;

namespace Enterprise.Domain.Customers;

public sealed record Customer(Guid Id, string Name, bool IsActive, decimal TotalPurchases, DateTime? DeletedAt);

public sealed class ActivePremiumCustomerSpec : Specification<Customer>
{
    private readonly decimal _minimumPurchases;

    public ActivePremiumCustomerSpec(decimal minimumPurchases = 1_000m)
    {
        _minimumPurchases = minimumPurchases;
    }

    protected override Expression<Func<Customer, bool>> BuildExpression()
        => c => c.IsActive && c.TotalPurchases >= _minimumPurchases && c.DeletedAt == null;
}

public static class QuickCheck
{
    public static bool Evaluate(Customer candidate)
    {
        var spec = new ActivePremiumCustomerSpec(minimumPurchases: 500m);
        return spec.IsSatisfiedBy(candidate);
    }
}
```

### Explanation
`Specification<T>` lazily builds and caches `BuildExpression()` via a thread-safe `Lazy<Expression<Func<T, bool>>>`. Calling `IsSatisfiedBy(candidate)` validates that reference candidates are non-null, evaluates via the cached compiled delegate on JIT runtimes, or falls back transparently to `ExpressionInterpreter` under Native AOT.

### Best Practices
- Always declare concrete specifications `sealed` (`SPEC001`) and capture constructor parameters in `private readonly` fields (`SPEC002`) so instances remain immutable and safely shareable as DI Singletons.

### Common Pitfalls
- Injecting `DbContext` or repository interfaces into a specification constructor (`SPEC008`) breaks in-memory evaluation and violates Clean Architecture dependency rules.

---

## Recipe 2: Compose Domain Specifications Without `Expression.Invoke`

### Problem
Combining dynamic predicates with `Expression.Invoke` causes runtime translation failures in Entity Framework Core, LINQ providers, and SQL translators.

### Solution
Use `Specification<T>` composition methods (`And`, `Or`, `Not`) or C# operators (`&`, `|`, `!`, `&&`, `||`), which rewrite lambda parameters in a single pass via `ParameterReplacer`.

### Complete Code
```csharp
using System;
using System.Linq;
using EricksonLopez.Specification;

namespace Enterprise.Application.Customers;

public sealed record Customer(bool IsActive, decimal TotalPurchases, DateTime? DeletedAt);

public static class CompositionDemo
{
    public static bool EvaluateRules(Customer candidate, IQueryable<Customer> queryable)
    {
        var active = Spec.For<Customer>(c => c.IsActive);
        var premium = Spec.For<Customer>(c => c.TotalPurchases >= 1_000m);
        var notDeleted = Spec.For<Customer>(c => c.DeletedAt == null);

        Specification<Customer> eligible = active.And(premium).And(notDeleted);
        Specification<Customer> promoOrActive = active | premium;
        Specification<Customer> inactive = !active;

        bool inMemory = eligible.IsSatisfiedBy(candidate) && !inactive.IsSatisfiedBy(candidate);
        int dbCount = queryable.Count(promoOrActive.ToExpression());
        return inMemory && dbCount >= 0;
    }
}
```

### Explanation
`And`, `Or`, and `Not` produce `CompositeSpecification<T>` / `NegatedSpecification<T>` nodes that enforce `ExpressionComposer.MaxDepth = 64` and rewrite parameters onto a shared `ParameterExpression`, yielding clean provider-translatable expression trees.

### Best Practices
- Always parenthesize mixed `&` and `|` expressions (e.g., `active & (vip | highCredit)`) because `&` binds tighter than `|` (`SPEC013`).
- Never use a `Specification<T>` directly in `if (spec)` (`SPEC012`); always call `spec.IsSatisfiedBy(entity)`.

### Common Pitfalls
- Chaining more than 64 sequential `.And(...)` calls in a loop triggers `InvalidOperationException`; use `Spec.All(...)` or `Spec.Any(...)` for dynamic collections instead.

---

## Recipe 3: Bulk Dynamic Composition with `Spec.All` and `Spec.Any`

### Problem
Building variable-length filter pipelines with sequential `.And()` or `.Or()` chains produces unbalanced linear AST trees that risk exceeding depth ceilings.

### Solution
Use `Spec.All` and `Spec.Any` (accepting `params Specification<T>[]` or `IEnumerable<Specification<T>>`), which construct balanced $O(\log_2 N)$ binary expression trees via `ExpressionComposer.AndAll` / `OrAny`.

### Complete Code
```csharp
using System.Collections.Generic;
using EricksonLopez.Specification;

namespace Enterprise.Application.Filtering;

public sealed record Customer(bool IsActive, string CountryCode, decimal CreditLimit);

public static class DynamicRuleBuilder
{
    public static Specification<Customer> BuildFilter(bool requireActive, string? country, decimal? minCredit)
    {
        var rules = new List<Specification<Customer>>();

        if (requireActive)
        {
            rules.Add(Spec.For<Customer>(c => c.IsActive));
        }

        if (!string.IsNullOrWhiteSpace(country))
        {
            rules.Add(Spec.For<Customer>(c => c.CountryCode == country));
        }

        if (minCredit.HasValue)
        {
            decimal limit = minCredit.Value;
            rules.Add(Spec.For<Customer>(c => c.CreditLimit >= limit));
        }

        return Spec.All(rules);
    }
}
```

### Explanation
`Spec.All` returns `Spec.True<T>()` when empty and the single element directly when length is `1`; for multiple rules, `ExpressionComposer.AndAll` deduplicates adjacent identical expressions and builds a balanced tree. `Spec.Any` mirrors this behavior using `Spec.False<T>()` as the empty identity.

### Best Practices
- Prefer `Spec.All(IEnumerable<Specification<T>>)` over manual `Aggregate((a, b) => a.And(b))` loops whenever filter count varies at runtime.

### Common Pitfalls
- Passing a collection containing a `null` element throws `ArgumentException` synchronously at construction.

---

## Recipe 4: Multi-Column Search, Inclusive Ranges, and Full-Text Filtering

### Problem
Searching across optional nullable strings and validating inclusive range bounds frequently suffer from `NullReferenceException` in memory or inverted-bound bugs (`lower > upper`).

### Solution
Use `Spec.Search`, `Spec.Between` (for both non-nullable and nullable struct properties), and `Spec.FullText` / `Spec.MatchesFullText`.

### Complete Code
```csharp
using System;
using EricksonLopez.Specification;

namespace Enterprise.Domain.Catalog;

public sealed record Product(string Name, string? Description, decimal Price, decimal? DiscountRate, DateTime CreatedAt);

public static class ProductFilters
{
    public static Specification<Product> BuildCatalogFilter(string phrase, decimal minPrice, decimal maxPrice)
    {
        var keyword = Spec.Search<Product>(phrase, p => p.Name, p => p.Description);
        var priceRange = Spec.Between<Product, decimal>(p => p.Price, minPrice, maxPrice);
        var discountRange = Spec.Between<Product, decimal>(p => p.DiscountRate, 0.05m, 0.30m);
        var fullText = Spec.FullText<Product>(p => p.Description, phrase);

        return Spec.All(keyword, priceRange, discountRange, fullText);
    }
}
```

### Explanation
`Spec.Search` guards each string property with `prop != null && prop.Contains(phrase)` combined with logical OR. `Spec.Between` validates `lower <= upper` eagerly at construction (throwing `ArgumentException` on inverted bounds) and guards nullable structs with `prop != null`. `Spec.FullText` emits `FullTextExtensions.MatchesFullText` (`OrdinalIgnoreCase` in memory, `LIKE`/native full-text in SQL dialects and EF Core).

### Best Practices
- Use `Spec.Between` for nullable struct properties (`decimal?`, `DateTime?`) to guarantee SQL-consistent null rejection.

### Common Pitfalls
- Passing `lower > upper` to `Spec.Between` throws `ArgumentException` immediately; normalize user-supplied filter bounds before constructing the specification.

---

## Recipe 5: Build Immutable Application Query Descriptors with `QuerySpec<T>`

### Problem
Coupling sorting, pagination, diagnostic tags, and DTO projection into domain `Specification<T>` classes pollutes domain logic with application-layer transport concerns.

### Solution
Keep domain predicates inside `Specification<T>` and compose filtering, ordering (`OrderBy`, `ThenBy`, `ResetOrderBy`, `ClearOrdering`), pagination (`Page`, `Skip`, `Take`), deduplication (`Distinct`), and projection (`QuerySpec<T, TResult>.Select`) in immutable `QuerySpec` records.

### Complete Code
```csharp
using System;
using EricksonLopez.Specification;

namespace Enterprise.Application.Queries;

public sealed record Customer(Guid Id, string Name, bool IsActive, decimal TotalPurchases);
public sealed record CustomerSummaryDto(Guid Id, string Name, decimal TotalPurchases);

public static class CustomerQueryFactory
{
    public static QuerySpec<Customer, CustomerSummaryDto> BuildTopActiveQuery(int page, int pageSize)
    {
        var activeSpec = Spec.For<Customer>(c => c.IsActive);

        return QuerySpec<Customer, CustomerSummaryDto>.Empty
            .Where(activeSpec)
            .Where(c => c.TotalPurchases > 100m)
            .OrderBy(c => c.Name)
            .ResetOrderByDescending(c => c.TotalPurchases)
            .ThenBy(c => c.Name)
            .Page(page, pageSize)
            .Distinct()
            .TagWith("Handler:GetTopActiveCustomers")
            .Select(c => new CustomerSummaryDto(c.Id, c.Name, c.TotalPurchases));
    }
}
```

### Explanation
`QuerySpec<T>` and `QuerySpec<T, TResult>` are `sealed record` types backed by `ImmutableArray<T>`. `OrderBy`/`ThenBy` append `OrderClause<T, TKey>` without value-type boxing, while `ResetOrderBy` / `ResetOrderByDescending` / `ClearOrdering` replace or clear prior ordering clauses cleanly.

### Best Practices
- Always attach `.TagWith("Handler:...")` and bounded `.Page(...)` / `.Take(...)` (`SPEC004`) on query descriptors exposed to API endpoints.

### Common Pitfalls
- Calling `.Page(0, 20)` throws `ArgumentOutOfRangeException` because `Page` is strictly 1-based.

---

## Recipe 6: Deterministic Keyset / Cursor Pagination (`SeekAfter` & `SeekBefore`)

### Problem
Offset pagination (`OFFSET 100000`) forces relational and document engines to scan and discard large index prefixes, degrading latency linearly with page depth.

### Solution
Use `SeekAfter` and `SeekBefore` (or `WithCursor`) on a deterministic, indexed sort key to execute $O(1)$ keyset seek queries across LINQ, SQL dialects, and MongoDB.

### Complete Code
```csharp
using System;
using EricksonLopez.Specification;

namespace Enterprise.Application.Orders;

public sealed record Order(long Id, string Status, DateTime CreatedAt);

public static class OrderKeysetQueries
{
    public static QuerySpec<Order> NextPage(long lastSeenId, int pageSize)
        => QuerySpec<Order>.Empty
            .Where(o => o.Status == "Completed")
            .OrderByDescending(o => o.Id)
            .SeekAfter(o => o.Id, cursorValue: lastSeenId, take: pageSize);

    public static QuerySpec<Order> PreviousPage(long firstSeenId, int pageSize)
        => QuerySpec<Order>.Empty
            .Where(o => o.Status == "Completed")
            .OrderBy(o => o.Id)
            .SeekBefore(o => o.Id, cursorValue: firstSeenId, take: pageSize);
}
```

### Explanation
`SeekAfter` and `SeekBefore` create a `CursorClause<T>`, set `TakeCount`, and clear any prior `SkipCount`. When `SeekBefore` pairs with an ascending `OrderBy` on the same key, `QuerySpecLinqExtensions`, `QuerySpecTranslator<T>`, and `MongoSpecificationEvaluator` flip the leading sort to descending to fetch the immediately preceding window deterministically.

### Best Practices
- Pair keyset cursors with unique or tie-broken monotonic keys (`Id` or `(CreatedAt, Id)`).

### Common Pitfalls
- Passing a non-`IComparable` key selector throws `NotSupportedException` at LINQ/Mongo translation time; passing `take < 1` throws `ArgumentOutOfRangeException`.

---

## Recipe 7: Entity Framework Core Integration (`UseSpecification`, `EfReadRepository`, & DI)

### Problem
Application services need clean `IReadRepository<T>` dependency injection, full-text SQL `LIKE` translation, and `AsNoTracking()` read queries without leaking `DbContext` into Application handlers.

### Solution
Configure `UseSpecification()` on `DbContextOptionsBuilder`, register repositories via `AddSpecificationEntityFramework<TDbContext>()` or `AddEfReadRepository<TDbContext, TEntity>()`, and query through `IReadRepository<T>` or `QuerySpecEfCoreExtensions.Apply`.

### Complete Code
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Specification;
using EricksonLopez.Specification.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Enterprise.Infrastructure.EfCore;

public sealed class Customer
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
}

public static class EfSetup
{
    public static ServiceProvider Configure(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite(connectionString).UseSpecification());

        services.AddSpecificationEntityFramework<AppDbContext>();
        services.AddEfReadRepository<AppDbContext, Customer>();
        return services.BuildServiceProvider();
    }

    public static async Task<IReadOnlyList<Customer>> QueryAsync(
        IReadRepository<Customer> repository,
        AppDbContext dbContext,
        CancellationToken ct)
    {
        var spec = Spec.FullText<Customer>(c => c.Name, "Alice")
            .ToQuerySpec()
            .Take(20);

        IReadOnlyList<Customer> viaRepo = await repository.ListAsync(spec, ct);
        List<Customer> viaExtension = await dbContext.Customers
            .Apply(spec, asSplitQuery: false, ignoreAutoIncludes: true)
            .ToListAsync(ct);

        return viaRepo.Count > 0 ? viaRepo : viaExtension;
    }
}
```

### Explanation
`EfReadRepository<TDbContext, TEntity>` executes all reads with `AsNoTracking()`, strips pagination/ordering automatically in `CountAsync`/`AnyAsync`, and implements AOT-safe primary-key lookup in `GetByIdAsync`. `UseSpecification()` registers the EF Core relational translator for `Spec.FullText`.

### Best Practices
- Use `AddEfReadRepository<TDbContext, TEntity>()` in multi-`DbContext` applications so each repository resolves its exact owning context.

### Common Pitfalls
- Calling `GetByIdAsync` on entities with composite or shadow primary keys throws `NotSupportedException`; use `FirstOrDefaultAsync(QuerySpec<T>)` for composite keys.

---

## Recipe 8: Multi-Dialect SQL Translation & Dapper Execution

### Problem
Micro-ORM workloads using Dapper require parameterized SQL tailored to each database engine (`PostgreSQL`, `SQL Server`, `MySQL`, `MariaDB`, `SQLite`, `Oracle`) without hand-written SQL string concatenation.

### Solution
Translate `QuerySpec<T>` into a provider-agnostic `QueryModel` via `QuerySpecTranslator<T>`, render dialect-specific parameterized SQL via `ISqlDialect`, and execute over `IDbConnection` using `QuerySpecDapperExtensions`.

### Complete Code
```csharp
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Specification;
using EricksonLopez.Specification.Dapper;
using EricksonLopez.Specification.Oracle;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Sql;

namespace Enterprise.Infrastructure.Dapper;

public sealed record Customer(long Id, string Name, bool IsActive);

public static class DapperQueryRunner
{
    public static async Task<(IEnumerable<Customer> Rows, int Total)> ExecutePostgresAsync(
        IDbConnection connection,
        CancellationToken ct)
    {
        var translator = new QuerySpecTranslator<Customer>(
            tableName: "customers",
            columnNameResolver: SnakeCaseColumnNameResolver.Default,
            schemaName: "sales");

        var spec = QuerySpec<Customer>.Empty
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .Page(1, 25);

        IEnumerable<Customer> rows = await connection.QueryAsync(spec, translator, PostgreSqlDialect.Default, cancellationToken: ct);
        int total = await connection.CountAsync(spec, translator, PostgreSqlDialect.Default, cancellationToken: ct);

        SqlQuery oraclePreview = OracleDialect.Uppercase.Render(translator.Translate(spec));
        _ = oraclePreview.Sql;

        return (rows, total);
    }
}
```

### Explanation
`QuerySpecTranslator<T>` caches structural filter ASTs in `QueryPlanCache` (bounded LRU, default 512) while re-extracting fresh `SqlParameter` values per invocation. Dialects handle quoting, parameter prefixes (`@` vs `:`), pagination syntax, `ESCAPE` wildcards, and Oracle's >1,000-item `IN`-list chunking (`ORA-01795`).

### Best Practices
- Reuse `QuerySpecTranslator<T>` instances per entity/table and pass `schemaName` explicitly rather than embedding unvalidated strings.

### Common Pitfalls
- Passing unsupported `.NET` methods (such as `string.IsNullOrEmpty`) throws `NotSupportedException`; write `c.Name == null || c.Name == string.Empty` instead.

---

## Recipe 9: Native AOT Execution with `SqlConnectionExtensions` & `[SpecColumnResolver]`

### Problem
Standard Dapper reflection materialization and runtime property-info column discovery emit dynamic code or require reflection metadata incompatible with `<PublishAot>true</PublishAot>`.

### Solution
Combine `[SpecColumnResolver]` (from `EricksonLopez.Specification.Generators`) with `SqlConnectionExtensions` (`QueryAsync`, `QueryFirstOrDefaultAsync`, `CountAsync`, `AnyAsync`) and explicit `DbDataReader` delegates for 100% reflection-free Native AOT SQL execution.

### Complete Code
```csharp
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Specification;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Sql;

namespace Enterprise.Infrastructure.Aot;

public sealed record Customer(Guid Id, string Name, bool IsActive);

[SpecColumnResolver(typeof(Customer), Convention = NamingConvention.SnakeCase)]
public sealed partial class CustomerColumnResolver;

[Spec(typeof(Customer))]
public sealed partial class ActiveCustomerOrderSpec : Specification<Customer>
{
    protected override System.Linq.Expressions.Expression<Func<Customer, bool>> BuildExpression()
        => c => c.IsActive;
}

public static class AotSqlExecutor
{
    public static Task<IReadOnlyList<Customer>> GetActiveCustomersAsync(
        DbConnection connection,
        CancellationToken ct)
    {
        var spec = new ActiveCustomerOrderSpec()
            .ToQuerySpec()
            .OrderBy(ActiveCustomerOrderSpec.OrderByName)
            .Take(50);

        var translator = new QuerySpecTranslator<Customer>("customers", CustomerColumnResolver.Instance);

        return connection.QueryAsync(
            spec,
            translator,
            PostgreSqlDialect.Default,
            static reader => new Customer(
                reader.GetGuid(reader.GetOrdinal("id")),
                reader.GetString(reader.GetOrdinal("name")),
                reader.GetBoolean(reader.GetOrdinal("is_active"))),
            cancellationToken: ct);
    }
}
```

### Explanation
`SpecificationGenerator` emits `CustomerColumnResolver.Instance` (implementing `IColumnNameResolver` via a compile-time `switch`) and `ActiveCustomerOrderSpec.OrderByName` at build time. `SqlConnectionExtensions` creates `DbParameter` bindings directly on `DbCommand` and materializes rows using the caller-provided static lambda.

### Best Practices
- Use `static` reader lambdas in `SqlConnectionExtensions.QueryAsync` to avoid per-call delegate closure allocations.

### Common Pitfalls
- Forgetting `partial` on classes decorated with `[Spec]` or `[SpecColumnResolver]` triggers compile-time error `SPEC100`.

---

## Recipe 10: Transactional Dapper Queries via Canonical `IUnitOfWork`

### Problem
Queries executed inside a multi-statement database transaction must enlist in the active `IDbTransaction` without duplicating connection/transaction plumbing.

### Solution
Use `SpecificationDapperExtensions` over `EricksonLopez.DapperExtensions.UnitOfWork.IUnitOfWork`.

### Complete Code
```csharp
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.DapperExtensions.UnitOfWork;
using EricksonLopez.Specification;
using EricksonLopez.Specification.DapperExtensions;
using EricksonLopez.Specification.Sql;
using EricksonLopez.Specification.Sqlite;

namespace Enterprise.Infrastructure.Transactions;

public sealed record Customer(long Id, string Name, bool IsActive);

public static class TransactionalReader
{
    public static async Task<IReadOnlyList<Customer>> ReadInsideTransactionAsync(
        IDbConnection connection,
        CancellationToken ct)
    {
        await using IUnitOfWork unitOfWork = await connection.BeginUnitOfWorkAsync(cancellationToken: ct);
        var translator = new QuerySpecTranslator<Customer>("customers");
        var spec = QuerySpec<Customer>.Empty.Where(c => c.IsActive).OrderBy(c => c.Name).Take(20);

        var rows = (await unitOfWork.QueryAsync(spec, translator, SqliteDialect.Default, cancellationToken: ct)).AsList();
        await unitOfWork.CommitAsync(ct);
        return rows;
    }
}
```

### Explanation
`SpecificationDapperExtensions` validates that `unitOfWork.Transaction` and `unitOfWork.Transaction.Connection` are active, then delegates parameterized command execution to `QuerySpecDapperExtensions` bound to that transaction.

### Best Practices
- Always dispose `IUnitOfWork` via `await using` so uncommitted scopes roll back deterministically on failure.

### Common Pitfalls
- Invoking `SpecificationDapperExtensions` on a disposed or uncommitted-less `IUnitOfWork` with a `null` `Transaction` throws `InvalidOperationException`.

---

## Recipe 11: Functional Railway-Oriented Queries with `ReadRepositoryResultExtensions`

### Problem
Throwing exceptions for expected query outcomes (such as missing entities or uniqueness violations) obscures business control flow and risks leaking database error details.

### Solution
Use `ReadRepositoryResultExtensions` (`EricksonLopez.Specification.Result`) to map repository outcomes into explicit `Result<T>` values backed by `EricksonLopez.Result`.

### Complete Code
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Result;
using EricksonLopez.Specification;
using EricksonLopez.Specification.Result;

namespace Enterprise.Application.Handlers;

public sealed class Customer
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public bool IsActive { get; init; }
}

public sealed class GetCustomerHandler(IReadRepository<Customer> repository)
{
    public async Task<Result<Customer>> GetUniqueActiveAsync(string name, CancellationToken ct)
    {
        var spec = QuerySpec<Customer>.Empty
            .Where(c => c.IsActive && c.Name == name);

        return await repository.SingleOrDefaultResultAsync(spec, ct);
    }

    public Task<Result<int>> CountActiveAsync(CancellationToken ct)
        => repository.CountResultAsync(QuerySpec<Customer>.Empty.Where(c => c.IsActive), ct);

    public Task<Result<bool>> AnyActiveAsync(CancellationToken ct)
        => repository.AnyResultAsync(QuerySpec<Customer>.Empty.Where(c => c.IsActive), ct);
}
```

### Explanation
`SingleOrDefaultResultAsync` probes at most 2 rows and deterministically maps 0 matches to `Error.NotFound`, 1 match to `Result.Success`, and >1 matches to `Error.Conflict("Database.MultipleMatches", ...)`. Unexpected infrastructure errors map to a sanitized `Error.Failure("Database.Error", ...)`, while `OperationCanceledException` and argument faults propagate directly.

### Best Practices
- Use `ListResultAsync<T, TResult>` for projected read models and `CountResultAsync` / `AnyResultAsync` for non-throwing aggregate queries.

### Common Pitfalls
- Swallowing `OperationCanceledException` in outer handlers defeats cooperative cancellation; let cancellation propagate to the hosting framework.

---

## Recipe 12: MongoDB Integration & Custom Extensibility Seams

### Problem
Teams running polyglot persistence (MongoDB alongside relational SQL) or legacy database column schemas need to reuse identical domain `Specification<T>` and `QuerySpec<T>` rules.

### Solution
Use `MongoSpecificationEvaluator` / `MongoReadRepository<TDocument>` for MongoDB, and implement `IColumnNameResolver` or subclass `SqlDialectBase` for custom legacy SQL backends.

### Complete Code
```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Specification;
using EricksonLopez.Specification.MongoDB;
using EricksonLopez.Specification.Sql;
using MongoDB.Driver;

namespace Enterprise.Infrastructure.Polyglot;

public sealed class CustomerDoc
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public int TotalPurchases { get; set; }
}

public sealed class LegacyPrefixColumnResolver : IColumnNameResolver
{
    public string Resolve(string propertyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);
        return "COL_" + propertyName.ToUpperInvariant();
    }
}

public static class MongoQueryDemo
{
    public static Task<IReadOnlyList<CustomerDoc>> ListActiveAsync(
        IMongoCollection<CustomerDoc> collection,
        CancellationToken ct)
    {
        IReadRepository<CustomerDoc> repo = new MongoReadRepository<CustomerDoc>(collection);
        var spec = QuerySpec<CustomerDoc>.Empty
            .Where(c => c.IsActive && c.TotalPurchases >= 10)
            .OrderByDescending(c => c.TotalPurchases)
            .Page(1, 20);

        return repo.ListAsync(spec, ct);
    }
}
```

### Explanation
`MongoSpecificationEvaluator.GetFilter` and `GetSort` translate criteria, `Spec.FullText`, keyset cursors, and ordering (including `SeekBefore` flip) into native `FilterDefinition<TDocument>` and `SortDefinition<TDocument>` instances. `MongoReadRepository<TDocument>` implements the full `IReadRepository<TDocument>` contract plus `LongCountAsync`.

### Best Practices
- Subclass `SqlDialectBase` rather than implementing `ISqlDialect` from scratch so `NUL` character rejection, schema-qualified quoting, and `LIKE` wildcard escaping are inherited automatically.

### Common Pitfalls
- Passing `.Distinct()` on unprojected `MongoReadRepository.ListAsync` or `CountDocumentsAsync` throws `NotSupportedException` because MongoDB `Find` pipelines do not support unprojected `DISTINCT`.

---

## Recipe 13: OpenTelemetry Metrics & Distributed Tracing

### Problem
Production services require visibility into specification evaluation volume, JIT compilation cache hit rates, and SQL translation latency histograms without custom instrumentation code.

### Solution
Subscribe to the `EricksonLopez.Specification` `Meter` and `ActivitySource` exposed via `SpecificationDiagnostics`.

### Complete Code
```csharp
using System.Diagnostics;
using EricksonLopez.Specification.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Metrics;

namespace Enterprise.Observability;

public static class TelemetrySetup
{
    public static MeterProvider ConfigureMetrics()
    {
        return Sdk.CreateMeterProviderBuilder()
            .AddMeter(SpecificationDiagnostics.MeterName)
            .Build();
    }

    public static Activity? StartEvaluationTrace(string operationName)
        => SpecificationDiagnostics.ActivitySource.StartActivity(operationName);
}
```

### Explanation
`SpecificationDiagnostics` emits `specification.created`, `specification.evaluated`, `specification.composed`, `specification.compiled`, `specification.expression.cache.hits`, `specification.expression.cache.misses`, `specification.sql.translations`, and `specification.sql.translation.duration` (`ms`), guarded by `.Enabled` checks to avoid overhead when no listener is attached.

### Best Practices
- Monitor `specification.expression.cache.misses` vs `hits` in JIT services to tune dynamic predicate reuse and prevent cache thrashing.

### Common Pitfalls
- Subscribing to an outdated meter name instead of `SpecificationDiagnostics.MeterName` (`"EricksonLopez.Specification"`) produces empty telemetry dashboards.
