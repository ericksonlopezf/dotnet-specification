# SPEC010: IsSatisfiedBy called inside BuildExpression

| Property | Value |
|---|---|
| **Rule ID** | `SPEC010` |
| **Category** | `Specification` |
| **Severity** | `Error` |
| **Enabled by default** | `true` |

## Cause

`ISpecification<T>.IsSatisfiedBy(entity)` is invoked inside `BuildExpression()`, `Spec.For(...)`, or `QuerySpec.Where(...)`.

## Rule Description

`IsSatisfiedBy` executes in-memory C# evaluation and appears as an opaque method call node inside an expression tree, causing EF Core, MongoDB LINQ3, and `QuerySpecTranslator<T>` to reject the query at runtime.

## How to Fix Violations

Compose specifications at the expression-tree level using `.And(...)`, `.Or(...)`, or `.Not()`.

```csharp
// Violation
var combined = Spec.For<Customer>(c => activeSpec.IsSatisfiedBy(c) && c.CreditLimit > 1000m);

// Fixed
var combined = activeSpec.And(Spec.For<Customer>(c => c.CreditLimit > 1000m));
```
