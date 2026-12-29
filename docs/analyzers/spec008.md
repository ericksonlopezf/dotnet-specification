# SPEC008: Infrastructure service injected into domain specification constructor

| Property | Value |
|---|---|
| **Rule ID** | `SPEC008` |
| **Category** | `Specification` |
| **Severity** | `Warning` |
| **Enabled by default** | `true` |

## Cause

A `Specification<T>` constructor accepts an infrastructure or application service dependency (`DbContext`, `IDbConnection`, `HttpClient`, `ILogger`, `IServiceProvider`, `*Repository`, `*Service`, etc.).

## Rule Description

Domain specifications must remain pure, synchronous, deterministic predicates over resolved values and domain value objects. Injecting repositories, database contexts, or I/O services into a specification breaks Clean Architecture boundaries and makes `BuildExpression()` untranslatable to SQL.

## How to Fix Violations

Resolve external data in the application handler or domain service before instantiating the specification, and pass only immutable values or domain value objects to the specification constructor.
