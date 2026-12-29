# SPEC100: Specification class must be partial

| Property | Value |
|---|---|
| **Rule ID** | `SPEC100` |
| **Category** | `Specification` |
| **Severity** | `Error` |
| **Enabled by default** | `true` |

## Cause

A class annotated with `[Spec]` or `[SpecColumnResolver]` (or one of its enclosing types) is missing the `partial` modifier.

## Rule Description

`EricksonLopez.Specification.Generators` emits strongly-typed ordering expressions (`OrderBy<Property>`) and zero-reflection `IColumnNameResolver` implementations into companion `.g.cs` partial class declarations. Without `partial` on the target type and every enclosing type, the C# compiler cannot merge the generated members.

## How to Fix Violations

Add the `partial` keyword to the annotated class (and any outer enclosing types):

```csharp
[Spec(typeof(Customer))]
public static partial class CustomerOrdering
{
}

[SpecColumnResolver(typeof(Customer))]
public sealed partial class CustomerColumnResolver
{
}
```
