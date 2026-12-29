# EricksonLopez.Specification

High-performance, composable, NativeAOT-first Specification Pattern and SQL AST translation ecosystem for modern .NET.

[![CI](https://img.shields.io/github/actions/workflow/status/ericksonlopezf/dotnet-specification/ci.yml?branch=main&style=for-the-badge&logo=githubactions&logoColor=white&label=CI)](https://github.com/ericksonlopezf/dotnet-specification/actions)
[![Coverage](https://img.shields.io/codecov/c/github/ericksonlopezf/dotnet-specification?style=for-the-badge&logo=codecov&logoColor=white)](https://codecov.io/gh/ericksonlopezf/dotnet-specification)
[![Quality Gate](https://img.shields.io/sonar/quality_gate/ericksonlopezf_dotnet-specification?server=https%3A%2F%2Fsonarcloud.io&style=for-the-badge&logo=sonarcloud&logoColor=white)](https://sonarcloud.io/summary/new_code?id=ericksonlopezf_dotnet-specification)
[![Mutation Score](https://img.shields.io/badge/Mutation_Score-95%25_Gate-brightgreen?style=for-the-badge&logo=stryker&logoColor=white)](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/build-and-ci.md)
[![NativeAOT](https://img.shields.io/badge/NativeAOT-Core_Full_%7C_Partial_Adapters-brightgreen?style=for-the-badge)](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/aot.md)
[![Analyzers](https://img.shields.io/badge/Roslyn_Analyzers-SPEC001--SPEC013-blue?style=for-the-badge)](https://github.com/ericksonlopezf/dotnet-specification/tree/main/docs/analyzers)
[![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification?style=for-the-badge&logo=nuget&logoColor=white&color=512BD4)](https://www.nuget.org/packages/EricksonLopez.Specification)
[![NuGet Downloads](https://img.shields.io/nuget/dt/EricksonLopez.Specification?style=for-the-badge&logo=nuget&logoColor=white&color=004880)](https://www.nuget.org/packages/EricksonLopez.Specification)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg?style=for-the-badge)](https://github.com/ericksonlopezf/dotnet-specification/blob/main/LICENSE)
[![.NET 10 LTS](https://img.shields.io/badge/.NET_10_LTS-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)

---

**EricksonLopez.Specification** is an **AOT-first**, provider-agnostic **Specification Pattern** and **SQL AST translation engine** targeting **.NET 10 LTS** (`net10.0`, with `netstandard2.0` Roslyn analyzers and source generators). Engineered for strict Domain-Driven Design (DDD) layering, it eliminates runtime code generation crashes under NativeAOT via a dedicated in-memory AST interpreter (`ExpressionInterpreter`), translates LINQ expressions directly into parameterized SQL across 6 database dialects without ORM dependencies for Dapper, and enforces immutability, thread-safety, and domain purity at compile time through 13 custom Roslyn analyzers.

---

## Table of Contents

- [What Problem It Solves](#-what-problem-it-solves)
- [Key Features](#-key-features)
- [Ecosystem](#-ecosystem)
- [Documentation](#-documentation)
  - [Step-by-Step Interactive Showcase (Levels 00 to 11)](#-step-by-step-interactive-showcase-levels-00-to-11)
  - [Technical Reference & Architecture Guides](#-technical-reference--architecture-guides)
- [Installation](#-installation)
- [Quick Start](#-quick-start)
  - [1. Define a Pure Domain Specification](#1-define-a-pure-domain-specification)
  - [2. In-Memory Evaluation & Composition (AOT-Safe)](#2-in-memory-evaluation--composition-aot-safe)
  - [3. Build an Immutable Query Descriptor (Application Layer)](#3-build-an-immutable-query-descriptor-application-layer)
  - [4. Execute via Entity Framework Core (LINQ Adapter)](#4-execute-via-entity-framework-core-linq-adapter)
  - [5. Execute via Dapper (Direct Parameterized SQL Generation)](#5-execute-via-dapper-direct-parameterized-sql-generation)
- [Core Use Cases](#-core-use-cases)
  - [Use Case 1: Clean Architecture / CQRS Query Handler with Repository Pattern](#use-case-1-clean-architecture--cqrs-query-handler-with-repository-pattern)
  - [Use Case 2: Multi-Step Domain Rule Composition with Short-Circuiting](#use-case-2-multi-step-domain-rule-composition-with-short-circuiting)
  - [Use Case 3: Keyset / Cursor Pagination on High-Volume Datasets](#use-case-3-keyset--cursor-pagination-on-high-volume-datasets)
  - [Use Case 4: NativeAOT Microservices with Interpreted Validation](#use-case-4-nativeaot-microservices-with-interpreted-validation)
  - [Use Case 5: Multi-Dialect SQL Generation for Dapper & Raw ADO.NET](#use-case-5-multi-dialect-sql-generation-for-dapper--raw-adonet)
  - [Use Case 6: Functional Result Queries with EricksonLopez.Result](#use-case-6-functional-result-queries-with-ericksonlopezresult)
- [Configuration & Integrations](#-configuration--integrations)
  - [Entity Framework Core & Dependency Injection](#entity-framework-core--dependency-injection)
  - [Dapper & Dialect Configuration](#dapper--dialect-configuration)
  - [MongoDB Driver Integration](#mongodb-driver-integration)
  - [OpenTelemetry Metrics & Diagnostics](#opentelemetry-metrics--diagnostics)
  - [Compile-Time Roslyn Analyzers (SPEC001-SPEC013)](#compile-time-roslyn-analyzers-spec001-spec013)
- [Testing & Quality](#-testing--quality)
  - [In-Memory Unit Testing](#in-memory-unit-testing)
  - [SQL Translation Snapshot Verification](#sql-translation-snapshot-verification)
  - [Verification & Quality Gates](#verification--quality-gates)
- [Performance Benchmarks](#-performance-benchmarks)
  - [Specification Creation & Instantiation Cost](#specification-creation--instantiation-cost)
  - [Primary Operations & Composition](#primary-operations--composition)
  - [In-Memory Evaluation Benchmark (AOT vs JIT)](#in-memory-evaluation-benchmark-aot-vs-jit)
  - [SQL AST Translation Benchmark](#sql-ast-translation-benchmark)
  - [LINQ Provider Overhead (QuerySpec.Apply)](#linq-provider-overhead-queryspecapply)
  - [Span-Based Bulk Predicate Composition (AndAll)](#span-based-bulk-predicate-composition-andall)
- [Compatibility & Technical Matrix](#-compatibility--technical-matrix)
  - [Runtime & Target Framework Matrix](#runtime--target-framework-matrix)
  - [SQL Dialects Feature Matrix](#sql-dialects-feature-matrix)
- [Architecture & Design Principles](#-architecture--design-principles)
  - [System Flow & Layer Boundaries](#system-flow--layer-boundaries)
  - [Expression Lifecycle State Machine](#expression-lifecycle-state-machine)
- [Best Practices & Anti-Patterns](#-best-practices--anti-patterns)
- [Troubleshooting & Common Pitfalls](#-troubleshooting--common-pitfalls)
- [Part of the EricksonLopez Ecosystem](#-part-of-the-ericksonlopez-ecosystem)
- [Contributing](#-contributing)
- [License](#-license)

---

## 🎯 What Problem It Solves

### The Pain Points of Traditional Specification Libraries

1. **NativeAOT Runtime Failures & Dynamic Code Crashes**: Traditional libraries rely heavily on `Expression.Compile()` or runtime IL generation (`System.Reflection.Emit`) for in-memory predicate evaluation. Under NativeAOT or trimmed deployments, these dynamic paths throw runtime exceptions or fail trimming verification.
2. **ORM Coupling & Architectural Leakage in Domain Layers**: Legacy implementations bundle ORM concepts (`Include`, `ThenInclude`, `AsNoTracking`, split queries) directly into domain specification base classes. This violates Clean Architecture principles, pollutes domain entities with infrastructure details, and makes domain logic unusable outside Entity Framework.
3. **Lack of Provider-Agnostic SQL Generation for Micro-ORMs**: Developers wanting high performance with Dapper or raw ADO.NET are forced to manually write string-based SQL queries, discarding domain specifications and introducing SQL injection vulnerabilities and maintainability nightmares.
4. **Mutable State & `Expression.Invoke` Provider Failures**: Combining expressions using `Expression.Invoke` breaks query translation in EF Core, Cosmos DB, and LINQ providers, requiring fragile third-party extensions like LinqKit that fail NativeAOT trimming.

### How EricksonLopez.Specification Solves This

- **Dual-Engine Architecture (100% NativeAOT Safe)**: Features a dedicated `ExpressionInterpreter` that evaluates expression ASTs in memory in **97.80 nanoseconds** (certified Linux Xeon CI) without emitting dynamic IL, while preserving an opt-in structural JIT cache (`ExpressionCompilationCache`) for standard runtimes.
- **Strict DDD Layer Separation**: Domain specifications (`Specification<T>`) are strictly pure predicate expressions. Query concerns (sorting, keyset pagination, projection, tracking hints) are isolated in the Application layer via immutable value descriptors (`QuerySpec<T>`).
- **Direct AST-to-SQL Translation**: Translates expression trees into parameterized SQL AST models (`QueryModel`) and renders them across 6 production dialects (**PostgreSQL, SQL Server, MySQL, MariaDB, SQLite, Oracle**) for zero-overhead Dapper execution.
- **Parameter Rebinding without `Expression.Invoke`**: The internal `ParameterReplacer` and `ExpressionComposer` rewrite expression parameters in a single pass, guaranteeing 100% compatibility with LINQ providers and SQL translators.
- **Compile-Time Architecture Governance**: 13 custom Roslyn Analyzers (`SPEC001`–`SPEC013`) and incremental source generation (`SPEC100`) flag mutable specifications, boolean-context bugs, unparenthesized bitwise precedence, missing pagination, untranslatable methods, and legacy Ardalis patterns during compilation.

---

## ⚡ Key Features

- 🚀 **NativeAOT & Trimming First**: Fully verified under the .NET 10 NativeAOT compiler with explicit BCL linker attributes and zero dynamic IL emission on hot paths.
- 🗄️ **Multi-Dialect SQL Generation**: Native parameterized AST rendering for PostgreSQL, SQL Server (`MsSql`), MySQL, MariaDB, SQLite, and Oracle Database without ORM dependencies.
- 🧱 **Strict DDD Clean Architecture**: Pure domain rules in `Specification<T>`, immutable query descriptors in `QuerySpec<T>`, and repository adapters in Infrastructure.
- ⚡ **Low Allocations & Bounded Memory**: Bounded LRU query plan caching (`QueryPlanCache`), structural expression equality caching (`ExpressionCompilationCache`), and `ReadOnlySpan<T>` bulk composition (`Spec.All` / `Spec.Any` / `AndAll` / `OrAny`).
- 🔍 **Keyset & Offset Pagination**: First-class support for both high-throughput deterministic keyset seek (`SeekAfter` / `SeekBefore`) and classic offset pagination (`Page` / `Skip` / `Take`).
- 🛡️ **Compile-Time Roslyn Governance**: 13 analyzers (`SPEC001`–`SPEC013`) with automated CodeFix providers to prevent architectural drift and maintain strict domain purity.
- 📊 **Enterprise Observability**: Integrated OpenTelemetry `ActivitySource` and `Meter` instruments tracking specification evaluations, compositions, and SQL translations.

---

## 📦 Ecosystem

The `EricksonLopez.Specification` ecosystem is organized into modular, fine-grained packages following strict Clean Architecture boundaries:

| Package | Version | Description |
|---|---|---|
| [`EricksonLopez.Specification.Abstractions`](https://www.nuget.org/packages/EricksonLopez.Specification.Abstractions) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.Abstractions?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.Abstractions) | Core contracts: `ISpecification<T>`, `QuerySpec<T>`, `IReadRepository<T>`, `OrderClause<T>` |
| [`EricksonLopez.Specification`](https://www.nuget.org/packages/EricksonLopez.Specification) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification) | Core engine: `Specification<T>`, `Spec` factory, `ExpressionComposer`, `ExpressionInterpreter` (AOT), `ExpressionCompilationCache`, `SpecificationDiagnostics` |
| [`EricksonLopez.Specification.Linq`](https://www.nuget.org/packages/EricksonLopez.Specification.Linq) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.Linq?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.Linq) | LINQ provider adapter for `IQueryable<T>.Apply(querySpec)`, `Any(spec)`, and `Count(spec)` |
| [`EricksonLopez.Specification.Sql`](https://www.nuget.org/packages/EricksonLopez.Specification.Sql) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.Sql?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.Sql) | AST-based Expression-to-SQL translator (`QuerySpecTranslator<T>`), `QueryModel`, `ISqlDialect`, bounded `QueryPlanCache` |
| [`EricksonLopez.Specification.PostgreSql`](https://www.nuget.org/packages/EricksonLopez.Specification.PostgreSql) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.PostgreSql?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.PostgreSql) | PostgreSQL dialect (`PostgreSqlDialect`: double quotes, `@pn` parameters, `= ANY(@p)`, `LIMIT/OFFSET`, `tsvector`/`plainto_tsquery`) |
| [`EricksonLopez.Specification.MsSql`](https://www.nuget.org/packages/EricksonLopez.Specification.MsSql) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.MsSql?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.MsSql) | Microsoft SQL Server dialect (`MsSqlDialect`: bracket quoting, `@pn` parameters, `TOP N`, `OFFSET...FETCH`) |
| [`EricksonLopez.Specification.MySql`](https://www.nuget.org/packages/EricksonLopez.Specification.MySql) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.MySql?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.MySql) | MySQL dialect (`MySqlDialect`: backtick quoting, `@pn` parameters, `LIMIT/OFFSET`, expanded `IN`) |
| [`EricksonLopez.Specification.MariaDb`](https://www.nuget.org/packages/EricksonLopez.Specification.MariaDb) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.MariaDb?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.MariaDb) | MariaDB dialect (`MariaDbDialect`: backtick quoting, `@pn` parameters, `LIMIT/OFFSET`, expanded `IN`) |
| [`EricksonLopez.Specification.Sqlite`](https://www.nuget.org/packages/EricksonLopez.Specification.Sqlite) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.Sqlite?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.Sqlite) | SQLite dialect (`SqliteDialect`: double quote quoting, `@pn` parameters, `LIMIT/OFFSET`) |
| [`EricksonLopez.Specification.Oracle`](https://www.nuget.org/packages/EricksonLopez.Specification.Oracle) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.Oracle?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.Oracle) | Oracle Database dialect (`OracleDialect`: double quotes, `:pn` positional parameters, `OFFSET...FETCH`) |
| [`EricksonLopez.Specification.Dapper`](https://www.nuget.org/packages/EricksonLopez.Specification.Dapper) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.Dapper?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.Dapper) | High-performance Dapper extension methods over `IDbConnection` (`QueryAsync`, `CountAsync`, `AnyAsync`) |
| [`EricksonLopez.Specification.EntityFrameworkCore`](https://www.nuget.org/packages/EricksonLopez.Specification.EntityFrameworkCore) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.EntityFrameworkCore?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.EntityFrameworkCore) | Entity Framework Core `EfReadRepository<T>` implementation, evaluators, and DI extensions |
| [`EricksonLopez.Specification.MongoDB`](https://www.nuget.org/packages/EricksonLopez.Specification.MongoDB) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.MongoDB?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.MongoDB) | MongoDB C# Driver v3 integration (`MongoSpecificationEvaluator`, `MongoReadRepository<T>`, `MongoSpecificationExtensions`) |
| [`EricksonLopez.Specification.DapperExtensions`](https://www.nuget.org/packages/EricksonLopez.Specification.DapperExtensions) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.DapperExtensions?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.DapperExtensions) | Execution adapter via `SpecificationDapperExtensions` over Unit-of-Work & session tracking |
| [`EricksonLopez.Specification.Result`](https://www.nuget.org/packages/EricksonLopez.Specification.Result) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.Result?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.Result) | Functional `Result<T>` query extensions over `IReadRepository<T>` using `EricksonLopez.Result` |
| [`EricksonLopez.Specification.Analyzers`](https://www.nuget.org/packages/EricksonLopez.Specification.Analyzers) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.Analyzers?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.Analyzers) | Roslyn diagnostic analyzers `SPEC001`–`SPEC013` & automated CodeFix providers |
| [`EricksonLopez.Specification.Generators`](https://www.nuget.org/packages/EricksonLopez.Specification.Generators) | [![NuGet](https://img.shields.io/nuget/v/EricksonLopez.Specification.Generators?style=flat-square)](https://www.nuget.org/packages/EricksonLopez.Specification.Generators) | Roslyn source generator for zero-reflection column resolvers (`[SpecColumnResolver]`) and ordering helpers |

---

## 📚 Documentation

- 🌐 **Official Library Landing:** [https://ericksonlopez.dev/libraries/specification/](https://ericksonlopez.dev/libraries/specification/)
- 📖 **Official Documentation Portal:** [https://ericksonlopez.dev/docs/specification/](https://ericksonlopez.dev/docs/specification/)
- 🧩 **Interactive API Reference:** [https://ericksonlopez.dev/api-reference/specification/](https://ericksonlopez.dev/api-reference/specification/)
- 📂 **GitHub Documentation Hub:** [https://github.com/ericksonlopezf/dotnet-specification/tree/main/docs](https://github.com/ericksonlopezf/dotnet-specification/tree/main/docs)

### 🎓 Step-by-Step Interactive Showcase (Levels 00 to 11)

Explore progressive runnable showcase levels located in the sample harness (`--all` / `-a` for non-interactive CI execution):

| Level | Topic | Description |
|---|---|---|
| [**Level 00**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/level-00-introduction.md) | **Architecture & Conceptual Foundations** | Pure DDD specification principles, expression tree encapsulation, and boundary invariants ([Source](https://github.com/ericksonlopezf/dotnet-specification/blob/main/samples/Showcase/Levels/Level0_Conceptual.cs)) |
| [**Level 01**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/level-01-specification-composition.md) | **Quick Start & Domain Primitives** | Sealed specifications, `Spec.For<T>`, `Spec.True<T>`, and in-memory AOT evaluation ([Source](https://github.com/ericksonlopezf/dotnet-specification/blob/main/samples/Showcase/Levels/Level1_QuickStart.cs)) |
| [**Level 02**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/level-02-expression-compilation-and-evaluators.md) | **Configuration & AOT Serialization** | Configuring `QuerySpec<T>`, keyset cursors, projections, and Native AOT `JsonSerializerContext` ([Source](https://github.com/ericksonlopezf/dotnet-specification/blob/main/samples/Showcase/Levels/Level2_Configuration.cs)) |
| [**Level 03**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/level-03-zero-allocation-aot.md) | **Real-World Enterprise Use Cases** | LINQ integration, compound domain rules, and in-memory evaluation ([Source](https://github.com/ericksonlopezf/dotnet-specification/blob/main/samples/Showcase/Levels/Level3_RealUseCases.cs)) |
| [**Level 04**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/level-04-advanced-integration.md) | **SQL AST, Generators & 6 Dialects** | `QuerySpecTranslator<T>`, 6 SQL dialects, `[Spec]`/`[SpecColumnResolver]`, and `SPEC001`–`SPEC013` ([Source](https://github.com/ericksonlopezf/dotnet-specification/blob/main/samples/Showcase/Levels/Level4_AdvancedIntegration.cs)) |
| [**Level 05**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/level-05-processing.md) | **Processing & Batch Concurrency** | Batch pagination, conditional `Spec.True`/`Spec.False`, and thread safety ([Source](https://github.com/ericksonlopezf/dotnet-specification/blob/main/samples/Showcase/Levels/Level5_Processing.cs)) |
| [**Level 06**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/level-06-error-handling.md) | **Error Handling & Result Pattern** | Guard validation, translator limits, and `ReadRepositoryResultExtensions` ([Source](https://github.com/ericksonlopezf/dotnet-specification/blob/main/samples/Showcase/Levels/Level6_ErrorHandling.cs)) |
| [**Level 07**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/level-07-scalability.md) | **Scalability & AST Engine** | `ExpressionCompilationCache`, `ExpressionInterpreter`, `ExpressionComposer`, and OpenTelemetry ([Source](https://github.com/ericksonlopezf/dotnet-specification/blob/main/samples/Showcase/Levels/Level7_Scalability.cs)) |
| [**Level 08**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/level-08-customization.md) | **Customization & Custom Resolvers** | Custom `IColumnNameResolver`, `[SpecColumnResolver]`, and `SqlDialectBase` ([Source](https://github.com/ericksonlopezf/dotnet-specification/blob/main/samples/Showcase/Levels/Level8_Customization.cs)) |
| [**Level 09**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/level-09-official-extensions.md) | **Ecosystem Extensions** | Dapper, AOT `SqlConnectionExtensions`, `IUnitOfWork`, EF Core, and MongoDB ([Source](https://github.com/ericksonlopezf/dotnet-specification/blob/main/samples/Showcase/Levels/Level9_Extensions.cs)) |
| [**Level 10**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/level-10-enterprise-architecture.md) | **Enterprise Architecture & Domain Isolation** | Strict Clean Architecture layer isolation and `IReadRepository<T>` CQRS patterns ([Source](https://github.com/ericksonlopezf/dotnet-specification/blob/main/samples/Showcase/Levels/Level10_EnterpriseArchitecture.cs)) |
| [**Level 11**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/level-11-api-coverage-gate.md) | **Comprehensive Public API Coverage Gate** | Secondary overloads, companion factories, SQL AST nodes, and full adapter gate ([Source](https://github.com/ericksonlopezf/dotnet-specification/blob/main/samples/Showcase/Levels/Level11_ApiCoverageGate.cs)) |

### 📖 Technical Reference & Architecture Guides

- [**Quick Start Guide**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/quick-start.md) — 5-minute setup for Domain specifications, `QuerySpec<T>`, and LINQ/EF Core.
- [**Getting Started Guide**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/getting-started.md) — Clean Architecture layering, DI registration, and OpenTelemetry observability.
- [**Public API Inventory**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/api-inventory.md) — Exhaustive 9-column AST-derived inventory across all 17 `src/` packages.
- [**Functional Map & Invariant Model**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/showcase/functional-map.md) — Archetype I transition contracts and 5 formal invariant axes.
- [**Architecture & Design**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/architecture.md) — Clean Architecture package graph, Mermaid 12 diagrams, and AOT policy.
- [**System Overview Blueprint**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/system-overview.md) — Comprehensive architectural blueprint, state machine, and package class diagrams.
- [**API Reference**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/api-reference.md) — Microsoft Learn-style 12-section documentation for public contracts.
- [**Enterprise Cookbook & Recipes**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/cookbook.md) — Production-ready recipes for DDD, EF Core, Dapper, NativeAOT, MongoDB, and `Result`.
- [**Architectural Decision Records (ADRs)**](https://github.com/ericksonlopezf/dotnet-specification/tree/main/docs/adr) — 29 official ADRs (`adr-001`–`adr-028` + `reject-003`) documenting design rationale and boundaries.
- [**Features & Technical Matrix**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/features.md) — Detailed feature classification, tier boundaries, and verified competitor comparisons.
- [**NativeAOT & Trimming Guide**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/aot.md) — Linker attributes, AST interpreter node support, and zero-dynamic-code deployment rules.
- [**Performance & Allocation Guide**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/performance.md) — Three-tier performance model, heap allocation targets, and anti-patterns.
- [**Verified Performance Benchmarks**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/benchmarks.md) — BenchmarkDotNet suite results across expression composition, in-memory validation, and SQL translation.
- [**Best Practices & Anti-Patterns**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/best-practices.md) — Architectural rules, coding guidelines, and analyzer diagnostic compliance (`SPEC001`–`SPEC013`).
- [**Troubleshooting Guide**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/troubleshooting.md) — Common runtime guards, Roslyn analyzer warnings, and cancellation handling.
- [**Frequently Asked Questions (FAQ)**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/faq.md) — Design rationale, Ardalis comparison, and keyset pagination guidance.
- [**CI/CD & Quality Gates**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/build-and-ci.md) — Complete specification of GitHub Actions workflows, Stryker.NET (`>= 95%`), and OIDC/Sigstore publishing.
- [**Competitive Audit & Matrix**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/competitive-matrix.md) — In-depth technical comparison against Ardalis.Specification, LinqKit, and native EF Core.
- [**Migration Guide (v2.0.0 to v3.0.0)**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/migration-v3.md) — Breaking changes, dependency upgrades (`Result 4.0.0`, `DapperExtensions 3.0.0`), and upgrade steps for v3.0.0.
- [**Migration from Ardalis.Specification**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/migration-from-ardalis.md) — Step-by-step guide and Roslyn automated code fixes for legacy migrations.
- [**Final Quality Audit**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/docs/audit/final-audit.md) — Comprehensive technical audit, Stryker.NET mutation score verification, and quality gates.

---

## 📥 Installation

Install the required packages using the .NET CLI or Visual Studio Package Manager:

### 1. Core Packages (Domain & Application Layers)

```bash
# Core contracts and immutable query descriptors (zero dependencies)
dotnet add package EricksonLopez.Specification.Abstractions

# Core specification engine, composite combinators, and AOT interpreter
dotnet add package EricksonLopez.Specification
```

### 2. Database Dialects & Providers (Infrastructure Layer — Dapper / SQL)

```bash
# AST-to-SQL translation engine and Dapper execution extensions
dotnet add package EricksonLopez.Specification.Sql
dotnet add package EricksonLopez.Specification.Dapper

# Install your target database dialect:
dotnet add package EricksonLopez.Specification.PostgreSql  # PostgreSQL ("col", @p1, = ANY(@p), LIMIT/OFFSET)
dotnet add package EricksonLopez.Specification.MsSql       # Microsoft SQL Server (TOP, OFFSET FETCH)
dotnet add package EricksonLopez.Specification.MySql       # MySQL (`col`, @p1, LIMIT/OFFSET)
dotnet add package EricksonLopez.Specification.MariaDb     # MariaDB (`col`, @p1, LIMIT/OFFSET)
dotnet add package EricksonLopez.Specification.Sqlite      # SQLite ("col", @p1, LIMIT/OFFSET)
dotnet add package EricksonLopez.Specification.Oracle      # Oracle Database (:p1, OFFSET FETCH)
```

### 3. ORM, Document & Functional Result Adapters (Infrastructure Layer)

```bash
# Entity Framework Core & generic LINQ provider adapter
dotnet add package EricksonLopez.Specification.Linq
dotnet add package EricksonLopez.Specification.EntityFrameworkCore

# MongoDB C# Driver FilterDefinition & SortDefinition compiler
dotnet add package EricksonLopez.Specification.MongoDB

# EricksonLopez.DapperExtensions UnitOfWork & session adapter
dotnet add package EricksonLopez.Specification.DapperExtensions

# Functional Result<T> repository query extensions (EricksonLopez.Result)
dotnet add package EricksonLopez.Specification.Result
```

### 4. Compile-Time Governance & Source Generators (Development Only)

```bash
# Roslyn analyzers (SPEC001–SPEC013) and automated CodeFix providers
dotnet add package EricksonLopez.Specification.Analyzers

# Incremental Source Generator for zero-reflection column resolvers
dotnet add package EricksonLopez.Specification.Generators
```

---

## 🚀 Quick Start

### 1. Define a Pure Domain Specification

Domain specifications represent pure business rules. They are immutable, stateless, sealed, and have zero dependencies on ORMs or database drivers.

```csharp
using System.Linq.Expressions;
using EricksonLopez.Specification;

namespace MyProject.Domain.Specifications;

// Domain layer — pure, stateless, sealed (enforced by SPEC001 analyzer)
public sealed class ActivePremiumCustomerSpec : Specification<Customer>
{
    private readonly decimal _minimumPurchases;

    public ActivePremiumCustomerSpec(decimal minimumPurchases = 1_000m)
        => _minimumPurchases = minimumPurchases;

    protected override Expression<Func<Customer, bool>> BuildExpression()
        => c => c.IsActive && c.TotalPurchases >= _minimumPurchases && c.DeletedAt == null;
}
```

### 2. In-Memory Evaluation & Composition (AOT-Safe)

Evaluate candidates directly in memory without emitting dynamic IL code, or compose multiple business rules using logical combinators:

```csharp
using EricksonLopez.Specification;

var activeSpec = new ActivePremiumCustomerSpec(minimumPurchases: 500m);
var candidate = new Customer { IsActive = true, TotalPurchases = 750m, DeletedAt = null };

// 100% NativeAOT-safe in-memory evaluation (evaluated via ExpressionInterpreter in ~97.80 ns on Linux Xeon)
bool isEligible = activeSpec.IsSatisfiedBy(candidate);

// Full-text search specification (evaluated case-insensitively via StringComparison.OrdinalIgnoreCase)
var notesSpec = Spec.FullText<Customer>(c => c.Name, "premium");

// Fluent predicate composition without Expression.Invoke (inlinable by SQL translators)
var verifiedEmailSpec = Spec.For<Customer>(c => c.IsEmailVerified);
var highRiskSpec = Spec.For<Customer>(c => c.RiskScore > 80);

var qualifiedPromoSpec = activeSpec
    .And(verifiedEmailSpec)
    .And(highRiskSpec.Not())
    .And(notesSpec);

// Bulk composition using static combinators
Specification<Customer> allRules = Spec.All(
    new ActivePremiumCustomerSpec(),
    Spec.For<Customer>(c => c.CountryCode == "US"),
    Spec.For<Customer>(c => c.CreditLimit > 0m)
);
```

### 3. Build an Immutable Query Descriptor (Application Layer)

Use `QuerySpec<T>` in Application layer handlers to encapsulate filtering, sorting, pagination, and projection as an immutable value record:

```csharp
using EricksonLopez.Specification;

// Application layer — immutable query descriptor
var querySpec = QuerySpec<Customer>.Empty
    .Where(new ActivePremiumCustomerSpec(1_000m)) // Accepts IExpressionSpecification<T>
    .Where(c => c.CountryCode == "US")           // Or inline lambda criteria
    .OrderByDescending(c => c.TotalPurchases)
    .ThenBy(c => c.Name)
    .Page(page: 1, pageSize: 25)
    .TagWith("Handler:GetTopCustomersQuery");
```

### 4. Execute via Entity Framework Core (LINQ Adapter)

Apply query specifications directly to any EF Core `IQueryable<T>` without leaking ORM concerns into your domain layer:

```csharp
using Microsoft.EntityFrameworkCore;
using EricksonLopez.Specification.Linq;

// Applies WHERE predicates, ORDER BY, SKIP, TAKE, and query tags
List<Customer> topCustomers = await dbContext.Customers
    .Apply(querySpec)
    .ToListAsync(cancellationToken);
```

### 5. Execute via Dapper (Direct Parameterized SQL Generation)

Translate domain specifications into high-performance, injection-safe parameterized SQL without requiring an ORM:

```csharp
using EricksonLopez.Specification.Sql;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Dapper;

// 1. Initialize translator with table name and column naming strategy
var translator = new QuerySpecTranslator<Customer>("customers", SnakeCaseColumnNameResolver.Default);

// 2. Select target dialect (PostgreSQL, SQL Server, MySQL, SQLite, Oracle)
var dialect = PostgreSqlDialect.Default;

// 3. Execute directly over any standard IDbConnection via Dapper extension
IEnumerable<Customer> results = await dbConnection.QueryAsync(
    querySpec, 
    translator, 
    dialect, 
    cancellationToken: cancellationToken
);

// Generated SQL:
// SELECT * FROM "customers" 
// WHERE "is_active" = @p1 AND "total_purchases" >= @p2 AND "deleted_at" IS NULL AND "country_code" = @p3 
// ORDER BY "total_purchases" DESC, "name" ASC 
// LIMIT @_take OFFSET @_skip
```

---

## 💡 Core Use Cases

### Use Case 1: Clean Architecture / CQRS Query Handler with Repository Pattern

Encapsulate data retrieval in CQRS query handlers using `IReadRepository<T>` without coupling application logic to specific database technologies:

```csharp
using EricksonLopez.Mediator;
using EricksonLopez.Specification;

public sealed record GetActiveVipCustomersQuery(decimal MinPurchases, int Page, int PageSize) 
    : IQuery<IReadOnlyList<CustomerDto>>;

public sealed class GetActiveVipCustomersQueryHandler 
    : IQueryHandler<GetActiveVipCustomersQuery, IReadOnlyList<CustomerDto>>
{
    private readonly IReadRepository<Customer> _repository;

    public GetActiveVipCustomersQueryHandler(IReadRepository<Customer> repository)
        => _repository = repository;

    public async ValueTask<IReadOnlyList<CustomerDto>> Handle(
        GetActiveVipCustomersQuery request, 
        CancellationToken cancellationToken)
    {
        var spec = QuerySpec<Customer, CustomerDto>.Empty
            .Where(new ActivePremiumCustomerSpec(request.MinPurchases))
            .OrderByDescending(c => c.TotalPurchases)
            .Page(request.Page, request.PageSize)
            .Select(c => new CustomerDto(c.Id, c.Name, c.TotalPurchases));

        return await _repository.ListAsync(spec, cancellationToken);
    }
}
```

### Use Case 2: Multi-Step Domain Rule Composition with Short-Circuiting

Dynamically assemble complex business rules across domain services with automatic boolean constant folding:

```csharp
public sealed class LoanEligibilityService
{
    public bool EvaluateEligibility(Customer customer, LoanApplication application)
    {
        Specification<Customer> rules = new MinimumAgeSpec(minAge: 21)
            .And(new VerifiedIdentitySpec())
            .And(new DebtToIncomeRatioSpec(maxRatio: 0.43m));

        if (application.RequiresCollateral)
        {
            rules = rules.And(new VerifiedCollateralSpec(application.RequestedAmount));
        }

        // Evaluates in-memory with automatic short-circuit semantics
        return rules.IsSatisfiedBy(customer);
    }
}
```

### Use Case 3: Keyset / Cursor Pagination on High-Volume Datasets

Prevent slow SQL `OFFSET` table scans on massive datasets using deterministic keyset seek pagination:

```csharp
// Forward pagination (Next Page after specific cursor ID)
var nextBatchQuery = QuerySpec<Order>.Empty
    .Where(o => o.Status == OrderStatus.Completed)
    .OrderByDescending(o => o.Id)
    .SeekAfter(o => o.Id, cursorValue: 1_084_250L, take: 50);

// Generates: WHERE status = @p1 AND id < @cursor ORDER BY id DESC LIMIT 50
var orders = await _readRepository.ListAsync(nextBatchQuery, cancellationToken);
```

### Use Case 4: NativeAOT Microservices with Interpreted Validation

Deploy lightweight containerized microservices and serverless functions under NativeAOT with zero reflection warnings using `ExpressionInterpreter` (`IsSatisfiedBy`) and `SqlConnectionExtensions`:

```csharp
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Specification;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Sql;

public sealed class NativeAotCustomerQueries
{
    public async Task<IReadOnlyList<Customer>> GetActiveCustomersAsync(
        DbConnection connection,
        QuerySpecTranslator<Customer> translator,
        CancellationToken cancellationToken)
    {
        // 100% NativeAOT: In-memory evaluation uses interpreted AST walk (zero dynamic IL)
        var spec = new ActivePremiumCustomerSpec();
        var querySpec = spec.ToQuerySpec().OrderByDescending(c => c.Id).Take(10);

        // Reflection-free ADO.NET execution via SqlConnectionExtensions (zero IL2026)
        return await connection.QueryAsync(
            querySpec,
            translator,
            PostgreSqlDialect.Default,
            static reader => new Customer
            {
                Id = reader.GetInt64(reader.GetOrdinal("id")),
                Name = reader.GetString(reader.GetOrdinal("name")),
                IsActive = reader.GetBoolean(reader.GetOrdinal("is_active")),
                TotalPurchases = reader.GetDecimal(reader.GetOrdinal("total_purchases"))
            },
            cancellationToken: cancellationToken);
    }
}
```

### Use Case 5: Multi-Dialect SQL Generation for Dapper & Raw ADO.NET

Execute identical business specifications across heterogeneous database engines:

```csharp
var spec = new ActivePremiumCustomerSpec().ToQuerySpec().Page(1, 10);
var translator = new QuerySpecTranslator<Customer>("Customers");

// PostgreSQL: SELECT * FROM "Customers" WHERE ... LIMIT @_take OFFSET @_skip
var pgQuery = PostgreSqlDialect.Default.Render(translator.Translate(spec));

// SQL Server: SELECT * FROM [Customers] WHERE ... ORDER BY (SELECT NULL) OFFSET @_skip ROWS FETCH NEXT @_take ROWS ONLY
var msSqlQuery = MsSqlDialect.Default.Render(translator.Translate(spec));

// MySQL: SELECT * FROM `Customers` WHERE ... LIMIT @_take OFFSET @_skip
var mySqlQuery = MySqlDialect.Default.Render(translator.Translate(spec));

// Oracle: SELECT * FROM "Customers" WHERE ... OFFSET :_skip ROWS FETCH NEXT :_take ROWS ONLY
var oracleQuery = OracleDialect.Default.Render(translator.Translate(spec));
```

### Use Case 6: Functional Result Queries with EricksonLopez.Result

Integrate Railway-Oriented Programming for resilient, exception-free repository queries:

```csharp
using EricksonLopez.Result;
using EricksonLopez.Specification.Result;

// Returns Result<Customer> instead of throwing exceptions on missing entities
Result<Customer> customerResult = await repository.FirstOrDefaultResultAsync(
    QuerySpec<Customer>.Empty.Where(c => c.Email == requestEmail),
    cancellationToken
);

return customerResult.Match(
    onSuccess: customer => Results.Ok(customer),
    onFailure: error => Results.NotFound(error.Message)
);
```

---

## 🔌 Configuration & Integrations

### Entity Framework Core & Dependency Injection

Register the EF Core specification evaluator and generic read repositories in your `IServiceCollection`:

```csharp
using Microsoft.Extensions.DependencyInjection;
using EricksonLopez.Specification.EntityFrameworkCore;

public static void ConfigureServices(IServiceCollection services, IConfiguration configuration)
{
    services.AddDbContext<AppDbContext>(options =>
        options.UseNpgsql(configuration.GetConnectionString("PostgresDb")));

    // Registers IReadRepository<T> and ISpecificationEvaluator backed by EF Core
    services.AddSpecificationEntityFramework<AppDbContext>();

    // Or register explicit typed read repository:
    services.AddEfReadRepository<AppDbContext, Customer>();
}
```

### Dapper & Dialect Configuration

Optimize SQL generation with compile-time source-generated column resolvers (`[SpecColumnResolver]` and `NamingConvention` are emitted into `EricksonLopez.Specification` by `EricksonLopez.Specification.Generators`):

```csharp
using EricksonLopez.Specification;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Sql;
using Microsoft.Extensions.DependencyInjection;

// 2. Register translator in DI as singleton using the generated Instance property
services.AddSingleton(new QuerySpecTranslator<Customer>("customers", CustomerColumnResolver.Instance));
services.AddSingleton<ISqlDialect>(PostgreSqlDialect.Default);

// 1. Declare source-generated column resolver (eliminates runtime reflection)
[SpecColumnResolver(typeof(Customer), Convention = NamingConvention.SnakeCase)]
public sealed partial class CustomerColumnResolver;
```

### MongoDB Driver Integration

Compile specification expressions directly into native MongoDB `FilterDefinition<T>` and `SortDefinition<T>`:

```csharp
using EricksonLopez.Specification.MongoDB;
using MongoDB.Driver;

var querySpec = QuerySpec<CustomerDoc>.Empty
    .Where(c => c.IsActive && c.Score >= 100)
    .OrderByDescending(c => c.CreatedAt)
    .Page(1, 20);

// Compile to MongoDB native filter and sort definitions
FilterDefinition<CustomerDoc> filter = MongoSpecificationEvaluator.GetFilter(querySpec);
SortDefinition<CustomerDoc>? sort = MongoSpecificationEvaluator.GetSort(querySpec);

var results = await mongoCollection
    .Find(filter)
    .Sort(sort)
    .Skip(querySpec.SkipCount ?? 0)
    .Limit(querySpec.TakeCount ?? 0)
    .ToListAsync(cancellationToken);
```

### OpenTelemetry Metrics & Diagnostics

Monitor specification evaluations, composition overhead, and SQL translation counts in production:

```csharp
using OpenTelemetry.Metrics;

var meterProvider = Sdk.CreateMeterProviderBuilder()
    .AddMeter("EricksonLopez.Specification")
    .AddPrometheusExporter()
    .Build();

// Automatically recorded metrics:
// - specification.created (Counter<long>)          — Specification instances created
// - specification.evaluated (Counter<long>)         — IsSatisfiedBy() evaluations
// - specification.composed (Counter<long>)          — And/Or/Not composition operations
// - specification.compiled (Counter<long>)          — ToCompiledPredicate() JIT compilations
// - specification.expression.cache.hits (Counter<long>)   — ExpressionCompilationCache hits
// - specification.expression.cache.misses (Counter<long>) — ExpressionCompilationCache misses
// - specification.sql.translations (Counter<long>)  — SQL AST translation operations
// - specification.sql.translation.duration (Histogram<double>, ms) — SQL translation latency
```

### Compile-Time Roslyn Analyzers (SPEC001-SPEC013)

The library includes 13 automated analyzers to enforce architectural purity and prevent misuse during compilation:

| Diagnostic ID | Severity | Category | Description | CodeFix Available |
|---|---|---|---|---|
| **`SPEC001`** | **Warning** | `Specification` | Specification classes must be declared `sealed` or `abstract`. | ✅ Yes |
| **`SPEC002`** | **Warning** | `Specification` | Specifications must not contain mutable state, fields, or properties. | ❌ No |
| **`SPEC003`** | **Error** | `Specification` | `Expression.Invoke` is prohibited in specification expression trees. | ❌ No |
| **`SPEC004`** | **Info** | `Specification` | Unbounded query detected; recommend adding `.Take()` or `.Page()`. | ❌ No |
| **`SPEC005`** | **Info** | `Specification` | Ordering clause applied without pagination limits. | ❌ No |
| **`SPEC006`** | **Info** | `Specification` | Domain specification declared outside Domain layer boundary. | ❌ No |
| **`SPEC007`** | **Warning** | `Specification` | Non-translatable method invocation inside `BuildExpression`. | ❌ No |
| **`SPEC008`** | **Warning** | `Specification` | Prohibits infrastructure dependencies (`DbContext`, `IServiceProvider`) in constructors. | ❌ No |
| **`SPEC009`** | **Error** | `Specification` | Disallows `async` lambdas inside `BuildExpression`. | ❌ No |
| **`SPEC010`** | **Error** | `Specification` | Disallows calling `IsSatisfiedBy` inside `BuildExpression`. | ❌ No |
| **`SPEC011`** | **Info** | `Specification` | Flags inheritance from legacy `Ardalis.Specification` base class. | ✅ Yes |
| **`SPEC012`** | **Warning** | `Specification` | Flags direct boolean evaluation of `Specification<T>` instances (`if (spec)`). | ❌ No |
| **`SPEC013`** | **Warning** | `Specification` | Flags unparenthesized mixed `&` and `\|` specification compositions. | ❌ No |
| **`SPEC100`** | **Error** | `Specification` | Requires `partial` modifier on types decorated with `[Spec]` (`EricksonLopez.Specification.Generators`). | ❌ No |

---

## 🧪 Testing & Quality

### In-Memory Unit Testing

Test pure domain specifications in unit test projects without databases or mocks:

```csharp
using Xunit;
using EricksonLopez.Specification;

public sealed class ActivePremiumCustomerSpecTests
{
    [Fact]
    public void IsSatisfiedBy_WhenCustomerIsActiveAndMeetsPurchases_ReturnsTrue()
    {
        // Arrange
        var spec = new ActivePremiumCustomerSpec(minimumPurchases: 1_000m);
        var customer = new Customer { IsActive = true, TotalPurchases = 1_500m, DeletedAt = null };

        // Act
        bool result = spec.IsSatisfiedBy(customer);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void IsSatisfiedBy_WhenCustomerIsDeleted_ReturnsFalse()
    {
        // Arrange
        var spec = new ActivePremiumCustomerSpec(minimumPurchases: 1_000m);
        var customer = new Customer { IsActive = true, TotalPurchases = 2_000m, DeletedAt = DateTime.UtcNow };

        // Act
        bool result = spec.IsSatisfiedBy(customer);

        // Assert
        Assert.False(result);
    }
}
```

### SQL Translation Snapshot Verification

Verify AST translation output deterministically:

```csharp
[Fact]
public void Translate_WithFilterAndPaging_GeneratesExpectedPostgreSql()
{
    var spec = QuerySpec<Customer>.Empty
        .Where(c => c.IsActive)
        .OrderByDescending(c => c.CreatedAt)
        .Page(page: 2, pageSize: 10);

    var translator = new QuerySpecTranslator<Customer>("customers", SnakeCaseColumnNameResolver.Default);
    var model = translator.Translate(spec);
    var sqlQuery = PostgreSqlDialect.Default.Render(model);

    Assert.Equal(
        "SELECT * FROM \"customers\" WHERE \"is_active\" = @p1 ORDER BY \"created_at\" DESC LIMIT @_take OFFSET @_skip",
        sqlQuery.Sql
    );
    Assert.Equal(true, sqlQuery.Parameters["p1"]);
    Assert.Equal(10, sqlQuery.Parameters["_take"]);
    Assert.Equal(10, sqlQuery.Parameters["_skip"]);
}
```

### Verification & Quality Gates

Every build is enforced through automated multi-engine verification gates:

- **Differential Verification**: Live parity verification across JIT compiled delegates, Native AOT `ExpressionInterpreter`, `IQueryable` LINQ, Entity Framework Core, SQL AST + Dapper/ADO.NET, and MongoDB Driver v3.
- **Mutation Testing (Stryker.NET)**: Automated mutation gate with zero `// Stryker disable` suppressions in `src/`.
- **Native AOT & Trimming Verification**: Zero `IL2xxx`/`IL3xxx` warnings under `.NET 10` `PublishAot=true` (`TrimmerSingleWarn=false`).
- **Security Hardening**: De Bruijn lexical parameter isolation, `SafeAllowedTypes` method allowlist, bounded LRU caches (`Capacity = 512`), `MaxDepth` AST recursion limits, and 100% parameterized SQL across all 6 dialects.

---

## ⚡ Performance Benchmarks

> **Environment:** .NET 10.0.12 (10.0.1226.42308), X64 RyuJIT AVX-512, Ubuntu 24.04.5 LTS (Intel Xeon Platinum 8370C @ 2.80GHz), BenchmarkDotNet v0.14.0

### Specification Creation & Instantiation Cost

Transparently benchmarks creating a specification versus raw manual lambda construction:

| Method | Mean | Ratio | Gen0 | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|---:|
| **Manual lambda** | 590.3 ns | 1.00 | 0.0315 | 800 B | 1.00 |
| **EricksonLopez: `Specification.ToExpression`** | **1,428.3 ns** | **2.42** | 0.0839 | **2,152 B** | **2.69** |
| **EricksonLopez: `Spec.For` factory** | **1,413.2 ns** | **2.39** | 0.0858 | **2,168 B** | **2.71** |

> **Key Takeaway**: Creating a specification expression tree involves descriptor allocation, Lazy evaluation initialization, and OpenTelemetry instrumentation (~1.4 μs, 2.15 KB), which is 2.4× slower than a raw compiler-generated lambda. In high-frequency transactional paths, specification instances should be cached or instantiated as static singletons.

---

### Primary Operations & Composition

Comparing combining predicates (`c => c.IsActive` and `c => !c.IsDeleted`) via `ExpressionComposer.And` versus manual dynamic lambda construction:

| Method | Mean | Ratio | Gen0 | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|---:|
| **Manual: `x => left && right`** | 455.0 ns | 1.00 | 0.0219 | 560 B | 1.00 |
| **EricksonLopez: `ExpressionComposer.And`** | **252.7 ns** | **0.56** | **0.0176** | **448 B** | **0.80** |
| **EricksonLopez: 5-way `AND` Composition** | 923.0 ns | 2.03 | 0.0687 | 1,736 B | 3.10 |

> **Key Takeaway**: `ExpressionComposer.And` outperforms manual lambda creation by **44% in execution time** and **20% in memory allocation** via single-pass parameter rebinding.

---

### In-Memory Evaluation Benchmark (AOT vs JIT)

Evaluates a composite specification (`ActiveCustomerSpec.And(NotDeletedSpec)`) against a candidate instance:

| Method | Mean | Ratio | Gen0 | Allocated | Execution Mode |
|---|---:|---:|---:|---:|---|
| **Manual Direct Delegate** | 0.5889 ns | 1.00 | - | - | Direct compiled C# delegate |
| **EricksonLopez: `IsSatisfiedBy` (Interpreted)** | **97.80 ns** | **166.07** | 0.0038 | **96 B** | **100% NativeAOT Safe (Zero Dynamic IL)** |
| **EricksonLopez: `IsSatisfiedBy` (Compiled Cache)** | **149.81 ns** | **254.39** | 0.0019 | **48 B** | JIT Cached Structural Delegate |

> **Key Takeaway**: In-memory interpreted evaluation executes in **97.80 nanoseconds** on certified Linux Xeon CI, enabling sub-microsecond validation on NativeAOT without dynamic code generation. Specification creation overhead is completely transparent and predictable.
>
> ℹ️ **Allocation Profile Note**: Expression composition (`And`, `Or`, `Not`) and compiled delegate execution are zero-allocation or bounded to minimal delegate invocation frames (48 B). Interpreted in-memory evaluation allocates 96 B for transient reflection stack frames, maintaining complete safety on Native AOT without emitting runtime IL. On standard JIT runtimes, `IsSatisfiedBy` uses an instance-cached compiled delegate to avoid interpreter overhead.

---

### SQL AST Translation Benchmark

Measures translating a `QuerySpec<T>` into a parameterized SQL string and parameter dictionary for PostgreSQL:

| Method | Mean | Gen0 | Allocated | Description |
|---|---:|---:|---:|---|
| **EricksonLopez: Simple Spec → SQL** | **406.1 ns** | 0.0496 | 1.23 KB | Single filter (`WHERE "is_active" = @p1`) |
| **EricksonLopez: Complex Spec → SQL** | **2,402.6 ns** | 0.1640 | 4.09 KB | 3 filters + `ORDER BY` + `LIMIT/OFFSET` |

---

### LINQ Provider Overhead (QuerySpec.Apply)

Measures applying a `QuerySpec<T>` with filtering, sorting, and paging against an `IQueryable<T>` data source of 1,000 entities:

| Method | Mean | Ratio | Gen0 | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|---:|
| **Manual LINQ Query** | 1.062 ms | 1.00 | 1.9531 | 67.89 KB | 1.00 |
| **EricksonLopez: `QuerySpec.Apply`** | **1.067 ms** | **1.00** | 1.9531 | 66.99 KB | **0.99** |

---

### Span-Based Bulk Predicate Composition (AndAll)

Bulk composition of 5 predicates using `ReadOnlySpan<T>` versus chained `.And()` invocations:

| Method | Mean | Ratio | Gen0 | Allocated | Alloc Ratio |
|---|---:|---:|---:|---:|---:|
| **Chained `.And()` × 4** | 1.308 μs | 1.00 | 0.0782 | 1.94 KB | 1.00 |
| **`AndAll(ReadOnlySpan)` × 5** | **1.178 μs** | **0.90** | 0.0782 | 1.94 KB | **1.00** |

---

## 🌐 Compatibility & Technical Matrix

### Runtime & Target Framework Matrix

| Package | Target Framework | NativeAOT | Trimmable | Linker Notes |
|---|:---:|:---:|:---:|---|
| `EricksonLopez.Specification.Abstractions` | `net10.0` | ✅ Full | ✅ Full | BCL-only pure contracts |
| `EricksonLopez.Specification` | `net10.0` | ✅ Full | ✅ Full | Core AOT safe; JIT cache marked `[RequiresDynamicCode]` |
| `EricksonLopez.Specification.Linq` | `net10.0` | ✅ Full | ✅ Full | Passes expressions to LINQ provider |
| `EricksonLopez.Specification.Sql` | `net10.0` | ⚠️ Annotated | ✅ Full | Reflection closures annotated `[RequiresUnreferencedCode]` |
| `EricksonLopez.Specification.PostgreSql` | `net10.0` | ✅ Full | ✅ Full | Pure AST string renderer |
| `EricksonLopez.Specification.MsSql` | `net10.0` | ✅ Full | ✅ Full | Pure AST string renderer |
| `EricksonLopez.Specification.MySql` | `net10.0` | ✅ Full | ✅ Full | Pure AST string renderer |
| `EricksonLopez.Specification.MariaDb` | `net10.0` | ✅ Full | ✅ Full | Pure AST string renderer |
| `EricksonLopez.Specification.Sqlite` | `net10.0` | ✅ Full | ✅ Full | Pure AST string renderer |
| `EricksonLopez.Specification.Oracle` | `net10.0` | ✅ Full | ✅ Full | Pure AST string renderer |
| `EricksonLopez.Specification.Dapper` | `net10.0` | ❌ Incompatible | ❌ Incompatible | `EX-AOT-PARTIAL`: Dapper uses runtime reflection/IL emit; use `SqlConnectionExtensions` or `Dapper.AOT` for Native AOT |
| `EricksonLopez.Specification.DapperExtensions` | `net10.0` | ❌ Incompatible | ❌ Incompatible | `EX-AOT-PARTIAL`: Inherits Dapper & `EricksonLopez.DapperExtensions` runtime reflection |
| `EricksonLopez.Specification.EntityFrameworkCore` | `net10.0` | ✅ Full | ✅ Full | Compatible with EF Core 10 compiled models |
| `EricksonLopez.Specification.MongoDB` | `net10.0` | ❌ Incompatible | ❌ Incompatible | `EX-AOT-PARTIAL`: MongoDB C# Driver v3 runtime reflection constraints |
| `EricksonLopez.Specification.Result` | `net10.0` | ✅ Full | ✅ Full | Pure AOT-safe `Result<T>` repository extensions |
| `EricksonLopez.Specification.Analyzers` | `netstandard2.0` | N/A | N/A | Roslyn 5.9.0 compile-time diagnostics & code fixes |
| `EricksonLopez.Specification.Generators` | `netstandard2.0` | N/A | N/A | Roslyn 5.9.0 incremental source generator |

### SQL Dialects Feature Matrix

| Dialect | Identifier Quote | Parameter Format | Paging Clause | String Matching | Collection Predicates |
|---|:---:|:---:|---|---|---|
| **PostgreSQL** | `"column"` | `@p1, @p2, ...` | `LIMIT n OFFSET m` | `LIKE`, `ILIKE` (opt-in) | `= ANY(@p)` |
| **SQL Server** | `[column]` | `@p1, @p2, ...` | `OFFSET m ROWS FETCH NEXT n ROWS ONLY` | `LIKE` | `IN (@p1, @p2)` |
| **MySQL** | `` `column` `` | `@p1, @p2, ...` | `LIMIT n OFFSET m` | `LIKE` | `IN (@p1, @p2)` |
| **MariaDB** | `` `column` `` | `@p1, @p2, ...` | `LIMIT n OFFSET m` | `LIKE` | `IN (@p1, @p2)` |
| **SQLite** | `"column"` | `@p1, @p2, ...` | `LIMIT n OFFSET m` | `LIKE` | `IN (@p1, @p2)` |
| **Oracle** | `"COLUMN"` | `:p1, :p2, ...` | `OFFSET m ROWS FETCH NEXT n ROWS ONLY` | `LIKE` | `IN (:p1, :p2)` |

---

> [!NOTE]
> **Target Framework & Lifecycle Policy**: Pure `.NET 10` (`net10.0` Modern LTS) runtime floor with zero legacy polyfills — `Full` Native AOT & trimming compliance across 11 runtime packages, `[RequiresUnreferencedCode]`-annotated reflection closures on `.Sql`, and explicit `EX-AOT-PARTIAL` exemptions on ORM/driver adapters (`.Dapper`, `.DapperExtensions`, `.MongoDB`) — alongside `.NET Standard 2.0` (`netstandard2.0`) exclusively for Roslyn analyzers and incremental source generators.

## 🏛️ Architecture & Design Principles

### System Flow & Layer Boundaries

The following diagram illustrates how domain business rules travel from the Domain layer into application query descriptors and execute through LINQ or native SQL infrastructure:

```mermaid
flowchart TD
    subgraph Domain["Domain Layer"]
        Spec["Specification&lt;T&gt;"]
        SpecDesc["Encapsulates Pure Predicates as Expressions"]
        Spec --- SpecDesc
    end

    subgraph Application["Application Layer"]
        QuerySpec["QuerySpec&lt;T&gt; / QuerySpec&lt;T, TResult&gt;"]
        QueryDesc["Adds Sorting, Keyset/Offset Paging, & Projection"]
        QuerySpec --- QueryDesc
    end

    subgraph CoreEngine["Specification Engine"]
        Composer["ExpressionComposer (ParameterReplacer)"]
        Interpreter["ExpressionInterpreter (Native AOT Safe)"]
    end

    subgraph Infrastructure["Infrastructure Layer"]
        direction LR
        subgraph LinqProvider["LINQ Provider (EF Core)"]
            ApplyExt["QuerySpecLinqExtensions.Apply()"]
            IQueryable["IQueryable&lt;T&gt;"]
        end
        subgraph SqlProvider["SQL Provider (Dapper / ADO.NET)"]
            Translator["QuerySpecTranslator&lt;T&gt;"]
            QueryModel["QueryModel AST"]
            Dialect["ISqlDialect (PostgreSQL, SQL Server, MySQL, MariaDB, SQLite, Oracle)"]
            SqlQuery["SqlQuery (Parameterized SQL + Parameters)"]
        end
    end

    Spec -->|".And() / .Or() / .Not()"| Composer
    Composer --> QuerySpec
    Spec -->|"IsSatisfiedBy()"| Interpreter
    Spec -->|"ToQuerySpec()"| QuerySpec

    QuerySpec -->|"LINQ Path"| ApplyExt
    ApplyExt --> IQueryable
    IQueryable -->|"EF Core Execution"| Database["Database"]

    QuerySpec -->|"Native SQL Path"| Translator
    Translator -->|"Translates to AST"| QueryModel
    QueryModel -->|"Renders Dialect"| Dialect
    Dialect --> SqlQuery
    SqlQuery -->|"Dapper / SqlConnectionExtensions"| Database
```

---

### Expression Lifecycle State Machine

The state machine below depicts the transformation of specification expressions through composition, caching, and multi-path provider execution:

```mermaid
stateDiagram-v2
    [*] --> ExpressionTree: "Instantiate Specification<T>"

    state ExpressionTree {
        [*] --> Constructed
        Constructed --> Composed: "ExpressionComposer.And/Or/Not"
        Composed --> [*]
    }

    ExpressionTree --> InterpretedAOT: "spec.IsSatisfiedBy(candidate)"
    InterpretedAOT --> Evaluated: "ExpressionInterpreter AST Walk (Zero IL)"

    ExpressionTree --> JITCompiled: "spec.ToCompiledPredicate()"
    JITCompiled --> Evaluated: "ExpressionCompilationCache (JIT Only)"

    ExpressionTree --> IQueryable: "QuerySpecLinqExtensions.Apply()"
    IQueryable --> EFCoreSQL: "EF Core Query Translation"

    ExpressionTree --> SqlAST: "QuerySpecTranslator<T>.Translate()"
    SqlAST --> ParameterizedSQL: "ISqlDialect.Render()"

    EFCoreSQL --> Executed: "EfReadRepository.ListAsync()"
    ParameterizedSQL --> Executed: "Dapper / SqlConnectionExtensions"

    Evaluated --> [*]
    Executed --> [*]
```

---

## 🛡️ Best Practices & Anti-Patterns

| Scenario | ❌ Avoid | ✅ Recommended |
|---|---|---|
| **Class Declaration** | Declaring unsealed specification classes | Sealing all concrete specifications (`SPEC001`) |
| **Specification State** | Adding mutable fields/properties to specifications | Using readonly constructor parameters captured in closures (`SPEC002`) |
| **Expression Composition** | Using `Expression.Invoke` to combine lambdas | Using `.And()`, `.Or()`, and `ExpressionComposer` (`SPEC003`) |
| **Query Limits** | Executing unbounded queries without pagination | Always applying `.Page()` or `.Take()` on database queries (`SPEC004`) |
| **Ordering & Paging** | Paginating without a deterministic ordering | Specifying `.OrderBy()` before applying pagination clauses (`SPEC005`) |
| **Clean Architecture** | Referencing `DbContext` or `IDbConnection` in Domain specs | Keeping specifications pure and injecting `IReadRepository<T>` in Application (`SPEC008`) |
| **Async Operations** | Using `async` / `await` inside `BuildExpression` | Keeping expression trees pure and executing async in repositories (`SPEC009`) |
| **In-Memory Validation in AOT** | Calling `spec.ToCompiledPredicate()` under NativeAOT | Using `spec.IsSatisfiedBy()` (evaluates via `ExpressionInterpreter`) |
| **High-Volume Pagination** | Using large `OFFSET` values on big tables | Using keyset pagination via `.SeekAfter()` / `.SeekBefore()` |
| **SQL Column Mapping** | Relying on runtime reflection in AOT paths | Using source-generated column resolvers (`[SpecColumnResolver]`) |

---

## ⚠️ Troubleshooting & Common Pitfalls

> [!CAUTION]
> **Domain Invariants & NativeAOT Safety Rules**:
> 1. **Do not use `ToCompiledPredicate()` in NativeAOT**: In NativeAOT runtimes, dynamic IL generation via `Expression.Compile()` throws at runtime. Always use `spec.IsSatisfiedBy(candidate)` which executes safely through `ExpressionInterpreter`.
> 2. **Do not inject infrastructure services into specifications**: Domain specifications represent business rules, not services. Injecting `DbContext`, `IHttpClientFactory`, or `IServiceProvider` triggers diagnostic warning `SPEC008` (escalated to a build error under `TreatWarningsAsErrors=true`).
> 3. **Avoid non-translatable C# methods in expressions**: Calling custom C# methods inside `BuildExpression` that cannot be translated to SQL will trigger `SPEC007` and cause LINQ/Dapper provider execution failures.
> 4. **Do not omit ordering when paginating**: SQL engines do not guarantee deterministic result ordering without an explicit `ORDER BY`. Always add `.OrderBy()` when calling `.Page()` or `.Take()`.

---

## 🌐 Part of the EricksonLopez Ecosystem

`EricksonLopez.Specification` is part of the modular [EricksonLopez .NET Ecosystem](https://ericksonlopez.dev) for modern enterprise applications:

- 🧱 [**EricksonLopez.SharedKernel**](https://github.com/ericksonlopezf/dotnet-shared-kernel) — Foundational domain primitives, entity identifiers, and lazy domain event dispatching.
- ⚡ [**EricksonLopez.Result**](https://github.com/ericksonlopezf/dotnet-result) — High-performance, zero-allocation struct-based Result Pattern & Railway-Oriented Programming.
- 🔍 **EricksonLopez.Specification** — Composable, AOT-first Specification Pattern & multi-dialect SQL AST translation.
- 📬 [**EricksonLopez.Mediator**](https://github.com/ericksonlopezf/dotnet-mediator) — Zero-allocation, source-generated mediator and CQRS pipeline engine.
- 🔄 [**EricksonLopez.Concurrency**](https://github.com/ericksonlopezf/dotnet-concurrency) — Resilient asynchronous concurrency primitives, rate limiting, and execution gates.
- 🏢 [**EricksonLopez.MultiTenancy**](https://github.com/ericksonlopezf/dotnet-multitenancy) — High-isolation multitenancy infrastructure with PostgreSQL Row-Level Security (RLS).

---

## 🤝 Contributing

Contributions, bug reports, and pull requests are welcome!

### Local Development Setup

1. **Prerequisites**:
   - [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
   - [Docker](https://www.docker.com/) (optional, for running integration test database containers)

2. **Clone & Build**:
   ```bash
   git clone https://github.com/ericksonlopezf/dotnet-specification.git
   cd dotnet-specification
   dotnet restore EricksonLopez.Specifications.slnx
   dotnet build EricksonLopez.Specifications.slnx -c Release
   ```

3. **Run Unit Tests**:
   ```bash
   dotnet test EricksonLopez.Specifications.slnx -c Release --no-build
   ```

4. **Run Mutation Testing (Stryker.NET)**:
   ```bash
   dotnet tool restore
   dotnet stryker --config-file-path stryker-config.json
   ```

Please read our [**Contributing Guide**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/CONTRIBUTING.md), [**Code of Conduct**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/CODE_OF_CONDUCT.md), [**Security Policy**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/SECURITY.md), and [**Support Policy**](https://github.com/ericksonlopezf/dotnet-specification/blob/main/SUPPORT.md) before submitting pull requests.

---

## 📄 License

Distributed under the [MIT License](https://github.com/ericksonlopezf/dotnet-specification/blob/main/LICENSE). Copyright © 2026 Erickson Lopez.
