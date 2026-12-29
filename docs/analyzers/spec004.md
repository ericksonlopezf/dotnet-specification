# SPEC004: QuerySpec has no Take limit — potential unbounded query

| Property | Value |
|---|---|
| **Rule ID** | `SPEC004` |
| **Category** | `Specification` |
| **Severity** | `Info` |
| **Enabled by default** | `true` |

## Cause

A `QuerySpec<T>` local variable is constructed and used for list retrieval without any `.Take(...)`, `.Page(...)`, `.SeekAfter(...)`, `.SeekBefore(...)`, or `.WithCursor(...)` bounding call in scope.

## Rule Description

Unbounded list queries can accidentally load entire database tables into memory under production data volumes. Queries passed exclusively to scalar/single-row operations (`CountAsync`, `AnyAsync`, `FirstOrDefaultAsync`, `SingleOrDefaultAsync`) are automatically exempted.

## How to Fix Violations

Add `.Take(limit)`, `.Page(page, pageSize)`, or keyset cursor pagination (`.SeekAfter(...)` / `.SeekBefore(...)`).

```csharp
var query = QuerySpec<Customer>.Empty
    .Where(c => c.IsActive)
    .OrderBy(c => c.Id)
    .Page(page: 1, pageSize: 50);
```
