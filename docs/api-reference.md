# API Reference — EricksonLopez.Specification

Microsoft Learn-style reference for the public API surface of **EricksonLopez.Specification** (`v3.0.0`, `.NET 10`). Every entry is derived directly from `docs/showcase/api-inventory.md` and `src/` XML documentation.

---

## `EricksonLopez.Specification.Specification<T>`

### 1. Signature
```csharp
public abstract class Specification<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>
    : IExpressionSpecification<T>
{
    protected Specification();
    protected abstract Expression<Func<T, bool>> BuildExpression();
    public Expression<Func<T, bool>> ToExpression();
    public bool IsSatisfiedBy(T candidate);
    public string ToDebugString();
    [RequiresDynamicCode("...")] [RequiresUnreferencedCode("...")]
    public Func<T, bool> ToCompiledPredicate();
    public Specification<T> And(Specification<T> other);
    public Specification<T> Or(Specification<T> other);
    public virtual Specification<T> Not();
    public QuerySpec<T> ToQuerySpec();
    public QuerySpec<T> ToQuerySpec(QuerySpec<T> querySpec);
    public static implicit operator QuerySpec<T>(Specification<T> specification);
    public static Specification<T> operator &(Specification<T> left, Specification<T> right);
    public static Specification<T> BitwiseAnd(Specification<T> left, Specification<T> right);
    public static Specification<T> operator |(Specification<T> left, Specification<T> right);
    public static Specification<T> BitwiseOr(Specification<T> left, Specification<T> right);
    public static Specification<T> operator !(Specification<T> specification);
    public static Specification<T> LogicalNot(Specification<T> specification);
    public static bool operator true(Specification<T> specification);
    public static bool operator false(Specification<T> specification);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `T` | `Type` | Candidate entity or value-object type evaluated by the specification. | Annotated with `DynamicallyAccessedMembers` for Native AOT property/field preservation. | Required |
| `candidate` | `T` | Candidate instance passed to `IsSatisfiedBy(T)`. | Must not be `null` for reference types (`ArgumentNullException`). | Required |
| `other` / `left` / `right` | `Specification<T>` | Specification operands for composition (`And`, `Or`, `&`, `\|`, `Not`, `!`). | Non-null operands; composed nesting depth <= `ExpressionComposer.MaxDepth` (`64`). | Required |
| `querySpec` | `QuerySpec<T>` | Existing query specification to extend in `ToQuerySpec(QuerySpec<T>)`. | Non-null `QuerySpec<T>` instance. | Required |

### 3. Returns
`IsSatisfiedBy` returns `bool`. `ToExpression` returns a cached `Expression<Func<T, bool>>`. `ToCompiledPredicate` returns a cached `Func<T, bool>`. `And`/`Or`/`Not` and operators return immutable composite/negated `Specification<T>` instances. `ToQuerySpec` returns an immutable `QuerySpec<T>`.

### 4. Exceptions & Failure Contracts
- `ArgumentNullException`: Thrown when `candidate` (reference type), `other`, `left`, `right`, `specification`, or `querySpec` is `null`.
- `InvalidOperationException`: Thrown if composition depth exceeds `ExpressionComposer.MaxDepth` (`64`), or if `ExpressionInterpreter` encounters a non-allowlisted type or depth `> 512`.

### 5. Remarks
Thread-safe and immutable by design (`SPEC001` requires concrete subclasses to be `sealed`; `SPEC002` forbids mutable state). On Native AOT (`!RuntimeFeature.IsDynamicCodeCompiled`), `IsSatisfiedBy` transparently dispatches to `ExpressionInterpreter.EvaluateCore` without dynamic IL emission.

### 6. Basic Example
```csharp
using System;
using System.Linq.Expressions;
using EricksonLopez.Specification;

bool ok = new ActiveCustomerSpec().IsSatisfiedBy(new Customer(true, 1_000m));

public sealed record Customer(bool IsActive, decimal CreditLimit);

public sealed class ActiveCustomerSpec : Specification<Customer>
{
    protected override Expression<Func<Customer, bool>> BuildExpression()
        => c => c.IsActive;
}
```

### 7. Advanced Example
```csharp
using System;
using EricksonLopez.Specification;

var active = Spec.For<Customer>(c => c.IsActive);
var highCredit = Spec.For<Customer>(c => c.CreditLimit >= 5_000m);
var verified = Spec.For<Customer>(c => c.IsVerified);

Specification<Customer> rule = (active & (highCredit | verified));
QuerySpec<Customer> query = rule.ToQuerySpec(QuerySpec<Customer>.Empty.Take(50));

