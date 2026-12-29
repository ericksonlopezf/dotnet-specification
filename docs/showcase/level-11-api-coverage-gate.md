# Level 11: Comprehensive Public API Coverage Gate

## Overview

Level 11 serves as the exhaustive executable contract gate ensuring 100% AST and semantic coverage across all 17 `src/` packages (`EricksonLopez.Specification.*`), exercising every secondary overload, companion factory, SQL AST node, and adapter boundary.

## Key APIs Demonstrated

- **`ExpressionDebugFormatterRegistry.Formatter`**: Thread-safe getter/setter customization and restoration.
- **`ISpecification<T>`**: Explicit interface composition (`And`, `Or`, `Not`) mixing expression-based and custom non-expression specifications.
- **`Specification` (Non-generic Companion)**: `Specification.For`, `True`, `False`, `All`, `BitwiseAnd`, `BitwiseOr`, `LogicalNot`.
- **`BetweenExtensions` & `RangeExtensions`**: `Between`, `InRange`, and `ContainedByRange` evaluated both in-memory and translated into SQL `BetweenPredicateNode` / `RangePredicateNode`.
- **`QuerySpec<T>` & `QuerySpec<T, TResult>`**: `ResetOrderBy`, `ResetOrderByDescending`, `ClearOrdering`, `Where(IExpressionSpecification<T>)`, `CursorClause<T>` constructor, and `QuerySpecExtensions` (`HasCriteria`, `HasOrdering`, `HasPagination`, `BuildCombinedPredicate`).
- **`QuerySpecLinqExtensions`**: `Count(QuerySpec<T>)`, `Any(QuerySpec<T>)`, and `ApplyCriteriaOnly(QuerySpec<T>)`.
- **`EricksonLopez.Specification.Sql`**: `FullTextPredicateNode.ValidateLanguageIdentifier`, `ColumnComparisonPredicateNode`, `BooleanConstantPredicateNode`, `SqlQuery.Empty`, `QuerySpecTranslator<T>(tableName, resolver, schemaName)`, and 4-arg `QueryPlanCache.TryGetPlan` / `SetPlan`.
- **`EricksonLopez.Specification.EntityFrameworkCore` & `Result`**: `EfReadRepository<TEntity>`, `ISpecificationEvaluator`, `CountResultAsync`, `AnyResultAsync`, and `ListResultAsync<T, TResult>`.
- **`EricksonLopez.Specification.MongoDB`**: Full `MongoReadRepository<TDocument>` contract including `LongCountAsync`.

## Running Example

See [Level11_ApiCoverageGate.cs](../../samples/Showcase/Levels/Level11_ApiCoverageGate.cs).
