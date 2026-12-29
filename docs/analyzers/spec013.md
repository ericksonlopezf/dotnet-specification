# SPEC013: Unparenthesized mixed '&' and '|' specification composition

| Property | Value |
|---|---|
| **Rule ID** | `SPEC013` |
| **Category** | `Specification` |
| **Severity** | `Warning` |
| **Enabled by default** | `true` |

## Cause

Bitwise `&` and `|` operators are mixed without explicit parentheses on `Specification<T>` operands (for example, `specA | specB & specC`).

## Rule Description

In C#, `&` binds tighter than `|`, so `specA | specB & specC` is parsed as `specA | (specB & specC)` rather than `(specA | specB) & specC`. Explicit parentheses or fluent `.And(...)` / `.Or(...)` calls eliminate precedence ambiguity.

## How to Fix Violations

Wrap sub-expressions in parentheses (`(specA | specB) & specC` or `specA | (specB & specC)`) or use `.And(...)` and `.Or(...)`.