public sealed record Customer(bool IsActive, decimal CreditLimit, bool IsVerified);
```

### 8. Best Practices
- Register stateless or constructor-parameterized `Specification<T>` instances as `Singleton` services in DI.
- Always parenthesize mixed `&` and `|` compositions (`SPEC013`).

### 9. Performance Profile
`BuildExpression()` runs once lazily via `Lazy<T>`. On JIT, `IsSatisfiedBy` hits a lock-free `Volatile.Read` cached delegate (`~0 B` per call). On Native AOT, `ExpressionInterpreter` walks the AST without `Reflection.Emit`.

### 10. Common Errors
- Using `if (spec)` directly instead of `if (spec.IsSatisfiedBy(entity))` triggers `SPEC012` because `operator true`/`false` return `false`.

### 11. When to Use
Use for all reusable Domain-layer business predicates that must work across in-memory validation, EF Core, Dapper SQL, and MongoDB.

### 12. When NOT to Use
Do not subclass `Specification<T>` to store pagination, sorting, or projections; use `QuerySpec<T>` / `QuerySpec<T, TResult>` instead.

---

## `EricksonLopez.Specification.Spec`

### 1. Signature
```csharp
public static class Spec
{
    public static Specification<T> For<T>(Expression<Func<T, bool>> predicate);
    public static Specification<T> True<T>();
    public static Specification<T> False<T>();
    public static Specification<T> All<T>(params Specification<T>[] specifications);
    public static Specification<T> All<T>(IEnumerable<Specification<T>> specifications);
    public static Specification<T> Any<T>(params Specification<T>[] specifications);
    public static Specification<T> Any<T>(IEnumerable<Specification<T>> specifications);
    public static Specification<T> Between<T, TProperty>(Expression<Func<T, TProperty>> propertySelector, TProperty lower, TProperty upper) where TProperty : IComparable<TProperty>;
    public static Specification<T> Between<T, TProperty>(Expression<Func<T, TProperty?>> propertySelector, TProperty lower, TProperty upper) where TProperty : struct, IComparable<TProperty>;
    public static Specification<T> InRange<T, TProperty>(Expression<Func<T, TProperty>> propertySelector, TProperty lower, TProperty upper) where TProperty : IComparable<TProperty>;
    public static Specification<T> FullText<T>(Expression<Func<T, string?>> propertySelector, string searchPhrase);
    public static Specification<T> MatchesFullText<T>(Expression<Func<T, string?>> propertySelector, string searchPhrase);
    public static Specification<T> Search<T>(string searchPhrase, params Expression<Func<T, string?>>[] propertySelectors);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `predicate` | `Expression<Func<T, bool>>` | Boolean filter predicate expression. | Non-null lambda expression tree. | Required |
| `specifications` | `Specification<T>[]` / `IEnumerable<Specification<T>>` | Sequence of specifications composed via `Spec.All` / `Spec.Any`. | Non-null collection containing zero `null` elements. | Required |
| `propertySelector` | `Expression<Func<T, TProperty>>` / `Expression<Func<T, TProperty?>>` | Member selector expression for range/between predicates. | Non-null property/field member access expression. | Required |
| `lower` / `upper` | `TProperty` | Inclusive lower and upper comparison bounds. | `lower.CompareTo(upper) <= 0` when both bounds are provided. | Required |
| `searchPhrase` | `string` | Full-text search phrase (`Spec.Search`). | Non-null search string. | Required |
| `propertySelectors` | `Expression<Func<T, string?>>[]` | Target string property expressions searched by `Spec.Search`. | Non-empty array of non-null string member selectors. | Required |

### 3. Returns
Returns an immutable `Specification<T>` (`LambdaSpecification<T>`). `All` returns `True<T>()` when empty; `Any` returns `False<T>()` when empty.

### 4. Exceptions & Failure Contracts
- `ArgumentNullException`: Thrown when `predicate`, `specifications`, `propertySelector`, `searchPhrase`, `propertySelectors`, or reference `lower`/`upper` is `null`.
- `ArgumentException`: Thrown when `specifications` contains a `null` element, `propertySelectors` is empty, or `lower.CompareTo(upper) > 0` in `Between` / `InRange`.

### 5. Remarks
`Spec.All` and `Spec.Any` delegate to `ExpressionComposer.AndAll` / `OrAny` to emit balanced $O(\log_2 N)$ trees. Non-generic companion `EricksonLopez.Specification.Specification` also exposes `For`, `True`, `False`, `All`, `BitwiseAnd`, `BitwiseOr`, and `LogicalNot`.

### 6. Basic Example
```csharp
using EricksonLopez.Specification;

var inRange = Spec.Between<Product, decimal>(p => p.Price, 10m, 100m);
bool match = inRange.IsSatisfiedBy(new Product("Keyboard", 49.99m));

public sealed record Product(string Name, decimal Price);
```

### 7. Advanced Example
```csharp
using System.Collections.Generic;
using EricksonLopez.Specification;

var dynamicRules = new List<Specification<Product>>
{
    Spec.Search<Product>("wireless", p => p.Name, p => p.Description),
    Spec.Between<Product, decimal>(p => p.Discount, 0.05m, 0.25m),
    Spec.FullText<Product>(p => p.Description, "ergonomic")
};

Specification<Product> combined = Spec.All(dynamicRules);

public sealed record Product(string Name, string? Description, decimal? Discount);
```

### 8. Best Practices
- Use `Spec.True<T>()` and `Spec.False<T>()` as neutral identity bases for conditional AND/OR filter building.

### 9. Performance Profile
`Spec.All` and `Spec.Any` over `IReadOnlyList<Specification<T>>` avoid LINQ `ToArray()` allocation and compose via stack-safe balanced recursion.

### 10. Common Errors
- Passing inverted bounds (`lower > upper`) to `Spec.Between` fails synchronously with `ArgumentException`.

### 11. When to Use
Use for inline prototyping, dynamic multi-rule composition (`Spec.All` / `Spec.Any`), range filtering, and full-text predicates.

### 12. When NOT to Use
Avoid `Spec.For<T>` for core domain business rules that deserve named, unit-tested `sealed class : Specification<T>` types.

---

## `EricksonLopez.Specification.QuerySpec<T>` and `QuerySpec<T, TResult>`

### 1. Signature
```csharp
public sealed record QuerySpec<T>
{
    public static readonly QuerySpec<T> Empty;
    public ImmutableArray<Expression<Func<T, bool>>> Criteria { get; init; }
    public ImmutableArray<IOrderClause<T>> OrderClauses { get; init; }
    public int? SkipCount { get; init; }
    public int? TakeCount { get; init; }
    public bool IsDistinct { get; init; }
    public string? Tag { get; init; }
    public CursorClause<T>? Cursor { get; init; }

    public QuerySpec<T> Where(Expression<Func<T, bool>> predicate);
    public QuerySpec<T> Search(string searchPhrase, params Expression<Func<T, string?>>[] propertySelectors);
    public QuerySpec<T> TagWith(string tag);
    public QuerySpec<T> OrderBy<TKey>(Expression<Func<T, TKey>> keySelector);
    public QuerySpec<T> OrderByDescending<TKey>(Expression<Func<T, TKey>> keySelector);
    public QuerySpec<T> ResetOrderBy<TKey>(Expression<Func<T, TKey>> keySelector);
    public QuerySpec<T> ResetOrderByDescending<TKey>(Expression<Func<T, TKey>> keySelector);
    public QuerySpec<T> ClearOrdering();
    public QuerySpec<T> ThenBy<TKey>(Expression<Func<T, TKey>> keySelector);
    public QuerySpec<T> ThenByDescending<TKey>(Expression<Func<T, TKey>> keySelector);
    public QuerySpec<T> Page(int page, int pageSize);
    public QuerySpec<T> Skip(int count);
    public QuerySpec<T> Take(int count);
    public QuerySpec<T> Distinct();
    public QuerySpec<T> SeekAfter<TKey>(Expression<Func<T, TKey>> keySelector, TKey cursorValue, int take);
    public QuerySpec<T> SeekBefore<TKey>(Expression<Func<T, TKey>> keySelector, TKey cursorValue, int take);
    public QuerySpec<T> WithCursor<TKey>(Expression<Func<T, TKey>> keySelector, TKey cursorValue, CursorDirection direction, int take);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `predicate` / `keySelector` | `Expression<Func<T, ...>>` | Filter or key-ordering expression tree. | Non-null lambda expression tree. | Required |
| `tag` | `string` | Diagnostic query comment tag emitted as SQL comment. | Non-null, non-whitespace string without embedded `\0` characters. | Required |
| `page` / `pageSize` / `take` | `int` | Pagination index, page size, or row take limit. | Strictly `>= 1`; `Page` checks `(long)(page - 1) * pageSize <= Int32.MaxValue`. | Required |
| `count` | `int` | Number of rows skipped (`Skip`). | Non-negative (`>= 0`). | Required |
| `cursorValue` | `TKey` | Keyset pagination seek threshold (`SeekAfter` / `SeekBefore`). | Non-null value implementing `IComparable`. | Required |
| `direction` | `CursorDirection` | Cursor seek ordering direction. | Defined `CursorDirection` (`After` or `Before`). | Required |

### 3. Returns
Every builder method returns a new immutable `QuerySpec<T>` (or `QuerySpec<T, TResult>` with `Selector` on the projected variant) via C# `with` expressions.

### 4. Exceptions & Failure Contracts
- `ArgumentNullException`: Thrown for null `predicate`, `keySelector`, `cursorValue`, `searchPhrase`, or `selector`.
- `ArgumentOutOfRangeException`: Thrown for `page < 1`, `pageSize < 1`, `take < 1`, `Skip(count < 0)`, or `Skip` integer overflow.
- `ArgumentException`: Thrown for empty `Search` selectors, whitespace `TagWith`, or embedded `\0` characters.

### 5. Remarks
`OrderBy` and `OrderByDescending` append strongly-typed `OrderClause<T, TKey>` entries (zero value-type boxing). Use `ResetOrderBy`, `ResetOrderByDescending`, or `ClearOrdering` to replace or remove existing sort clauses. Offset pagination (`Page`, `Skip`) clears any active `Cursor`, while cursor pagination (`SeekAfter`, `SeekBefore`, `WithCursor`) clears `SkipCount`.

### 6. Basic Example
```csharp
using EricksonLopez.Specification;

var query = QuerySpec<Customer>.Empty
    .Where(c => c.IsActive)
    .OrderBy(c => c.Name)
    .Page(1, 25);

public sealed record Customer(int Id, string Name, bool IsActive);
```

### 7. Advanced Example
```csharp
using EricksonLopez.Specification;

var projected = QuerySpec<Customer, CustomerDto>.Empty
    .Where(c => c.IsActive)
    .OrderBy(c => c.Name)
    .ResetOrderByDescending(c => c.Total)
    .ThenBy(c => c.Id)
    .SeekAfter(c => c.Id, 500L, take: 20)
    .Distinct()
    .TagWith("Handler:GetCustomers")
    .Select(c => new CustomerDto(c.Id, c.Name));

public sealed record Customer(long Id, string Name, bool IsActive, decimal Total);
public sealed record CustomerDto(long Id, string Name);
```

### 8. Best Practices
- Always start from `QuerySpec<T>.Empty` and include `.Take(...)`, `.Page(...)`, or `.SeekAfter(...)` (`SPEC004`).

### 9. Performance Profile
Backed by `ImmutableArray<T>` structs and `OrderClause<T, TKey>` (eliminating `Expression.Convert` heap boxing on value-type sort keys).

### 10. Common Errors
- Calling `Page(0, 10)` (0-based page index) throws `ArgumentOutOfRangeException`.

### 11. When to Use
Use in Application-layer query handlers and repository calls to describe filtering, sorting, paging, and projections.

### 12. When NOT to Use
Do not embed `QuerySpec<T>` inside Domain entities or `Specification<T>` subclasses.

---

## `EricksonLopez.Specification.IReadRepository<T>`

### 1. Signature
```csharp
public interface IReadRepository<T> where T : class
{
    Task<T?> FirstOrDefaultAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<T>> ListAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default);
    Task<int> CountAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default);
    Task<bool> AnyAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default);
    Task<T?> SingleOrDefaultAsync(QuerySpec<T> specification, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TResult>> ListAsync<TResult>(QuerySpec<T, TResult> specification, CancellationToken cancellationToken = default);
    Task<T?> GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default) where TId : notnull;
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `specification` | `QuerySpec<T>` / `QuerySpec<T, TResult>` | Query descriptor defining filters, ordering, and pagination. | Non-null `QuerySpec` instance. | Required |
| `id` | `TId` | Primary key identifier for `GetByIdAsync`. | Generic `notnull` constraint. | Required |
| `cancellationToken` | `CancellationToken` | Cooperative asynchronous cancellation token. | Checked at repository await boundaries. | `default` (`CancellationToken.None`) |

