# SPEC011: Legacy Ardalis.Specification usage detected

| Property | Value |
|---|---|
| **Rule ID** | `SPEC011` |
| **Category** | `Specification` |
| **Severity** | `Info` |
| **Enabled by default** | `true` |
| **Code fix available** | Yes (`ArdalisMigrationCodeFixProvider`, for pure `Query.Where(...)` specifications) |

## Cause

A class inherits from `Ardalis.Specification.Specification<T>`.

## Rule Description

`Ardalis.Specification` couples domain predicates with mutable query-builder state (`Query.Include`, `Query.OrderBy`, `Query.AsNoTracking`). `EricksonLopez.Specification` separates pure domain predicates (`Specification<T>`) from immutable application query descriptors (`QuerySpec<T>`).

## How to Fix Violations

For pure predicate specifications (`Query.Where(predicate)`), apply the built-in code fix to seal the class, switch to `using EricksonLopez.Specification;`, and emit `protected override Expression<Func<T, bool>> BuildExpression()`. Move persistence concerns (`OrderBy`, `Page`, `Select`, `TagWith`) to `QuerySpec<T>` in the application layer.
