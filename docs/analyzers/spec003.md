# SPEC003: Expression.Invoke detected in specification expression

| Property | Value |
|---|---|
| **Rule ID** | `SPEC003` |
| **Category** | `Specification` |
| **Severity** | `Error` |
| **Enabled by default** | `true` |

## Cause

`Expression.Invoke` or a direct captured delegate (`Func<T, bool>`) invocation is used inside `BuildExpression()`, `Spec.For(...)`, or `QuerySpec.Where(...)`.

## Rule Description

`InvocationExpression` nodes cannot be translated to SQL by `QuerySpecTranslator<T>`, Dapper SQL dialects, or many `IQueryable` providers. Specifications must compose predicates via parameter rebinding (`And`, `Or`, `Not`, `ExpressionComposer`) rather than `Expression.Invoke`.

## How to Fix Violations

Compose specifications with `.And(...)`, `.Or(...)`, `.Not()`, or `ExpressionComposer.And` / `ExpressionComposer.Or`.

```csharp
// Violation
var spec = Spec.For<Customer>(c => customFunc(c));

// Fixed
var spec = activeSpec.And(adultSpec);
```