### 3. Returns
Asynchronous `Task` wrapping `T?`, `IReadOnlyList<T>`, `IReadOnlyList<TResult>`, `int`, or `bool`.

### 4. Exceptions & Failure Contracts
- `InvalidOperationException`: Thrown by `SingleOrDefaultAsync` when more than one entity matches.
- `NotSupportedException`: Thrown by the default interface implementation of `GetByIdAsync<TId>` unless overridden by the concrete repository (such as `EfReadRepository` or `MongoReadRepository`).

### 5. Remarks
Pure read-only Application port (`where T : class`). Concrete implementations include `EfReadRepository<TDbContext, TEntity>`, `EfReadRepository<TEntity>`, and `MongoReadRepository<TDocument>` (which also adds `LongCountAsync`).

### 6. Basic Example
```csharp
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Specification;

public sealed class Customer { public int Id { get; set; } public bool IsActive { get; set; } }

public static class CustomerQueries
{
    public static Task<IReadOnlyList<Customer>> GetActiveAsync(IReadRepository<Customer> repo, CancellationToken ct)
        => repo.ListAsync(QuerySpec<Customer>.Empty.Where(c => c.IsActive).Take(50), ct);
}
```

### 7. Advanced Example
```csharp
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Specification;

public sealed class Customer { public int Id { get; set; } public string Name { get; set; } = ""; }
public sealed record CustomerSummary(int Id, string Name);

public static class CustomerPagingQueries
{
    public static async Task<(IReadOnlyList<CustomerSummary> Page, int Total)> GetPageAsync(
        IReadRepository<Customer> repo, int page, CancellationToken ct)
    {
        var filter = QuerySpec<Customer>.Empty.Where(c => c.Name != "");
        var projected = QuerySpec<Customer, CustomerSummary>.Empty
            .Where(c => c.Name != "")
            .OrderBy(c => c.Name)
            .Page(page, 20)
            .Select(c => new CustomerSummary(c.Id, c.Name));

        int total = await repo.CountAsync(filter, ct);
        IReadOnlyList<CustomerSummary> rows = await repo.ListAsync(projected, ct);
        return (rows, total);
    }
}
```

### 8. Best Practices
- Pair `IReadRepository<T>` with `ReadRepositoryResultExtensions` when callers expect typed `Result<T>` error handling.

### 9. Performance Profile
`CountAsync` and `AnyAsync` strip `Skip`, `Take`, `Cursor`, and `OrderClauses` before execution. `EfReadRepository` executes with `AsNoTracking()`.

### 10. Common Errors
- Leaving `GetByIdAsync` unimplemented on custom repositories throws `NotSupportedException`.

### 11. When to Use
Use in Application-layer CQRS handlers to decouple read queries from EF Core or MongoDB.

### 12. When NOT to Use
Do not add write/save methods to `IReadRepository<T>` (ADR-001); keep commands separated.

---

## `EricksonLopez.Specification.Result.ReadRepositoryResultExtensions`

