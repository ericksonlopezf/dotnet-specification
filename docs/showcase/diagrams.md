# Architecture Diagrams — EricksonLopez.Specification

All diagrams below reflect exclusively real public AST contracts from `docs/showcase/api-inventory.md` and conform to Mermaid 12 quoting rules.

---

## 1. General Package Architecture

```mermaid
flowchart TD
    A["EricksonLopez.Specification.Abstractions\nISpecification&lt;T&gt;, IExpressionSpecification&lt;T&gt;,\nIReadRepository&lt;T&gt;, QuerySpec&lt;T&gt;, ExpressionDebugFormatterRegistry"]
    B["EricksonLopez.Specification\nSpecification&lt;T&gt;, Spec, ExpressionComposer,\nExpressionInterpreter, ExpressionCompilationCache,\nSpecificationDiagnostics"]
    C["EricksonLopez.Specification.Linq\nQuerySpecLinqExtensions:\nApply, ApplyCriteriaOnly, Any, Count"]
    D["EricksonLopez.Specification.Sql\nQuerySpecTranslator&lt;T&gt;, ISqlDialect,\nQueryModel, QueryPlanCache,\nIColumnNameResolver, SqlConnectionExtensions"]
    E1["PostgreSqlDialect"]
    E2["MsSqlDialect"]
    E3["SqliteDialect"]
    E4["MySqlDialect"]
    E5["MariaDbDialect"]
    E6["OracleDialect"]
    F["EricksonLopez.Specification.Dapper\nQuerySpecDapperExtensions"]
    F2["EricksonLopez.Specification.DapperExtensions\nSpecificationDapperExtensions (IUnitOfWork)"]
    G["EricksonLopez.Specification.EntityFrameworkCore\nEfSpecificationEvaluator, ISpecificationEvaluator,\nEfReadRepository, QuerySpecEfCoreExtensions"]
    H["EricksonLopez.Specification.MongoDB\nMongoSpecificationEvaluator,\nMongoSpecificationExtensions, MongoReadRepository&lt;TDocument&gt;"]
    I["EricksonLopez.Specification.Result\nReadRepositoryResultExtensions"]

    A --> B
    A --> C
    B --> D
    D --> E1
    D --> E2
    D --> E3
    D --> E4
    D --> E5
    D --> E6
    D --> F
    F --> F2
    C --> G
    A --> H
    A --> I
```

---

## 2. Main Workflow: Definition to Evaluation

```mermaid
sequenceDiagram
    participant Domain as "Domain Layer"
    participant Spec as "Specification<T>"
    participant Engine as "ExpressionInterpreter"
    participant Repo as "IReadRepository<T>"
    participant Infra as "Infrastructure"

    Domain->>Spec: "new ActiveCustomerSpecification()"
    Note over Spec: "SpecificationDiagnostics.SpecificationsCreated++"
    Spec->>Engine: "BuildExpression() lazily cached"
    Domain->>Spec: "IsSatisfiedBy(customer)"
    Spec->>Engine: "Evaluate(expr, candidate)"
    Note over Engine: "Native AOT safe, zero Reflection.Emit"
    Engine-->>Domain: "bool"

    Domain->>Repo: "ListAsync(QuerySpec<T>)"
    Repo->>Infra: "EF Core / Dapper / MongoDB"
    Infra-->>Domain: "IReadOnlyList<T>"
```

---

## 3. QuerySpec Construction Pipeline

```mermaid
flowchart LR
    A["QuerySpec&lt;T&gt;.Empty"]
    B[".Where(predicate)"]
    C[".And(Specification&lt;T&gt;)"]
    D[".OrderBy() / .OrderByDescending()"]
    E[".ThenBy() / .ThenByDescending()"]
    F[".Page(page, pageSize)"]
    G[".Take(n) / .Skip(n)"]
    H[".Distinct()"]
    I[".TagWith(tag)"]
    J[".SeekAfter() / .SeekBefore()"]
    K[".Select() -> QuerySpec&lt;T, TResult&gt;"]

    A --> B --> C --> D --> E --> F --> G --> H --> I --> J --> K
```

---

## 4. SQL Translation Pipeline

