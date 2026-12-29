# SPEC005: QuerySpec has ordering but no pagination

| Property | Value |
|---|---|
| **Rule ID** | `SPEC005` |
| **Category** | `Specification` |
| **Severity** | `Info` |
| **Enabled by default** | `false` |

## Cause

A `QuerySpec<T>` local variable applies ordering (`OrderBy`, `OrderByDescending`, `ThenBy`, `ThenByDescending`) without any pagination or row limit in scope.

## Rule Description

Sorting unpaginated result sets forces the database engine to materialize and sort every matching row before streaming results. Enable this opt-in rule via `.editorconfig` (`dotnet_diagnostic.SPEC005.severity = warning`) in high-volume services.

## How to Fix Violations

Pair ordering clauses with `.Page(...)`, `.Take(...)`, or keyset pagination (`.SeekAfter(...)` / `.SeekBefore(...)`).
