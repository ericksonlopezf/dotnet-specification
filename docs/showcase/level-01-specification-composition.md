# Level 01: Quick Start & Specification Composition

## 1. Defining Reusable Domain Specifications
Domain specifications inherit from `Specification<T>`, declare `sealed`, and implement `BuildExpression()` without any ORM or persistence coupling:

```csharp
using System;
using System.Linq.Expressions;
using EricksonLopez.Specification;

public sealed class ActiveCustomerSpecification : Specification<Customer>
{
    protected override Expression<Func<Customer, bool>> BuildExpression()
        => c => c.IsActive;
}

public sealed class HighCreditCustomerSpecification : Specification<Customer>
{
    private readonly decimal _minimumCredit;

    public HighCreditCustomerSpecification(decimal minimumCredit)
    {
        _minimumCredit = minimumCredit;
    }

    protected override Expression<Func<Customer, bool>> BuildExpression()
        => c => c.CreditLimit >= _minimumCredit;
}
```

---

## 2. Logical Composition, Factory Helpers & In-Memory Evaluation
Combine specifications using fluent methods (`And`, `Or`, `Not`), batch combinators (`Spec.All`, `Spec.Any`), or C# operators (`&`, `|`, `!`, `&&`, `||`) — always parenthesizing mixed `&` and `|` expressions:

```csharp
var activeSpec = new ActiveCustomerSpecification();
var vipSpec = Spec.For<Customer>(c => c.TotalPurchases > 10);
var highCreditSpec = new HighCreditCustomerSpecification(5_000m);

// Fluent and operator composition
var eligibleSpec = activeSpec.And(vipSpec.Or(highCreditSpec));
var operatorSpec = activeSpec & (vipSpec | highCreditSpec);

// AOT-safe in-memory evaluation (uses cached compiled delegate on JIT, ExpressionInterpreter on Native AOT)
bool isEligible = eligibleSpec.IsSatisfiedBy(customer);

// Convert to an Application-layer QuerySpec<T>
QuerySpec<Customer> query = eligibleSpec.ToQuerySpec(
    QuerySpec<Customer>.Empty.OrderBy(c => c.Name).Page(1, 20));
```

## Running Example

See [Level1_QuickStart.cs](../../samples/Showcase/Levels/Level1_QuickStart.cs).
