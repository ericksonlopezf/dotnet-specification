# Benchmarks — EricksonLopez.Specification

> **Runtime**: .NET 10.0.16 (10.0.1626.57010), X64 RyuJIT x86-64-v4  
> **Benchmark Engine**: BenchmarkDotNet v0.16.0-preview.1 (`benchmarks/results/`)  
> **Environment**: Linux Ubuntu 26.04.1 LTS (Resolute Raccoon), Intel Xeon 6975P-C 3.26GHz, .NET SDK 10.0.405  
> **Status**: Committed Measurements (Release Build, ShortRun; Windows 11 `.NET 10.0.10` BDN `v0.14.0` artifacts also live in `BenchmarkDotNet.Artifacts/results/`)

---

## 1. Executive Performance Summary

| Metric | Result | Industry Context |
|---|---|---|
| **Specification Creation (`ToExpression`)** | **1,054.6 ns** / 2,152 B | **2.07×** vs raw manual lambda (510.5 ns / 800 B) due to descriptor & OTel init |
| **Binary Expression Composition (`And`)** | **210.1 ns** / 448 B | **1.63× faster** than manual AST lambda construction (341.8 ns / 560 B) |
| **In-Memory Interpreted Validation (AOT)** | **90.849 ns** / 96 B | **Zero dynamic IL compilation**; 100% Native AOT compatible |
| **Compiled Cached Validation (JIT)** | **118.889 ns** / 56 B | Instance-cached compiled delegate / structural cache hit |
| **Simple Spec → SQL Translation** | **423.2 ns** / 1.64 KB | Sub-microsecond parameter-bound AST rendering |
| **Complex Spec → SQL Translation** | **1,651.5 ns** / 4.1 KB | Multi-filter + sort + offset paging SQL generation |
| **`QuerySpec.Apply` LINQ Overhead** | **0.85×** vs Hand-Written LINQ | 743.5 μs vs 874.6 μs (72.94 KB vs 67.76 KB) |

---

## 2. Benchmark Suites & Measurements

### 2.1 — Specification Creation & Instantiation Cost

Compares creating a specification instance (`Specification<T>` or `Spec.For<T>`) versus raw manual lambda construction.

| Method | Mean | Ratio | Gen0 | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|---:|
| **Manual lambda** | 510.5 ns | 1.00 | 0.0095 | 800 B | 1.00 |
| **EricksonLopez: `Specification.ToExpression`** | **1,054.6 ns** | **2.07** | 0.0248 | **2,152 B** | **2.69** |
| **EricksonLopez: `Spec.For factory`** | **1,073.4 ns** | **2.10** | 0.0248 | **2,168 B** | **2.71** |

> **Key Takeaway**: Instantiating a specification incurs ~1.05–1.07 μs (2.15 KB) compared to a raw C# lambda (510.5 ns, 800 B) due to `Lazy<Expression>` descriptor initialization, parameter visitor setup, and OpenTelemetry counter recording (`SpecificationsCreated.Add(1)`). Specifications should be reused or registered as singletons in high-throughput hot paths.

---

### 2.2 — Expression Composition Performance

Compares combining two predicates (`c => c.IsActive` and `c => !c.IsDeleted`) via `ExpressionComposer.And` versus manual dynamic lambda construction.

| Method | Mean | Ratio | Gen0 | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|---:|
| **Manual: `x => left && right`** | 341.8 ns | 1.00 | 0.0067 | 560 B | 1.00 |
| **EricksonLopez: `ExpressionComposer.And`** | **210.1 ns** | **0.61** | **0.0052** | **448 B** | **0.80** |
| **EricksonLopez: 5-way `AND`** | 742.3 ns | 2.17 | 0.0200 | 1,736 B | 3.10 |

> **Key Takeaway**: `ExpressionComposer.And` outperforms manual lambda creation by **39% in time** and **20% in memory allocation** thanks to single-pass parameter rebinding via `ParameterReplacer`.

