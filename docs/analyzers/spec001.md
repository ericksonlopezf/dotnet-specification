# SPEC001: Specification class should be sealed or abstract

| Property | Value |
|---|---|
| **Rule ID** | `SPEC001` |
| **Category** | `Specification` |
| **Severity** | `Warning` |
| **Enabled by default** | `true` |
| **Code fix available** | Yes (`SpecificationSealedCodeFixProvider`) |

## Cause

A concrete class inheriting directly or indirectly from `Specification<T>` is declared without the `sealed` or `abstract` modifier.

## Rule Description

Concrete domain specifications represent closed, deterministic business predicates. Leaving concrete `Specification<T>` classes unsealed allows accidental subclassing that can silently alter predicate semantics and break structural caching expectations.

## How to Fix Violations

Add the `sealed` modifier to concrete specifications (placed before `partial` on partial classes), or mark reusable base specifications `abstract`.

```csharp
// Violation
public class ActiveCustomerSpec : Specification<Customer>
{
    protected override Expression<Func<Customer, bool>> BuildExpression() =>
        customer => customer.IsActive;
}

// Fixed
public sealed class ActiveCustomerSpec : Specification<Customer>
{
    protected override Expression<Func<Customer, bool>> BuildExpression() =>
        customer => customer.IsActive;
}
```
