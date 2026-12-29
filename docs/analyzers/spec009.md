# SPEC009: Async lambda or await expression inside BuildExpression

| Property | Value |
|---|---|
| **Rule ID** | `SPEC009` |
| **Category** | `Specification` |
| **Severity** | `Error` |
| **Enabled by default** | `true` |

## Cause

An `async` lambda, `await` expression, or synchronous task-blocking call (`Task.Result`, `Task.Wait()`, `.GetAwaiter().GetResult()`) appears inside `BuildExpression()`, `Spec.For(...)`, or `QuerySpec.Where(...)`.

## Rule Description

C# expression trees (`Expression<Func<T, bool>>`) cannot represent `async`/`await`, and sync-over-async calls inside expression trees cause thread-pool starvation, deadlocks, and runtime SQL translation failures.

## How to Fix Violations

Await asynchronous values in the calling application service or query handler first, then pass the resolved value into the specification constructor or `Spec.For(...)` predicate.