---

### 2.3 — Specification In-Memory Evaluation Performance

Evaluates a composite specification (`ActiveCustomerSpec.And(NotDeletedSpec)`) against a candidate object.

| Method | Mean | Ratio | Gen0 | Allocated | Alloc Ratio | Description |
|---|---:|---:|---:|---:|---:|---|
| **Manual delegate** | 1.366 ns | 1.00 | - | - | `NA` | Direct compiled C# delegate |
| **EricksonLopez: `IsSatisfiedBy` (interpreted)** | **90.849 ns** | **66.53** | 0.0011 | **96 B** | `NA` | **AOT-Safe (Zero IL emitted)** |
| **EricksonLopez: `IsSatisfiedBy` via compiled cache** | **118.889 ns** | **87.06** | 0.0006 | **56 B** | `NA` | JIT Cached Delegate |

*(Note: `Alloc Ratio` reports `NA` in BenchmarkDotNet because the `Manual delegate` baseline allocates `0 B`.)*

> **Key Takeaway**: In-memory interpreted evaluation executes in **90.849 nanoseconds** on Linux Xeon CI (`44.64 ns` on Windows 11 `.NET 10.0.10`), enabling sub-microsecond validation on Native AOT without `Expression.Compile()`. On standard JIT runtimes, `IsSatisfiedBy` uses an instance-cached compiled delegate, reserving `ExpressionInterpreter` for Native AOT environments where dynamic code generation is prohibited.

---

### 2.4 — SQL AST Translation & Rendering Performance

Measures translating a `QuerySpec<T>` into a SQL string and parameter dictionary for PostgreSQL (`PostgreSqlDialect`).

| Method | Mean | Gen0 | Allocated | Notes |
|---|---:|---:|---:|---|
| **EricksonLopez: Simple spec → SQL** | **423.2 ns** | 0.0200 | 1.64 KB | Single filter (`WHERE "is_active" = @p1`) |
| **EricksonLopez: Complex spec → SQL** | **1,651.5 ns** | 0.0496 | 4.1 KB | 3 filters + `ORDER BY` + `LIMIT/OFFSET` |

> **Key Takeaway**: Query translation to native SQL AST takes ~0.42–1.65 microseconds, negligible compared to database network round-trips (~1–5 ms).

---

### 2.5 — LINQ Provider Overhead (`QuerySpec.Apply`)

Measures applying a `QuerySpec<T>` with filtering, sorting, and paging against an `IQueryable<T>` data source of 1,000 entities.

| Method | Mean | Ratio | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|
| **Manual LINQ** | 874.6 μs | 1.00 | 67.76 KB | 1.00 |
| **EricksonLopez: `QuerySpec.Apply`** | **743.5 μs** | **0.85** | 72.94 KB | **1.08** |

---

### 2.6 — Span-Based Predicate Composition (`AndAll`)

Compares bulk composition of 5 predicates via `ReadOnlySpan` versus chained `.And()` calls.

| Method | Mean | Ratio | Gen0 | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|---:|
| **Chained `.And()` × 4** | 1.067 μs | 1.00 | 0.0229 | 1.94 KB | 1.00 |
| **`AndAll(ReadOnlySpan)` × 5** | **1.096 μs** | **1.03** | 0.0229 | 1.94 KB | **1.00** |
| **Chained `Spec.And()` × 4** | 3.095 μs | 2.90 | 0.0648 | 5.41 KB | 2.79 |

---

## 3. Reproduction Instructions

To run these benchmarks on your local machine:

```bash
# Build the benchmark project in Release mode
dotnet build benchmarks/EricksonLopez.Specification.Benchmarks/EricksonLopez.Specification.Benchmarks.csproj -c Release

# Execute all benchmark suites
dotnet run --project benchmarks/EricksonLopez.Specification.Benchmarks/EricksonLopez.Specification.Benchmarks.csproj -c Release -- --filter *
```
