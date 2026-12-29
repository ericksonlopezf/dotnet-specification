# SPEC002: Specification contains mutable state

| Property | Value |
|---|---|
| **Rule ID** | `SPEC002` |
| **Category** | `Specification` |
| **Severity** | `Warning` |
| **Enabled by default** | `true` |

## Cause

A `Specification<T>` subclass declares a non-`readonly` field, a property with a non-`init` setter (including `private set`), a mutable collection or array (`T[]`, `List<T>`, `Dictionary<TKey, TValue>`, `HashSet<T>`), or mutates a primary constructor parameter.

## Rule Description

Specifications are immutable value-like predicate descriptors whose compiled delegates and SQL plans are cached across evaluations. Mutable state inside a specification can introduce race conditions and stale predicate behavior across threads or requests.

## How to Fix Violations

Use `readonly` fields, `{ get; }` or `{ get; init; }` properties, and immutable collections such as `ImmutableArray<T>` or `IReadOnlyList<T>` backed by defensive copies.

```csharp
// Violation
public sealed class RegionCustomerSpec : Specification<Customer>
{
    public string Region { get; set; } = "US";

    protected override Expression<Func<Customer, bool>> BuildExpression() =>
        customer => customer.Region == Region;
}

// Fixed
public sealed class RegionCustomerSpec : Specification<Customer>
{
    public string Region { get; init; } = "US";

    protected override Expression<Func<Customer, bool>> BuildExpression() =>
        customer => customer.Region == Region;
}
```