### 1. Signature
```csharp
public static class ReadRepositoryResultExtensions
{
    public static Task<Result<T>> FirstOrDefaultResultAsync<T>(this IReadRepository<T> repository, QuerySpec<T> specification, CancellationToken cancellationToken = default) where T : class;
    public static Task<Result<IReadOnlyList<T>>> ListResultAsync<T>(this IReadRepository<T> repository, QuerySpec<T> specification, CancellationToken cancellationToken = default) where T : class;
    public static Task<Result<IReadOnlyList<TResult>>> ListResultAsync<T, TResult>(this IReadRepository<T> repository, QuerySpec<T, TResult> specification, CancellationToken cancellationToken = default) where T : class;
    public static Task<Result<T>> SingleOrDefaultResultAsync<T>(this IReadRepository<T> repository, QuerySpec<T> specification, CancellationToken cancellationToken = default) where T : class;
    public static Task<Result<T>> GetByIdResultAsync<T, TId>(this IReadRepository<T> repository, TId id, CancellationToken cancellationToken = default) where T : class where TId : notnull;
    public static Task<Result<int>> CountResultAsync<T>(this IReadRepository<T> repository, QuerySpec<T> specification, CancellationToken cancellationToken = default) where T : class;
    public static Task<Result<bool>> AnyResultAsync<T>(this IReadRepository<T> repository, QuerySpec<T> specification, CancellationToken cancellationToken = default) where T : class;
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `repository` | `IReadRepository<T>` | Underlying async read repository instance. | Non-null repository implementation. | Required |
| `specification` | `QuerySpec<T>` / `QuerySpec<T, TResult>` | Query descriptor evaluated inside the `Result` error boundary. | Non-null `QuerySpec` instance. | Required |
| `id` | `TId` | Entity primary key identifier. | Non-null (`notnull`) identifier. | Required |
| `cancellationToken` | `CancellationToken` | Cooperative asynchronous cancellation token. | Propagated to repository calls. | `default` (`CancellationToken.None`) |

### 3. Returns
Returns `Task<Result<...>>` encapsulating success values or typed `EricksonLopez.Result.Error` failures.

### 4. Exceptions & Failure Contracts
- Expected failures (`Result.Failure`): `Error.NotFound("{Entity}.NotFound")`, `Error.Conflict("Database.MultipleMatches")` in `SingleOrDefaultResultAsync`, and sanitized `Error.Failure("Database.Error")` for transient/unexpected infrastructure faults.
- Propagated exceptions: `OperationCanceledException`, `ArgumentException`, `NotSupportedException`, and `ObjectDisposedException` are rethrown unchanged.

### 5. Remarks
`SingleOrDefaultResultAsync` executes `ListAsync(spec.Take(2))` so multiple matches produce `Error.Conflict` deterministically without confusing general `InvalidOperationException` failures.

### 6. Basic Example
```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Result;
using EricksonLopez.Specification;
using EricksonLopez.Specification.Result;

public sealed class Customer { public Guid Id { get; init; } }

public static class CustomerResultQueries
{
    public static Task<Result<Customer>> FindAsync(IReadRepository<Customer> repo, Guid id, CancellationToken ct)
        => repo.GetByIdResultAsync<Customer, Guid>(id, ct);
}
```

### 7. Advanced Example
```csharp
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Result;
using EricksonLopez.Specification;
using EricksonLopez.Specification.Result;

public sealed class Customer { public int Id { get; init; } public string Name { get; init; } = ""; public bool IsActive { get; init; } }
public sealed record CustomerDto(int Id, string Name);

