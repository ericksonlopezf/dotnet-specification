# SPEC007: Expression contains non-translatable method call

| Property | Value |
|---|---|
| **Rule ID** | `SPEC007` |
| **Category** | `Specification` |
| **Severity** | `Warning` |
| **Enabled by default** | `true` |

## Cause

An expression tree inside `BuildExpression()`, `Spec.For(...)`, or `QuerySpec.Where(...)` calls an arbitrary C# or BCL method that SQL/LINQ providers cannot translate server-side (for example, custom C# helper methods, `Regex.IsMatch`, or `File.Exists`).

## Rule Description

Non-translatable method calls inside specification expression trees either throw translation exceptions at runtime or force client-side table evaluation. Built-in specification DSL methods (`MatchesFullText`, `Between`, `InRange`, `ContainedByRange`), standard string/math/date/collection operations, and `EF.Functions.*` are allowlisted.

## How to Fix Violations

Rewrite the predicate using translatable relational operators, pre-compute scalar inputs outside the lambda before constructing the specification, or suppress `SPEC007` when the specification is strictly intended for in-memory `IsSatisfiedBy` evaluation.