```mermaid
sequenceDiagram
    participant App as "Application"
    participant TS as "QuerySpecTranslator<T>"
    participant PC as "QueryPlanCache"
    participant AST as "QueryModel"
    participant Dialect as "ISqlDialect"
    participant DB as "DbConnection"

    App->>TS: "Translate(querySpec)"
    TS->>PC: "TryGetPlan(criteria, tableName, resolver)"
    alt "Cache Hit"
        PC-->>TS: "Cached QueryModel"
    else "Cache Miss"
        TS->>TS: "Walk expression tree to SqlPredicateNode AST"
        TS->>AST: "Create QueryModel"
        TS->>PC: "SetPlan(criteria, tableName, resolver, model)"
    end
    App->>Dialect: "Render(model)"
    Dialect-->>App: "SqlQuery (Sql + Parameters)"
    App->>DB: "QueryAsync(spec, translator, dialect, map)"
    DB-->>App: "IReadOnlyList<T>"
```

---

## 5. SQL Predicate AST

```mermaid
classDiagram
    class SqlPredicateNode {
        abstract
    }
    class BinaryPredicateNode {
        string ColumnName
        SqlBinaryOperator Operator
        string ParameterName
        bool EscapeWildcards
    }
    class ColumnComparisonPredicateNode {
        string LeftColumnName
        SqlBinaryOperator Operator
        string RightColumnName
    }
    class BooleanConstantPredicateNode {
        bool Value
    }
    class InPredicateNode {
        string ColumnName
        string ParameterName
        bool Negated
    }
    class BetweenPredicateNode {
        string ColumnName
        string LowerParameterName
        string UpperParameterName
        bool Negated
    }
    class FullTextPredicateNode {
        string ColumnName
        string ParameterName
        string Language
    }
    class RangePredicateNode {
        string ColumnName
        string LowerParameterName
        string UpperParameterName
        bool Inclusive
    }
    class AndPredicateNode {
        SqlPredicateNode Left
        SqlPredicateNode Right
    }
    class OrPredicateNode {
        SqlPredicateNode Left
        SqlPredicateNode Right
    }
    class NotPredicateNode {
        SqlPredicateNode Inner
    }

    SqlPredicateNode <|-- BinaryPredicateNode
    SqlPredicateNode <|-- ColumnComparisonPredicateNode
    SqlPredicateNode <|-- BooleanConstantPredicateNode
    SqlPredicateNode <|-- InPredicateNode
    SqlPredicateNode <|-- BetweenPredicateNode
    SqlPredicateNode <|-- FullTextPredicateNode
    SqlPredicateNode <|-- RangePredicateNode
    SqlPredicateNode <|-- AndPredicateNode
    SqlPredicateNode <|-- OrPredicateNode
    SqlPredicateNode <|-- NotPredicateNode
```

---

## 6. Specification Composition Hierarchy

```mermaid
classDiagram
    class ISpecification_T {
        interface
        IsSatisfiedBy(T) bool
        And(ISpecification) ISpecification
        Or(ISpecification) ISpecification
        Not() ISpecification
    }
    class IExpressionSpecification_T {
        interface
        ToExpression() Expression
        ToDebugString() string
        ToCompiledPredicate() Func
    }
    class Specification_T {
        abstract
        BuildExpression() Expression
        IsSatisfiedBy(T) bool
        ToExpression() Expression
        ToCompiledPredicate() Func
        ToQuerySpec() QuerySpec
        And(Specification) Specification
        Or(Specification) Specification
        Not() Specification
    }

    ISpecification_T <|.. IExpressionSpecification_T
    IExpressionSpecification_T <|.. Specification_T
```

---

## 7. Error Handling Flow

```mermaid
flowchart TB
    A["QuerySpec.Where(null)"] --> B["ArgumentNullException"]
    C["QuerySpec.Page(0, pageSize)"] --> D["ArgumentOutOfRangeException"]
    E["QuerySpec.Skip(-1)"] --> F["ArgumentOutOfRangeException"]
    G["Spec.Between(lower:50, upper:10)"] --> H["ArgumentException"]
    I["Translator.Translate(unsupported expr)"] --> J["NotSupportedException"]
    K["repo.SingleOrDefaultAsync() - multiple matches"] --> L["InvalidOperationException"]
    M["IReadRepository&lt;T&gt; via ReadRepositoryResultExtensions"] --> N["Result&lt;T&gt; (NotFound / Conflict / Failure)"]
```

---

## 8. QueryPlanCache States (LRU)

```mermaid
stateDiagram-v2
    [*] --> Empty
    Empty --> Populated: "SetPlan()"
    Populated --> CacheHit: "TryGetPlan() found"
    Populated --> CacheMiss: "TryGetPlan() not found"
    CacheMiss --> Populated: "SetPlan() inserts head"
    Populated --> Evicted: "Count exceeds Capacity (LRU tail)"
    Evicted --> Populated: "SetPlan() inserts head"
    Populated --> Empty: "Clear()"
    CacheHit --> Populated: "Move node to LRU head"
```
