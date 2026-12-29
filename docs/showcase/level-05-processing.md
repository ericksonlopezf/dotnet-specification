# Level 05: Processing — Batch, Conditional, and Concurrent

## Overview

Level 5 demonstrates how specifications interact with batch processing, conditional filtering, and concurrent execution.

## Key APIs Demonstrated

- **`QuerySpec<T>.Page(page, pageSize)`**: 1-based pagination with checked integer overflow protection.
- **`Spec.True<T>()`**: Identity element for AND chains — no filtering effect when a filter is disabled.
- **`Spec.False<T>()`**: Identity element for OR chains — neutral base for dynamic OR accumulation.
- **`QuerySpec<T>` immutability**: Thread-safe by design; multiple workers can safely share a `QuerySpec<T>` instance.
- **`CancellationToken`**: Propagated cleanly across all asynchronous repository and Dapper paths.

## Patterns

### Batch Processing Pattern

```csharp
var baseSpec = QuerySpec<Customer>.Empty
    .Where(c => c.IsActive)
    .OrderBy(c => c.Id);

int page = 1;
while (!ct.IsCancellationRequested)
{
    var batch = await repo.ListAsync(baseSpec.Page(page, pageSize), ct);
    if (batch.Count == 0)
    {
        break;
    }

    page++;
}
```

### Dynamic AND Filter Pattern (`Spec.True`)

```csharp
Specification<Customer> filter = filterByActive
    ? new ActiveCustomerSpecification()
    : Spec.True<Customer>();
```

### Dynamic OR Chain Pattern (`Spec.False`)

```csharp
Specification<Customer> nameFilter = Spec.False<Customer>();
foreach (var segment in segments)
{
    var term = segment;
    nameFilter = nameFilter.Or(Spec.For<Customer>(c => c.Name.Contains(term)));
}
```

## Running Example

See [Level5_Processing.cs](../../samples/Showcase/Levels/Level5_Processing.cs).
