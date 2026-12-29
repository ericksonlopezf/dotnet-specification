# Level 10: Enterprise Architecture — Clean Architecture, CQRS, and DDD

## Overview

Level 10 demonstrates Clean Architecture layer isolation: pure domain `Specification<T>` rules in Domain, immutable `QuerySpec<T>` / `IReadRepository<T>` contracts in Application, and ORM/SQL adapters in Infrastructure.

## `IReadRepository<T>` Contract (`where T : class`)

| Method | Description |
|---|---|
| `ListAsync(QuerySpec<T>, CancellationToken)` | Materializes matching entities |
| `ListAsync<TResult>(QuerySpec<T, TResult>, CancellationToken)` | Materializes typed projections |
| `FirstOrDefaultAsync(QuerySpec<T>, CancellationToken)` | Returns first match or `null` |
| `SingleOrDefaultAsync(QuerySpec<T>, CancellationToken)` | Returns single match, `null`, or throws on duplicates |
| `GetByIdAsync<TId>(TId, CancellationToken)` | Fetches entity by primary key (`AsNoTracking` in EF Core) |
| `CountAsync(QuerySpec<T>, CancellationToken)` | Counts matching entities (ignoring `Skip`/`Take`/`OrderBy`) |
| `AnyAsync(QuerySpec<T>, CancellationToken)` | Checks existence of matching entities |

## `EfReadRepository` Registration

```csharp
// Multi-DbContext safe repository registration
services.AddDbContext<CatalogDbContext>(options =>
    options.UseNpgsql(connStr).UseSpecification());

services.AddSpecificationEntityFramework<CatalogDbContext>();
services.AddEfReadRepository<CatalogDbContext, Customer>();
```

## Typed Projection Pattern

```csharp
var spec = QuerySpec<Customer, CustomerSummary>.Empty
    .Where(c => c.IsActive)
    .OrderByDescending(c => c.TotalPurchases)
    .Select(c => new CustomerSummary(c.Id, c.Name, c.TotalPurchases))
    .Page(1, 25);

IReadOnlyList<CustomerSummary> summaries = await repo.ListAsync(spec, ct);
```

## Running Example

See [Level10_EnterpriseArchitecture.cs](../../samples/Showcase/Levels/Level10_EnterpriseArchitecture.cs).
