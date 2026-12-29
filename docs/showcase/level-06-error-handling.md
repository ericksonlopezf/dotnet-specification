# Level 06: Error Handling — Exceptions and Result Pattern

## Overview

Level 6 covers fail-closed runtime validation, pre-execution inspection, and functional `Result<T>` repository extensions.

## Exception Contracts

| Exception | Trigger | Resolution |
|---|---|---|
| `ArgumentNullException` | `QuerySpec.Where(null)` or `IsSatisfiedBy(null)` | Validate inputs at boundary |
| `ArgumentOutOfRangeException` | `Page(0, n)`, `Skip(-1)`, or integer overflow in `Page` | Ensure `page >= 1` and `skip >= 0` |
| `ArgumentException` | `Spec.Between(lower: 50, upper: 10)` or `\0` in `TagWith` | Ensure `lower <= upper` and clean strings |
| `NotSupportedException` | SQL translator receives untranslatable custom method | Rewrite predicate using supported operators |

## Pre-Execution Inspection

```csharp
if (!spec.HasCriteria())
{
    logger.LogWarning("Query has no filter criteria.");
}

if (!spec.HasPagination())
{
    logger.LogWarning("Query has no Take/Page/Cursor limit.");
}
```

## Functional `Result<T>` Integration (`EricksonLopez.Specification.Result`)

`ReadRepositoryResultExtensions` maps repository outcomes to `Result<T>` while propagating cancellation and programming preconditions (`OperationCanceledException`, `ArgumentException`, `ObjectDisposedException`) and sanitizing unexpected infrastructure errors:

```csharp
var result = await repo.SingleOrDefaultResultAsync(spec, ct);
// Returns Result.Success(entity), Error.NotFound("{Entity}.NotFound"),
// Error.Conflict("Database.MultipleMatches"), or sanitized Error.Failure("Database.Error").
```

Available methods:
- `FirstOrDefaultResultAsync`
- `SingleOrDefaultResultAsync`
- `ListResultAsync` (entity and projected `QuerySpec<T, TResult>`)
- `GetByIdResultAsync`
- `CountResultAsync`
- `AnyResultAsync`

## Running Example

See [Level6_ErrorHandling.cs](../../samples/Showcase/Levels/Level6_ErrorHandling.cs).
