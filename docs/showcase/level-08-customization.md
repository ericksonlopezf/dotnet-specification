# Level 08: Customization — Column Resolvers, Source Generation & Custom SQL Dialects

## Overview

Level 8 demonstrates how to extend `EricksonLopez.Specification` using `IColumnNameResolver`, `[SpecColumnResolver]`, and `SqlDialectBase` / `ISqlDialect`.

## `IColumnNameResolver`

### Built-in Resolvers

| Resolver | `IsActive` | `TotalPurchasesUSD` |
|---|---|---|
| `SnakeCaseColumnNameResolver.Default` | `is_active` | `total_purchases_usd` |
| `VerbatimColumnNameResolver.Default` | `IsActive` | `TotalPurchasesUSD` |

### Zero-Reflection Source-Generated Resolver (`[SpecColumnResolver]`)

```csharp
using EricksonLopez.Specification;

// Usage:
var translator = new QuerySpecTranslator<Customer>("customers", CustomerColumns.Instance, schemaName: "sales");

[SpecColumnResolver(typeof(Customer), Convention = NamingConvention.SnakeCase)]
public partial class CustomerColumns
{
}
```

### Custom `IColumnNameResolver` Implementation

```csharp
public sealed class LegacyDbColumnNameResolver : IColumnNameResolver
{
    public string Resolve(string propertyName)
        => "TBL_COL_" + propertyName.ToUpperInvariant();
}
```

## Custom SQL Dialect (`SqlDialectBase`)

```csharp
public sealed class LegacyReportingDialect : SqlDialectBase
{
    public override string DialectName => "LegacyReporting";
    public override string ParameterPrefix => ":";

    public override string QuoteIdentifier(string identifier)
    {
        RejectNullCharacters(identifier, nameof(identifier));
        return $"\"{identifier.ToUpperInvariant().Replace("\"", "\"\"")}\"";
    }
}
```

## Running Example

See [Level8_Customization.cs](../../samples/Showcase/Levels/Level8_Customization.cs).
