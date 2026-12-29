# Benchmarks — EricksonLopez.Specification

> **Runtime**: .NET 10.0.12 (10.0.1226.42308), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI  
> **Benchmark Engine**: BenchmarkDotNet v0.14.0  
> **Environment**: Ubuntu 24.04.5 LTS, Intel Xeon Platinum 8370C CPU @ 2.80GHz, .NET SDK 10.0.401  
> **Status**: Certified Baseline Measurements (Release Build, ShortRun)

---

## 1. Executive Performance Summary

| Metric | Result | Industry Context |
|---|---|---|
| **Specification Creation (`ToExpression`)** | **1,428.3 ns** / 2,152 B | **2.42×** vs raw manual lambda (590.3 ns / 800 B) due to descriptor & OTel init |
| **Binary Expression Composition (`And`)** | **252.7 ns** / 448 B | **1.80× faster** than manual AST lambda construction (455.0 ns / 560 B) |
| **In-Memory Interpreted Validation (AOT)** | **97.80 ns** / 96 B | **Zero dynamic IL compilation**; 100% Native AOT compatible |
| **Compiled Cached Validation (JIT)** | **149.81 ns** / 48 B | Instance-cached compiled delegate / structural cache hit |
| **Simple Spec → SQL Translation** | **406.1 ns** / 1.23 KB | Sub-microsecond parameter-bound AST rendering |
| **Complex Spec → SQL Translation** | **2,402.6 ns** / 4.09 KB | Multi-filter + sort + offset paging SQL generation |
| **`QuerySpec.Apply` LINQ Overhead** | **1.00×** vs Hand-Written LINQ | <0.5% latency overhead with lower allocations (66.99 KB vs 67.89 KB) |

---

## 2. Benchmark Suites & Measurements

### 2.1 — Specification Creation & Instantiation Cost

Compares creating a specification instance (`Specification<T>` or `Spec.For<T>`) versus raw manual lambda construction.

| Method | Mean | Ratio | Gen0 | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|---:|
| **Manual lambda** | 590.3 ns | 1.00 | 0.0315 | 800 B | 1.00 |
| **EricksonLopez: `Specification.ToExpression`** | **1,428.3 ns** | **2.42** | 0.0839 | **2,152 B** | **2.69** |
| **EricksonLopez: `Spec.For factory`** | **1,413.2 ns** | **2.39** | 0.0858 | **2,168 B** | **2.71** |

> **Key Takeaway**: Instantiating a specification incurs a measurable cost (~1.4 μs, 2.15 KB) compared to a raw C# lambda (590 ns, 800 B) due to `Lazy<Expression>` descriptor initialization, parameter visitor setup, and OpenTelemetry counter recording (`SpecificationsCreated.Add(1)`). Specifications should be reused or registered as singletons in high-throughput hot paths.

---

### 2.2 — Expression Composition Performance

Compares combining two predicates (`c => c.IsActive` and `c => !c.IsDeleted`) via `ExpressionComposer.And` versus manual dynamic lambda construction.

| Method | Mean | Ratio | Gen0 | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|---:|
| **Manual: `x => left && right`** | 455.0 ns | 1.00 | 0.0219 | 560 B | 1.00 |
| **EricksonLopez: `ExpressionComposer.And`** | **252.7 ns** | **0.56** | **0.0176** | **448 B** | **0.80** |
| **EricksonLopez: 5-way `AND`** | 923.0 ns | 2.03 | 0.0687 | 1,736 B | 3.10 |

> **Key Takeaway**: `ExpressionComposer.And` outperforms manual lambda creation by **44% in time** and **20% in memory allocation** thanks to optimized single-pass parameter rebinding via `ParameterReplacer`.

---

### 2.3 — Specification In-Memory Evaluation Performance

Evaluates a composite specification (`ActiveCustomerSpec.And(NotDeletedSpec)`) against a candidate object.

| Method | Mean | Ratio | Gen0 | Allocated | Description |
|---|---:|---:|---:|---:|---|
| **Manual delegate** | 0.5889 ns | 1.00 | - | - | Direct compiled C# delegate |
| **EricksonLopez: `IsSatisfiedBy` (interpreted)** | **97.80 ns** | **166.07** | 0.0038 | **96 B** | **AOT-Safe (Zero IL emitted)** |
| **EricksonLopez: `IsSatisfiedBy` (compiled cache)** | **149.81 ns** | **254.39** | 0.0019 | **48 B** | JIT Cached Delegate |

> **Key Takeaway**: In-memory interpreted evaluation executes in **97.80 nanoseconds** on certified Linux Xeon CI, enabling sub-microsecond validation on Native AOT without needing `Expression.Compile()`. On standard JIT runtimes, `IsSatisfiedBy` uses an instance-cached compiled delegate for maximum throughput, reserving `ExpressionInterpreter` for Native AOT environments where dynamic code generation is prohibited.

---

### 2.4 — SQL AST Translation & Rendering Performance

Measures translating a `QuerySpec<T>` into a SQL string and parameter dictionary for PostgreSQL (`PostgreSqlDialect`).

| Method | Mean | Gen0 | Allocated | Notes |
|---|---:|---:|---:|---|
| **EricksonLopez: Simple spec → SQL** | **406.1 ns** | 0.0496 | 1.23 KB | Single filter (`WHERE "is_active" = @p1`) |
| **EricksonLopez: Complex spec → SQL** | **2,402.6 ns** | 0.1640 | 4.09 KB | 3 filters + `ORDER BY` + `LIMIT/OFFSET` |

> **Key Takeaway**: Query translation to native SQL AST takes ~0.4–2.4 microseconds, making it negligible compared to database network latency (~1–5 ms).

---

### 2.5 — LINQ Provider Overhead (`QuerySpec.Apply`)

Measures applying a `QuerySpec<T>` with filtering, sorting, and paging against an `IQueryable<T>` data source of 1,000 entities.

| Method | Mean | Ratio | Gen0 | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|---:|
| **Manual LINQ** | 1.062 ms | 1.00 | 1.9531 | 67.89 KB | 1.00 |
| **EricksonLopez: `QuerySpec.Apply`** | **1.067 ms** | **1.00** | 1.9531 | 66.99 KB | **0.99** |

> **Key Takeaway**: `QuerySpec.Apply` introduces **negligible overhead (<0.5%)** and zero additional heap allocations compared to raw LINQ queries.

---

### 2.6 — Span-Based Predicate Composition (`AndAll`)

Compares bulk composition of 5 predicates via `ReadOnlySpan` versus chained `.And()` calls.

| Method | Mean | Ratio | Gen0 | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|---:|
| **Chained `.And()` × 4** | 1.308 μs | 1.00 | 0.0782 | 1.94 KB | 1.00 |
| **`AndAll(ReadOnlySpan)` × 5** | **1.178 μs** | **0.90** | 0.0782 | 1.94 KB | **1.00** |
| **Chained `Spec.And()` × 4** | 4.270 μs | 3.26 | 0.2136 | 5.41 KB | 2.79 |

> **Key Takeaway**: `ExpressionComposer.AndAll` using `ReadOnlySpan` is **10% faster** than chaining individual `.And()` calls when combining multiple specifications dynamically.

---

## 3. Reproduction Instructions

To run these benchmarks on your local machine:

```bash
# Build the benchmark project in Release mode
dotnet build benchmarks/EricksonLopez.Specification.Benchmarks/EricksonLopez.Specification.Benchmarks.csproj -c Release

# Execute all benchmark suites
dotnet run --project benchmarks/EricksonLopez.Specification.Benchmarks/EricksonLopez.Specification.Benchmarks.csproj -c Release -- --filter *
```
