# Level 02: Complete `QuerySpec<T>` Configuration

## 1. Separation of Domain Predicates and Application Query Descriptors
`Specification<T>` expresses pure domain truth, whereas `QuerySpec<T>` and `QuerySpec<T, TResult>` are immutable Application-layer query descriptors carrying filtering, sorting, pagination, keyset cursors, diagnostic tags, and projections:

```csharp
using EricksonLopez.Specification;

var query = QuerySpec<Customer>.Empty
    .And(new ActiveCustomerSpecification())
    .Where(c => c.TotalPurchases > 5)
    .OrderByDescending(c => c.TotalPurchases)
    .ThenBy(c => c.Name)
    .Page(page: 1, pageSize: 25)
    .TagWith("GetTopActiveCustomers");
```

---

## 2. Keyset Cursor Pagination & Typed Projections
For high-volume tables, use `SeekAfter` / `SeekBefore` for deterministic keyset pagination, and `QuerySpec<T, TResult>` for strongly typed projections:

```csharp
// Forward and backward keyset pagination
var forwardPage = QuerySpec<Customer>.Empty
    .OrderBy(c => c.Id)
    .SeekAfter(c => c.Id, lastSeenId, take: 20);

var previousWindow = QuerySpec<Customer>.Empty
    .OrderBy(c => c.Id)
    .SeekBefore(c => c.Id, firstSeenId, take: 20);

// Strongly typed projection with post-projection Distinct
var summaryQuery = QuerySpec<Customer, CustomerSummary>.Empty
    .Where(c => c.IsActive)
    .OrderByDescending(c => c.TotalPurchases)
    .Select(c => new CustomerSummary(c.Id, c.Name, c.TotalPurchases))
    .Distinct()
    .Take(10);
```

## 3. Native AOT JSON Serialization (`ShowcaseJsonContext`)
`Level2_Configuration` also demonstrates reflection-free `System.Text.Json` serialization via a compile-time `[JsonSerializable]` `JsonSerializerContext`:

```csharp
string json = JsonSerializer.Serialize(summaryDto, ShowcaseJsonContext.Default.CustomerSummary);
CustomerSummary? roundTrip = JsonSerializer.Deserialize(json, ShowcaseJsonContext.Default.CustomerSummary);
```

## Running Example

See [Level2_Configuration.cs](../../samples/Showcase/Levels/Level2_Configuration.cs).