public static class CustomerProjectedResultQueries
{
    public static async Task<Result<IReadOnlyList<CustomerDto>>> QueryProjectedAsync(IReadRepository<Customer> repo, CancellationToken ct)
    {
        var spec = QuerySpec<Customer, CustomerDto>.Empty
            .Where(c => c.IsActive)
            .Take(25)
            .Select(c => new CustomerDto(c.Id, c.Name));

        return await repo.ListResultAsync(spec, ct);
    }
}
```

### 8. Best Practices
- Use `CountResultAsync` and `AnyResultAsync` instead of catching database exceptions manually in Application handlers.

### 9. Performance Profile
Zero-allocation `Result<T>` struct wrappers; `SingleOrDefaultResultAsync` caps probe fetch at `Take(2)`.

### 10. Common Errors
- Catching `OperationCanceledException` around `*ResultAsync` calls and converting it to `Result.Failure` breaks cancellation propagation.

### 11. When to Use
Use in Railway-Oriented Application handlers returning `Result<T>` to API endpoints.

### 12. When NOT to Use
Do not use when callers intentionally want raw repository exceptions to bubble to global exception middleware.

---

## `EricksonLopez.Specification.Linq.QuerySpecLinqExtensions`

### 1. Signature
```csharp
public static class QuerySpecLinqExtensions
{
    public static IQueryable<T> Apply<T>(this IQueryable<T> source, QuerySpec<T> spec);
    public static IQueryable<TResult> Apply<T, TResult>(this IQueryable<T> source, QuerySpec<T, TResult> spec);
    public static int Count<T>(this IQueryable<T> source, QuerySpec<T> spec);
    public static bool Any<T>(this IQueryable<T> source, QuerySpec<T> spec);
    public static IQueryable<T> ApplyCriteriaOnly<T>(this IQueryable<T> source, QuerySpec<T> spec);
    public static bool Any<T>(this IQueryable<T> source, IExpressionSpecification<T> specification);
    public static int Count<T>(this IQueryable<T> source, IExpressionSpecification<T> specification);
    public static IQueryable<T> Where<T>(this IQueryable<T> source, IExpressionSpecification<T> specification);
    public static bool All<T>(this IQueryable<T> source, IExpressionSpecification<T> specification);
    public static T? FirstOrDefault<T>(this IQueryable<T> source, IExpressionSpecification<T> specification);
    public static IEnumerable<T> Where<T>(this IEnumerable<T> source, ISpecification<T> specification);
    public static bool Any<T>(this IEnumerable<T> source, ISpecification<T> specification);
    public static bool All<T>(this IEnumerable<T> source, ISpecification<T> specification);
    public static int Count<T>(this IEnumerable<T> source, ISpecification<T> specification);
    public static T? FirstOrDefault<T>(this IEnumerable<T> source, ISpecification<T> specification);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `source` | `IQueryable<T>` / `IEnumerable<T>` | Source queryable provider or in-memory sequence. | Non-null sequence or `IQueryable<T>`. | Required |
| `spec` / `specification` | `QuerySpec<T>` / `QuerySpec<T, TResult>` / `IExpressionSpecification<T>` / `ISpecification<T>` | Specification or query descriptor to apply. | Non-null specification or query descriptor. | Required |

### 3. Returns
Returns configured `IQueryable<T>`, `IQueryable<TResult>`, filtered `IEnumerable<T>`, `T?`, `int`, or `bool`.

### 4. Exceptions & Failure Contracts
- `ArgumentNullException`: Thrown when `source`, `spec`, or `specification` is `null`.
- `InvalidOperationException`: Thrown by projected `Apply<T, TResult>` when `Selector` is `null`, or if cursor value is `null`.
- `NotSupportedException`: Thrown if keyset cursor property does not implement `IComparable`.

### 5. Remarks
Applies sequential `.Where(...)` calls (normalizing C# 14 `MemoryExtensions.Contains`), flips leading ascending sort to descending on `SeekBefore`, applies `Select` before `Distinct` on projected queries, and dispatches `IEnumerable<T>` predicates via cached compiled delegates on JIT or `IsSatisfiedBy` on Native AOT.

### 6. Basic Example
```csharp
using System.Linq;
using EricksonLopez.Specification;
using EricksonLopez.Specification.Linq;

public sealed record Customer(string Name, bool IsActive);

public static class CustomerLinqQueries
{
    public static IQueryable<Customer> Filter(IQueryable<Customer> source)
        => source.Apply(QuerySpec<Customer>.Empty.Where(c => c.IsActive).OrderBy(c => c.Name).Take(25));
}
```

### 7. Advanced Example
```csharp
using System.Linq;
using EricksonLopez.Specification;
using EricksonLopez.Specification.Linq;

public sealed record Customer(string Name, bool IsActive);

public static class CustomerInspectionQueries
{
    public static (int Total, IQueryable<Customer> CriteriaOnly) Inspect(IQueryable<Customer> source)
    {
        var spec = QuerySpec<Customer>.Empty.Where(c => c.IsActive).OrderBy(c => c.Name).Page(2, 10);
        return (source.Count(spec), source.ApplyCriteriaOnly(spec));
    }
}
```

### 8. Best Practices
- Use `ApplyCriteriaOnly` when building custom aggregate queries (such as `Sum` or `Max`) over a paged `QuerySpec<T>`.

### 9. Performance Profile
Uses `ConditionalWeakTable<object, Delegate>` on JIT for `IEnumerable<T>` calls and zero-allocation `OrderClause<T, TKey>` dispatch on `IQueryable<T>`.

### 10. Common Errors
- Passing a `QuerySpec<T, TResult>` without calling `.Select(...)` throws `InvalidOperationException`.

### 11. When to Use
Use for EF Core, LINQ-to-Objects, or any `IQueryable<T>` provider.

### 12. When NOT to Use
Do not use `IQueryable<T>` extensions for raw ADO.NET / Dapper connections; use `QuerySpecTranslator<T>` + `ISqlDialect` instead.

---

## `EricksonLopez.Specification.Sql` (`QuerySpecTranslator<T>`, `ISqlDialect`, `QueryPlanCache`, `SqlConnectionExtensions`)

### 1. Signature
```csharp
public sealed class QuerySpecTranslator<T>
{
    public QuerySpecTranslator(string tableName, IColumnNameResolver? columnNameResolver = null, string? schemaName = null);
    public QueryModel Translate(QuerySpec<T> spec);
}

public interface ISqlDialect
{
    string DialectName { get; }
    SqlQuery Render(QueryModel model);
    string QuoteIdentifier(string identifier);
    string ParameterPrefix { get; }
}

public static class QueryPlanCache
{
    public static int Capacity { get; set; }
    public static int Count { get; }
    public static bool TryGetPlan(Expression criteria, string tableName, out QueryModel plan);
    public static bool TryGetPlan(Expression criteria, string tableName, IColumnNameResolver columnNameResolver, out QueryModel plan);
    public static void SetPlan(Expression criteria, string tableName, QueryModel plan);
    public static void SetPlan(Expression criteria, string tableName, IColumnNameResolver columnNameResolver, QueryModel plan);
    public static void Clear();
}

public static class SqlConnectionExtensions
{
    public static Task<IReadOnlyList<T>> QueryAsync<T>(this DbConnection connection, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, Func<DbDataReader, T> map, DbTransaction? transaction = null, int? commandTimeout = null, CancellationToken cancellationToken = default);
    public static Task<T?> QueryFirstOrDefaultAsync<T>(this DbConnection connection, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, Func<DbDataReader, T> map, DbTransaction? transaction = null, int? commandTimeout = null, CancellationToken cancellationToken = default);
    public static Task<int> CountAsync<T>(this DbConnection connection, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, DbTransaction? transaction = null, int? commandTimeout = null, CancellationToken cancellationToken = default);
    public static Task<bool> AnyAsync<T>(this DbConnection connection, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, DbTransaction? transaction = null, int? commandTimeout = null, CancellationToken cancellationToken = default);
}
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `tableName` | `string` | Target SQL table identifier. | Non-whitespace identifier without `\0` characters. | Required |
| `schemaName` | `string?` | Optional SQL schema identifier. | When provided, must be non-whitespace without `\0` characters. | `null` |
| `columnNameResolver` | `IColumnNameResolver?` | Property-to-column name mapping strategy. | Pure deterministic mapper; `null` selects `SnakeCaseColumnNameResolver.Default`. | `null` |
| `spec` | `QuerySpec<T>` | Query specification to translate to parameterized SQL. | Non-null `QuerySpec<T>` instance. | Required |
| `dialect` | `ISqlDialect` | Target database SQL dialect (`PostgreSqlDialect`, `MsSqlDialect`, `MySqlDialect`, `MariaDbDialect`, `SqliteDialect`, `OracleDialect`, or custom `SqlDialectBase`). | Non-null `ISqlDialect` implementation. | Required |
| `map` | `Func<DbDataReader, T>` | Reflection-free AOT row materializer delegate. | Non-null mapping delegate. | Required |

### 3. Returns
`Translate` returns `QueryModel`. `Render` returns `SqlQuery` (`Sql` + `IReadOnlyDictionary<string, object?> Parameters`). `SqlConnectionExtensions` methods return `Task<IReadOnlyList<T>>`, `Task<T?>`, `Task<int>`, or `Task<bool>`.

### 4. Exceptions & Failure Contracts
- `ArgumentNullException` / `ArgumentException`: Thrown on null arguments, whitespace identifiers, or embedded `\0` characters.
- `NotSupportedException`: Thrown when an expression node (e.g., `string.IsNullOrEmpty` or custom comparer `Contains`) has no SQL AST mapping.

### 5. Remarks
`QueryPlanCache` keys plans by `(CriteriaShape, TableName, IColumnNameResolver)` distinguishing `null` (`IS NULL`) vs non-null (`= @p`) constants, and re-extracts fresh `SqlParameter` values on every `Translate` call. Dialects escape `LIKE` wildcards (`%`, `_`, `\`), and `OracleDialect` chunks `IN` lists `> 1000` items automatically.

### 6. Basic Example
```csharp
using EricksonLopez.Specification;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Sql;

var translator = new QuerySpecTranslator<Customer>("customers");
QueryModel model = translator.Translate(QuerySpec<Customer>.Empty.Where(c => c.IsActive).Take(10));
SqlQuery sql = PostgreSqlDialect.Default.Render(model);

public sealed record Customer(int Id, string Name, bool IsActive);
```

### 7. Advanced Example
```csharp
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Specification;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Sql;

public sealed record Customer(int Id, string Name);

public static class CustomerAotSqlQueries
{
    public static Task<IReadOnlyList<Customer>> QueryAotAsync(DbConnection conn, CancellationToken ct)
    {
        var translator = new QuerySpecTranslator<Customer>("customers", VerbatimColumnNameResolver.Default, "sales");
        var spec = QuerySpec<Customer>.Empty.Where(c => c.Id > 0).OrderBy(c => c.Name).Take(25);

        return conn.QueryAsync(
            spec,
            translator,
            PostgreSqlDialect.Default,
            static r => new Customer(r.GetInt32(0), r.GetString(1)),
            cancellationToken: ct);
    }
}
```

### 8. Best Practices
- Use `SqlConnectionExtensions` with `[SpecColumnResolver]` in Native AOT services.
- Call `FullTextPredicateNode.ValidateLanguageIdentifier` (enforced automatically on `Language` init) before setting non-default PostgreSQL text-search languages.

### 9. Performance Profile
`QueryPlanCache` provides $O(1)$ LRU plan lookup; `SqlDialectBase.Render` writes directly into a pre-sized `StringBuilder` with zero literal SQL interpolation.

### 10. Common Errors
- Forgetting `coerceBooleanToNumber: true` on `OracleDialect` when targeting Oracle versions prior to 23ai (`NUMBER(1)` boolean columns).

### 11. When to Use
Use for Dapper (`QuerySpecDapperExtensions`), `IUnitOfWork` (`SpecificationDapperExtensions`), and Native AOT ADO.NET (`SqlConnectionExtensions`).

### 12. When NOT to Use
Do not use when an Entity Framework Core `DbContext` already manages entity tracking and change detection; use `EfReadRepository` / `QuerySpecLinqExtensions` instead.

---

## `EricksonLopez.Specification.Dapper`, `DapperExtensions`, `EntityFrameworkCore`, `MongoDB`, `Analyzers`, & `Generators`

### 1. Signature
```csharp
// Dapper
public static class QuerySpecDapperExtensions
{
    public static Task<IEnumerable<T>> QueryAsync<T>(this IDbConnection connection, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, IDbTransaction? transaction = null, int? commandTimeout = null, CancellationToken cancellationToken = default);
    public static Task<T?> QueryFirstOrDefaultAsync<T>(this IDbConnection connection, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, IDbTransaction? transaction = null, int? commandTimeout = null, CancellationToken cancellationToken = default);
    public static Task<T?> QuerySingleOrDefaultAsync<T>(this IDbConnection connection, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, IDbTransaction? transaction = null, int? commandTimeout = null, CancellationToken cancellationToken = default);
    public static Task<int> CountAsync<T>(this IDbConnection connection, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, IDbTransaction? transaction = null, int? commandTimeout = null, CancellationToken cancellationToken = default);
    public static Task<bool> AnyAsync<T>(this IDbConnection connection, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, IDbTransaction? transaction = null, int? commandTimeout = null, CancellationToken cancellationToken = default);
}

// DapperExtensions (canonical IUnitOfWork)
public static class SpecificationDapperExtensions
{
    public static Task<IEnumerable<T>> QueryAsync<T>(this IUnitOfWork unitOfWork, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, int? commandTimeout = null, CancellationToken cancellationToken = default);
    public static Task<T?> QueryFirstOrDefaultAsync<T>(this IUnitOfWork unitOfWork, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, int? commandTimeout = null, CancellationToken cancellationToken = default);
    public static Task<T?> QuerySingleOrDefaultAsync<T>(this IUnitOfWork unitOfWork, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, int? commandTimeout = null, CancellationToken cancellationToken = default);
    public static Task<int> CountAsync<T>(this IUnitOfWork unitOfWork, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, int? commandTimeout = null, CancellationToken cancellationToken = default);
    public static Task<bool> AnyAsync<T>(this IUnitOfWork unitOfWork, QuerySpec<T> spec, QuerySpecTranslator<T> translator, ISqlDialect dialect, int? commandTimeout = null, CancellationToken cancellationToken = default);
}

// EntityFrameworkCore
public interface ISpecificationEvaluator { /* ... */ }
public class EfSpecificationEvaluator : ISpecificationEvaluator { /* ... */ }
public class EfReadRepository<TDbContext, TEntity> : IReadRepository<TEntity> { /* ... */ }
public class EfReadRepository<TEntity> : EfReadRepository<DbContext, TEntity> { /* ... */ }
public static class QuerySpecEfCoreExtensions { /* ... */ }
public static class SpecificationDbContextOptionsExtensions { /* ... */ }
public static class SpecificationEntityFrameworkServiceCollectionExtensions { /* ... */ }

// MongoDB
public static class MongoSpecificationEvaluator { /* ... */ }
public static class MongoSpecificationExtensions { /* ... */ }
public class MongoReadRepository<TDocument> : IReadRepository<TDocument> { public virtual Task<long> LongCountAsync(QuerySpec<TDocument> spec, CancellationToken cancellationToken = default) => Task.FromResult(0L); }

// Generators (emitted [Embedded] internal attributes)
// [Spec(Type? entityType = null)]
// [SpecColumnResolver(Type entityType)] { public NamingConvention Convention { get; set; } }
// enum NamingConvention { SnakeCase = 0, PascalCase = 1, CamelCase = 2, Exact = 3 }
```

### 2. Parameters
| Parameter | Type | Description | Invariants / Constraints | Default |
|---|---|---|---|---|
| `connection` / `unitOfWork` | `IDbConnection` / `IUnitOfWork` | Active database connection or `IUnitOfWork` with active `Transaction`. | Open/valid connection or active unit of work. | Required |
| `dbContext` | `TDbContext` | Entity Framework Core database context. | Non-null EF Core `DbContext`. | Required |
| `collection` | `IMongoCollection<TDocument>` | Target MongoDB collection instance. | Non-null `IMongoCollection<TDocument>`. | Required |
| `Convention` | `NamingConvention` | Column naming convention on `[SpecColumnResolver]` (`SnakeCase`, `PascalCase`, `CamelCase`, `Exact`). | Defined `NamingConvention` enum member. | `NamingConvention.SnakeCase` |

### 3. Returns
Adapter methods return asynchronous `Task` results matching `IReadRepository<T>` or `IQueryable<T>` / `IFindFluent<TDocument, TDocument>` pipelines. Generators emit partial class members (`OrderBy<Property>` and `Instance` + `Resolve(string)`).

### 4. Exceptions & Failure Contracts
- `ArgumentNullException`: Thrown on null connection, unit of work, DbContext, collection, or specification.
- `InvalidOperationException`: Thrown when `IUnitOfWork.Transaction` or `Transaction.Connection` is null, or when `QuerySingleOrDefaultAsync` / `SingleOrDefaultAsync` finds multiple rows.
- `NotSupportedException`: Thrown by `MongoReadRepository` / `MongoSpecificationEvaluator` on unprojected `Distinct` queries, or by `EfReadRepository.GetByIdAsync` on composite/shadow keys.

### 5. Remarks
Roslyn Analyzers (`SPEC001`–`SPEC013`) and Generators (`SPEC100`) run at compile time on `netstandard2.0` and enforce `sealed` specs, immutability, invoke-free trees, layer boundaries, boolean-context safety, and precedence clarity.

### 6. Basic Example
```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Specification;
using EricksonLopez.Specification.MongoDB;
using MongoDB.Driver;

public sealed class Item { public int Id { get; set; } public bool IsActive { get; set; } }

public static class ItemMongoQueries
{
    public static Task<long> CountActiveAsync(IMongoCollection<Item> collection, CancellationToken ct)
        => new MongoReadRepository<Item>(collection).LongCountAsync(QuerySpec<Item>.Empty.Where(i => i.IsActive), ct);
}
```

### 7. Advanced Example
```csharp
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.DapperExtensions.UnitOfWork;
using EricksonLopez.Specification;
using EricksonLopez.Specification.DapperExtensions;
using EricksonLopez.Specification.Sql;
using EricksonLopez.Specification.Sqlite;

public sealed class Customer { public int Id { get; set; } public bool IsActive { get; set; } }

public static class CustomerUowQueries
{
    public static async Task<Customer?> GetUniqueInUowAsync(IUnitOfWork uow, CancellationToken ct)
    {
        var translator = new QuerySpecTranslator<Customer>("customers");
        var spec = QuerySpec<Customer>.Empty.Where(c => c.Id == 1);
        return await uow.QuerySingleOrDefaultAsync(spec, translator, SqliteDialect.Default, cancellationToken: ct);
    }
}
```

### 8. Best Practices
- Wire `EricksonLopez.Specification.Analyzers` and `EricksonLopez.Specification.Generators` via `OutputItemType="Analyzer" ReferenceOutputAssembly="false"` when referencing source projects directly.

### 9. Performance Profile
`SpecificationGenerator` emits zero-reflection `switch` expressions for `Resolve(string)` and caches incremental models by value equality.

### 10. Common Errors
- Omitting `partial` on `[Spec]` or `[SpecColumnResolver]` classes emits `SPEC100` compile error.

### 11. When to Use
Use the adapter matching your persistence engine (`EntityFrameworkCore`, `Dapper`, `DapperExtensions`, `MongoDB`) alongside compile-time `Analyzers` and `Generators`.

### 12. When NOT to Use
Do not reference infrastructure adapters (`EntityFrameworkCore`, `Dapper`, `MongoDB`, `Sql`) inside Domain projects; keep Domain dependent solely on `EricksonLopez.Specification` / `Abstractions`.


---

## Complete Core, SQL AST, Adapter & Analyzer Catalog

### Core Extensions, Engine, Ordering, & Diagnostics (`EricksonLopez.Specification`)

| Type / Member | Kind | Summary |
|---|---|---|
| `BetweenExtensions.Between<T>(this T value, T lower, T upper)` | `static class` | Inclusive range predicate (`value >= lower && value <= upper`) recognized by SQL/LINQ translators (`where T : IComparable<T>`). |
| `FullTextExtensions.MatchesFullText(this string? value, string query)` | `static class` | Expression marker predicate for full-text search across SQL dialects and in-memory evaluation. |
| `RangeExtensions` | `static class` | Fluent `QuerySpec<T>` / `Specification<T>` range filter extensions. |
| `QuerySpecExtensions` | `static class` | Compositional helpers for cloning, paging, and projecting `QuerySpec<T>`. |
| `Specification` | `static class` | Non-generic static helper and predicate utilities (`All`, `Any`, `True`, `False`). |
| `ISpecification<T>` | `interface` | Core specification abstraction exposing `IsSatisfiedBy(T candidate)`. |
| `IExpressionSpecification<T>` | `interface` | Expression-backed specification contract exposing `BuildExpression()`. |
| `ExpressionComposer` | `static class` | Invoke-free parameter-rebinding composer (`MaxDepth = 64`) supporting `And`, `Or`, `Not`, `AndAll`, and `OrAny`. |
| `ExpressionInterpreter` | `static class` | Native AOT-safe expression-tree evaluator enforcing AST depth bound `512` and `SafeAllowedTypes` sandboxing. |
| `ExpressionCompilationCache` | `static class` | Bounded LRU compiled delegate cache (`[RequiresDynamicCode]`, JIT-only; default `Capacity = 512`, `CachedCount`, `GetOrCompile<T>`). |
| `ExpressionDebugFormatterRegistry` | `static class` | Extensible formatter registry for diagnostic specification visualization. |
| `OrderDirection` | `enum` | Sort ordering direction (`Ascending`, `Descending`). |
| `IOrderClause<T>` / `OrderClause<T>` / `OrderClause<T, TKey>` | `interface` / `record` | Strongly typed sort descriptor pairing key selector expression and `OrderDirection`. |
| `CursorDirection` / `CursorClause<T>` | `enum` / `record` | Keyset pagination direction (`After`, `Before`) and strongly typed seek descriptor. |
| `SpecificationDiagnostics` (`EricksonLopez.Specification.Diagnostics`) | `static class` | OpenTelemetry `ActivitySource` (`"EricksonLopez.Specification"`) and `Meter` (`SpecificationsCreated`, `SpecificationsEvaluated`, `SpecificationsComposed`, `SpecificationsCompiled`, `ExpressionCacheHits`, `ExpressionCacheMisses`, `SqlTranslations`, `SqlTranslationDuration`). |

### SQL AST & Dialect Catalog (`EricksonLopez.Specification.Sql` & Dialect Packages)

| Type | Kind | Summary |
|---|---|---|
| `SqlPredicateNode` | `abstract record` | Base immutable AST node representing parameterized SQL `WHERE` boolean predicates. |
| `AndPredicateNode` | `sealed record` | Logical conjunction (`Left AND Right`) over two `SqlPredicateNode` operands. |
| `OrPredicateNode` | `sealed record` | Logical disjunction (`Left OR Right`) over two `SqlPredicateNode` operands. |
| `NotPredicateNode` | `sealed record` | Logical negation (`NOT (Inner)`) wrapping a `SqlPredicateNode`. |
| `BinaryPredicateNode` | `sealed record` | Column-to-parameter binary comparison (`ColumnName`, `SqlBinaryOperator`, `Parameter`). |
| `ColumnComparisonPredicateNode` | `sealed record` | Column-to-column comparison node (`LeftColumn`, `SqlBinaryOperator`, `RightColumn`). |
| `BooleanConstantPredicateNode` | `sealed record` | Constant boolean SQL predicate literal (`true` / `false`). |
| `BetweenPredicateNode` | `sealed record` | Parameterized SQL `BETWEEN` range predicate (`ColumnName`, `LowerParameter`, `UpperParameter`, `IsNegated`). |
| `RangePredicateNode` | `sealed record` | Closed/half-open interval predicate node decomposed to parameterized bounds. |
| `InPredicateNode` | `sealed record` | Parameterized SQL `IN (...)` set membership node (supports Oracle >1,000-element chunking). |
| `FullTextPredicateNode` | `sealed record` | Dialect-specific full-text search node enforcing strict `[A-Za-z_][A-Za-z0-9_]*` language validation. |
| `SqlBinaryOperator` | `enum` | Supported binary SQL operators (`Equal`, `NotEqual`, `GreaterThan`, `GreaterThanOrEqual`, `LessThan`, `LessThanOrEqual`, `Like`, `NotLike`, `IsNull`, `IsNotNull`). |
| `SqlOrderNode` | `sealed record` | Parameterless SQL `ORDER BY` segment (`ColumnName`, `OrderDirection`). |
| `SqlParameter` | `sealed record` | Named bound SQL parameter (`Name`, `Value`) preventing string-concatenation SQL injection. |
| `SqlQuery` | `sealed record` | Immutable translated SQL command (`Sql`, `Parameters`, `QueryType`). |
| `SqlQueryType` | `enum` | SQL statement kind (`Select`, `Count`, `Exists`). |
| `QueryModel` | `sealed class` | Intermediate query representation produced by `QuerySpecTranslator<T>` prior to dialect rendering. |
| `IColumnNameResolver` / `SnakeCaseColumnNameResolver` / `VerbatimColumnNameResolver` | `interface` / `sealed class` | Property-to-column naming resolvers (`snake_case` vs verbatim C# property names). |
| `SqlDialectBase` | `abstract class` | Shared parameterized dialect renderer rejecting embedded `\0` identifiers and escaping `LIKE` wildcards. |
| `PostgreSqlDialect` / `MsSqlDialect` / `MySqlDialect` / `MariaDbDialect` / `SqliteDialect` / `OracleDialect` | `sealed class` | Production SQL dialects (`EricksonLopez.Specification.PostgreSql`, `.MsSql`, `.MySql`, `.MariaDb`, `.Sqlite`, `.Oracle`). |

### Persistence Adapter Types

| Type | Namespace | Summary |
|---|---|---|
| `QuerySpecDapperExtensions` | `EricksonLopez.Specification.Dapper` | Dapper async query extensions (`QueryBySpecAsync`, `QueryFirstOrDefaultBySpecAsync`, `CountBySpecAsync`, `AnyBySpecAsync`). |
| `SpecificationDapperExtensions` | `EricksonLopez.Specification.DapperExtensions` | `IUnitOfWork` / `IDbTransaction`-aware Dapper query extensions. |
| `EfReadRepository<T>` | `EricksonLopez.Specification.EntityFrameworkCore` | Native `IReadRepository<T>` backed by EF Core `DbContext`. |
| `EfSpecificationEvaluator` / `ISpecificationEvaluator` | `EricksonLopez.Specification.EntityFrameworkCore` | Applies `QuerySpec<T>` filters, ordering, and keyset/offset paging onto `IQueryable<T>`. |
| `QuerySpecEfCoreExtensions` | `EricksonLopez.Specification.EntityFrameworkCore` | Direct `DbSet<T>` / `IQueryable<T>` EF Core specification evaluation helpers. |
| `SpecificationDbContextOptionsExtensions` | `Microsoft.EntityFrameworkCore` | `DbContextOptionsBuilder` hook for specification interceptor/evaluator integration. |
| `SpecificationEntityFrameworkServiceCollectionExtensions` | `Microsoft.Extensions.DependencyInjection` | DI registration (`AddSpecificationEntityFrameworkCore()`) for `EfSpecificationEvaluator` and repositories. |
| `MongoReadRepository<TDocument>` / `MongoSpecificationEvaluator` / `MongoSpecificationExtensions` | `EricksonLopez.Specification.MongoDB` | MongoDB `IMongoCollection<TDocument>` specification repository and evaluator. |

### Roslyn Analyzers & Generators (`EricksonLopez.Specification.Analyzers` & `.Generators`)

| Type | Rule / Role | Summary |
|---|---|---|
| `SpecificationDiagnosticDescriptors` | Catalog | Central descriptor definitions with `HelpLinkUri` for `SPEC001`–`SPEC013`. |
| `SpecificationSealedAnalyzer` / `SpecificationSealedCodeFixProvider` | `SPEC001` | Enforces `sealed` or `abstract` specification declarations with automated code fix. |
| `SpecificationMutableStateAnalyzer` | `SPEC002` | Prohibits mutable fields and settable properties inside specifications. |
| `ExpressionInvokeAnalyzer` | `SPEC003` | Prohibits `Expression.Invoke` inside specification expression trees. |
| `UnboundedQueryAnalyzer` | `SPEC004` | Advises `.Take()` or `.Page()` on unbounded `QuerySpec` builders. |
| `OrderingWithoutPaginationAnalyzer` | `SPEC005` | Advises explicit pagination when `.OrderBy()` is applied. |
| `DomainSpecificationLayerAnalyzer` | `SPEC006` | Flags domain specifications placed outside the Domain layer. |
| `PotentialClientSideEvaluationAnalyzer` | `SPEC007` | Warns on non-SQL-translatable C# calls inside `BuildExpression()`. |
| `InfrastructureInSpecAnalyzer` | `SPEC008` | Warns on infrastructure dependencies injected into specification constructors. |
| `AsyncInExpressionAnalyzer` | `SPEC009` | Forbids `async` / `await` inside `BuildExpression()`. |
| `IsSatisfiedByInExpressionAnalyzer` | `SPEC010` | Forbids calling `IsSatisfiedBy` inside `BuildExpression()`. |
| `ArdalisMigrationAnalyzer` / `ArdalisMigrationCodeFixProvider` | `SPEC011` | Flags legacy `Ardalis.Specification` usage with migration code fix. |
| `BooleanContextSpecificationAnalyzer` | `SPEC012` | Warns when `Specification<T>` is evaluated directly in boolean context. |
| `BitwisePrecedenceSpecificationAnalyzer` | `SPEC013` | Warns on unparenthesized mixed `&` and `\|` compositions. |
| `SpecificationGenerator` | `SPEC100` | Incremental source generator for `[Spec]` and `[SpecColumnResolver]`. |
