# SPEC012: Specification evaluated directly as boolean condition

| Property | Value |
|---|---|
| **Rule ID** | `SPEC012` |
| **Category** | `Specification` |
| **Severity** | `Warning` |
| **Enabled by default** | `true` |

## Cause

A `Specification<T>` instance is used directly as the condition of an `if`, `while`, `do`, `for`, or ternary `?:` expression (for example, `if (activeSpec)`).

## Rule Description

`Specification<T>` defines `operator true` and `operator false` returning `false` solely so C# rejects short-circuit `&&` and `||` on specification objects. Evaluating `if (spec)` without a candidate entity always takes the `false` branch.

## How to Fix Violations

Evaluate the specification against a candidate entity via `if (activeSpec.IsSatisfiedBy(customer))`.
