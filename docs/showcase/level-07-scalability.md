# Level 07: Scalability and Performance — Expression Engine

## Overview

Level 7 demonstrates the public expression composition, caching, interpretation, and OpenTelemetry observability APIs.

## Core Engine Capabilities

### `ExpressionComposer`
Composes predicate expressions via single-pass parameter rebinding without `Expression.Invoke`, and builds balanced $O(\log_2 N)$ trees for bulk spans:

```csharp
var and = ExpressionComposer.And(expr1, expr2);
var or = ExpressionComposer.Or(expr1, expr2);
var not = ExpressionComposer.Not(expr1);
var andAll = ExpressionComposer.AndAll<Customer>(predicates.AsSpan());
var orAny = ExpressionComposer.OrAny<Customer>(predicates.AsSpan());
```

### `ExpressionCompilationCache` (JIT) & `ExpressionInterpreter` (Native AOT)
`ExpressionCompilationCache` caches compiled delegates using lexical De Bruijn structural equality and closure constant extraction (`Capacity` default `512`). `ExpressionInterpreter` evaluates expression trees in memory without runtime IL generation:

```csharp
var compiled = ExpressionCompilationCache.GetOrCompile(expr);
bool interpreted = ExpressionInterpreter.Evaluate(expr, candidate);
```

### `QueryPlanCache` (SQL Translation)
Caches translated SQL filter ASTs in a thread-safe bounded LRU cache (`Capacity` default `512`), keyed by expression parameter-shape, table name, and `IColumnNameResolver`:

```csharp
int cachedPlans = QueryPlanCache.Count;
```

### `SpecificationDiagnostics` (OpenTelemetry)

```csharp
using var activity = SpecificationDiagnostics.ActivitySource.StartActivity("EvaluateOrderRules");
```

## Running Example

See [Level7_Scalability.cs](../../samples/Showcase/Levels/Level7_Scalability.cs).
