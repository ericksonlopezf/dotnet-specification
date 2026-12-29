# Level 03: Real-World Enterprise Use Cases & Native AOT Safety

## 1. Native AOT & Trimming Architecture
`EricksonLopez.Specification` eliminates runtime `Reflection.Emit` crashes under `PublishAot=true`:
- On JIT runtimes (`RuntimeFeature.IsDynamicCodeCompiled == true`), `Specification<T>.IsSatisfiedBy` dispatches through a bounded LRU structural delegate cache (`ExpressionCompilationCache`).
- On Native AOT runtimes, `Specification<T>.IsSatisfiedBy` evaluates the AST directly via `ExpressionInterpreter` (supporting nested LINQ sub-lambdas, Kleene three-valued logic, nullable lifting, and value-object operators without `LambdaExpression.Compile()`).
- For ADO.NET under Native AOT without reflection materializers, `SqlConnectionExtensions` executes `QuerySpec<T>` directly over `DbConnection` using caller-supplied `DbDataReader` delegates.

---

## 2. Composable Enterprise Rules
See [Level3_RealUseCases.cs](../../samples/Showcase/Levels/Level3_RealUseCases.cs) for complete domain rule pipelines combining eligibility checks, multi-field search (`QuerySpec.Search`), inclusive ranges (`Spec.Between`), and diagnostic tags (`TagWith`).
