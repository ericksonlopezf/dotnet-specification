// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using EricksonLopez.Specification.Linq.Internal;

namespace EricksonLopez.Specification.Linq;

/// <summary>
/// Provides extension methods for applying <see cref="QuerySpec{T}"/> and <see cref="ISpecification{T}"/>
/// to <see cref="IQueryable{T}"/> and <see cref="IEnumerable{T}"/> sources.
/// </summary>
public static class QuerySpecLinqExtensions
{
    private static readonly MethodInfo ComparableCompareToMethod =
        typeof(IComparable).GetMethod(nameof(IComparable.CompareTo), [typeof(object)])!;

    private static readonly MethodInfo StringCompareMethod =
        typeof(string).GetMethod(nameof(string.Compare), [typeof(string), typeof(string)])!;

    private static readonly ConditionalWeakTable<object, Delegate> _compiledPredicateCache = new();

    /// <summary>
    /// Applies a <see cref="QuerySpec{T}"/> to an <see cref="IQueryable{T}"/> source.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="source">The source queryable.</param>
    /// <param name="spec">The specification to apply.</param>
    /// <returns>A queryable with all specification criteria, ordering, and pagination applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="spec"/> is <see langword="null"/>.</exception>
    public static IQueryable<T> Apply<T>(this IQueryable<T> source, QuerySpec<T> spec)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(spec);

        var query = ApplyFiltersAndCursor(source, spec.Criteria, spec.Cursor);
        query = ApplyOrdering(query, spec.OrderClauses, spec.Cursor);

        if (spec.IsDistinct)
        {
            query = query.Distinct();
        }

        if (spec.SkipCount.HasValue)
        {
            query = query.Skip(spec.SkipCount.Value);
        }

        if (spec.TakeCount.HasValue)
        {
            query = query.Take(spec.TakeCount.Value);
        }

        return query;
    }

    /// <summary>
    /// Applies a projected <see cref="QuerySpec{T, TResult}"/> to an <see cref="IQueryable{T}"/> source.
    /// </summary>
    /// <typeparam name="T">The source entity type.</typeparam>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="source">The source queryable.</param>
    /// <param name="spec">The projected specification to apply.</param>
    /// <returns>A queryable of projected results.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="spec"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="spec"/> does not define a projection selector.</exception>
    public static IQueryable<TResult> Apply<T, TResult>(
        this IQueryable<T> source,
        QuerySpec<T, TResult> spec)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(spec);

        if (spec.Selector is null)
        {
            throw new InvalidOperationException(
                "Projected QuerySpec<T, TResult> must define a Selector expression. " +
                "Use QuerySpec<T> if no projection is needed.");
        }

        var query = ApplyFiltersAndCursor(source, spec.Criteria, spec.Cursor);
        query = ApplyOrdering(query, spec.OrderClauses, spec.Cursor);

        var projected = query.Select(spec.Selector);

        if (spec.IsDistinct)
        {
            projected = projected.Distinct();
        }

        if (spec.SkipCount.HasValue)
        {
            projected = projected.Skip(spec.SkipCount.Value);
        }

        if (spec.TakeCount.HasValue)
        {
            projected = projected.Take(spec.TakeCount.Value);
        }

        return projected;
    }

    /// <summary>
    /// Calculates the total number of elements matching the filter criteria (and <see cref="QuerySpec{T}.IsDistinct"/>) of a <see cref="QuerySpec{T}"/>,
    /// ignoring pagination (<c>Skip</c>/<c>Take</c>/<c>Page</c>) and ordering clauses.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="source">The source queryable.</param>
    /// <param name="spec">The query specification whose filter criteria to count.</param>
    /// <returns>The total count of matching elements.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="spec"/> is <see langword="null"/>.</exception>
    public static int Count<T>(this IQueryable<T> source, QuerySpec<T> spec)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(spec);

        var query = ApplyFiltersOnly(source, spec.Criteria);
        if (spec.IsDistinct)
        {
            query = query.Distinct();
        }

        return query.Count();
    }

    /// <summary>
    /// Determines whether any element in the source matches the filter criteria of a <see cref="QuerySpec{T}"/>,
    /// ignoring pagination (<c>Skip</c>/<c>Take</c>/<c>Page</c>) and ordering clauses.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="source">The source queryable.</param>
    /// <param name="spec">The query specification whose filter criteria to evaluate.</param>
    /// <returns><see langword="true"/> if at least one element matches; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="spec"/> is <see langword="null"/>.</exception>
    public static bool Any<T>(this IQueryable<T> source, QuerySpec<T> spec)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(spec);

        var query = ApplyFiltersOnly(source, spec.Criteria);
        return query.Any();
    }

    /// <summary>
    /// Applies only the filter criteria (and optional <c>Distinct</c>) of a <see cref="QuerySpec{T}"/> without ordering or pagination.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="source">The source queryable.</param>
    /// <param name="spec">The query specification.</param>
    /// <returns>A filtered <see cref="IQueryable{T}"/> without <c>OrderBy</c>, <c>Skip</c>, or <c>Take</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="spec"/> is <see langword="null"/>.</exception>
    public static IQueryable<T> ApplyCriteriaOnly<T>(this IQueryable<T> source, QuerySpec<T> spec)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(spec);

        var query = ApplyFiltersOnly(source, spec.Criteria);
        if (spec.IsDistinct)
        {
            query = query.Distinct();
        }

        return query;
    }

    private static IQueryable<T> ApplyFiltersOnly<T>(
        IQueryable<T> source,
        ImmutableArray<Expression<Func<T, bool>>> criteria)
    {
        var query = source;
        if (!criteria.IsDefaultOrEmpty)
        {
            foreach (var criterion in criteria)
            {
                query = query.Where(SpanContainsNormalizer.Normalize(criterion));
            }
        }

        return query;
    }

    private static IQueryable<T> ApplyFiltersAndCursor<T>(
        IQueryable<T> source,
        ImmutableArray<Expression<Func<T, bool>>> criteria,
        CursorClause<T>? cursor)
    {
        var query = ApplyFiltersOnly(source, criteria);
        if (cursor is not null)
        {
            var cursorPredicate = BuildCursorPredicate(cursor);
            query = query.Where(cursorPredicate);
        }

        return query;
    }

    private static IQueryable<T> ApplyOrdering<T>(
        IQueryable<T> query,
        ImmutableArray<IOrderClause<T>> orderClauses,
        CursorClause<T>? cursor)
    {
        if (orderClauses.IsDefaultOrEmpty)
        {
            if (cursor is not null)
            {
                var defaultDirection = cursor.Direction == CursorDirection.Before
                    ? OrderDirection.Descending
                    : OrderDirection.Ascending;
                return new OrderClause<T>(cursor.KeySelector, defaultDirection).ApplyOrderBy(query);
            }

            return query;
        }

        bool flipForBackwardSeek = cursor is { Direction: CursorDirection.Before } &&
                                   orderClauses[0].Direction == OrderDirection.Ascending &&
                                   TargetsSameKey(orderClauses[0].KeySelector, cursor.KeySelector);

        IOrderedQueryable<T>? ordered = null;
        for (int i = 0; i < orderClauses.Length; i++)
        {
            var clause = orderClauses[i];
            if (i == 0 && flipForBackwardSeek)
            {
                ordered = new OrderClause<T>(cursor!.KeySelector, OrderDirection.Descending).ApplyOrderBy(query);
            }
            else
            {
                ordered = ordered is null
                    ? clause.ApplyOrderBy(query)
                    : clause.ApplyThenBy(ordered);
            }
        }

        return ordered!;
    }

    private static bool TargetsSameKey(LambdaExpression orderKey, LambdaExpression cursorKey)
    {
        var bodyA = UnwrapConvert(orderKey.Body);
        var bodyB = UnwrapConvert(cursorKey.Body);
        if (bodyA is MemberExpression ma && bodyB is MemberExpression mb)
        {
            return ma.Member == mb.Member;
        }

        return string.Equals(bodyA.ToString(), bodyB.ToString(), StringComparison.Ordinal);
    }

    private static Expression UnwrapConvert(Expression expr)
    {
        while (expr is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } u)
        {
            expr = u.Operand;
        }

        return expr;
    }

    internal static Expression<Func<T, bool>> BuildCursorPredicate<T>(CursorClause<T> cursor)
    {
        ArgumentNullException.ThrowIfNull(cursor);
        if (cursor.Value is null)
        {
            throw new InvalidOperationException("Cursor value cannot be null for keyset pagination.");
        }

        var param = cursor.KeySelector.Parameters[0];
        var body = cursor.KeySelector.Body;

        var actualExpr = body;
        if (body is UnaryExpression { NodeType: ExpressionType.Convert } u)
        {
            actualExpr = u.Operand;
        }

        var underlyingType = Nullable.GetUnderlyingType(actualExpr.Type) ?? actualExpr.Type;
        if (!typeof(IComparable).IsAssignableFrom(underlyingType))
        {
            throw new NotSupportedException(
                $"Keyset cursor pagination on type '{actualExpr.Type.Name}' is not supported. " +
                "Cursor key selector must target a comparable scalar property.");
        }

        var valueConstant = Expression.Constant(cursor.Value, actualExpr.Type);

        Expression comparison;
        if (actualExpr.Type == typeof(string))
        {
            var compareCall = Expression.Call(StringCompareMethod, actualExpr, valueConstant);
            var zero = Expression.Constant(0);
            var cmp = cursor.Direction == CursorDirection.After
                ? Expression.GreaterThan(compareCall, zero)
                : Expression.LessThan(compareCall, zero);
            var notNull = Expression.NotEqual(actualExpr, Expression.Constant(null, typeof(string)));
            comparison = Expression.AndAlso(notNull, cmp);
        }
        else if (SupportsRelationalBinaryOperator(underlyingType))
        {
            comparison = cursor.Direction == CursorDirection.After
                ? Expression.GreaterThan(actualExpr, valueConstant)
                : Expression.LessThan(actualExpr, valueConstant);
        }
        else
        {
            // Fallback for IComparable types without IL > / < operators (e.g., Guid)
            Expression targetComparable = actualExpr.Type.IsValueType
                ? Expression.Convert(actualExpr, typeof(IComparable))
                : actualExpr;
            var boxedValue = Expression.Constant(cursor.Value, typeof(object));
            var compareToCall = Expression.Call(targetComparable, ComparableCompareToMethod, boxedValue);
            var zero = Expression.Constant(0);
            var cmp = cursor.Direction == CursorDirection.After
                ? Expression.GreaterThan(compareToCall, zero)
                : Expression.LessThan(compareToCall, zero);

            if (!actualExpr.Type.IsValueType || Nullable.GetUnderlyingType(actualExpr.Type) is not null)
            {
                var notNull = Expression.NotEqual(actualExpr, Expression.Constant(null, actualExpr.Type));
                comparison = Expression.AndAlso(notNull, cmp);
            }
            else
            {
                comparison = cmp;
            }
        }

        return Expression.Lambda<Func<T, bool>>(comparison, param);
    }

    private static bool SupportsRelationalBinaryOperator(Type underlyingType)
    {
        return underlyingType.IsPrimitive ||
               underlyingType == typeof(decimal) ||
               underlyingType == typeof(DateTime) ||
               underlyingType == typeof(DateTimeOffset) ||
               underlyingType == typeof(TimeSpan) ||
               underlyingType == typeof(DateOnly) ||
               underlyingType == typeof(TimeOnly);
    }

    /// <summary>
    /// Determines whether any element in the source satisfies the specified specification predicate.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="source">The source queryable sequence.</param>
    /// <param name="specification">The expression specification whose predicate is evaluated.</param>
    /// <returns><see langword="true"/> if at least one element satisfies <paramref name="specification"/>; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    [OverloadResolutionPriority(1)]
    public static bool Any<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        this IQueryable<T> source,
        IExpressionSpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);
        return source.Any(SpanContainsNormalizer.Normalize(specification.ToExpression()));
    }

    /// <summary>
    /// Calculates the number of elements in the source that satisfy the specified specification predicate.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="source">The source queryable sequence.</param>
    /// <param name="specification">The expression specification whose predicate is evaluated.</param>
    /// <returns>The number of elements in <paramref name="source"/> that satisfy <paramref name="specification"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    [OverloadResolutionPriority(1)]
    public static int Count<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        this IQueryable<T> source,
        IExpressionSpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);
        return source.Count(SpanContainsNormalizer.Normalize(specification.ToExpression()));
    }

    /// <summary>
    /// Filters a sequence of values based on a predicate defined by an expression specification.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="source">The source queryable sequence.</param>
    /// <param name="specification">The expression specification defining the filter predicate.</param>
    /// <returns>An <see cref="IQueryable{T}"/> containing elements from <paramref name="source"/> that satisfy <paramref name="specification"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    public static IQueryable<T> Where<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        this IQueryable<T> source,
        IExpressionSpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);
        return source.Where(SpanContainsNormalizer.Normalize(specification.ToExpression()));
    }

    /// <summary>
    /// Determines whether all elements in the source satisfy the specified specification predicate.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="source">The source queryable sequence.</param>
    /// <param name="specification">The expression specification whose predicate is evaluated.</param>
    /// <returns><see langword="true"/> if every element in <paramref name="source"/> satisfies <paramref name="specification"/>; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    public static bool All<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        this IQueryable<T> source,
        IExpressionSpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);
        return source.All(SpanContainsNormalizer.Normalize(specification.ToExpression()));
    }

    /// <summary>
    /// Returns the first element of a sequence that satisfies an expression specification, or a default value if no such element is found.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="source">The source queryable sequence.</param>
    /// <param name="specification">The expression specification whose predicate is evaluated.</param>
    /// <returns>The first matching element, or <see langword="default"/> if no element satisfies <paramref name="specification"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    public static T? FirstOrDefault<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        this IQueryable<T> source,
        IExpressionSpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);
        return source.FirstOrDefault(SpanContainsNormalizer.Normalize(specification.ToExpression()));
    }

    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode",
        Justification = "Guarded by RuntimeFeature.IsDynamicCodeCompiled; Native AOT falls back to IsSatisfiedBy.")]
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "Guarded by RuntimeFeature.IsDynamicCodeCompiled and DynamicallyAccessedMembers on T.")]
    private static Func<T, bool> GetPredicate<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        ISpecification<T> specification)
    {
        if (RuntimeFeature.IsDynamicCodeCompiled && specification is IExpressionSpecification<T> exprSpec)
        {
            if (!_compiledPredicateCache.TryGetValue(exprSpec, out var cached))
            {
                cached = exprSpec.ToCompiledPredicate();
                _compiledPredicateCache.AddOrUpdate(exprSpec, cached);
            }

            return (Func<T, bool>)cached;
        }

        return specification.IsSatisfiedBy;
    }

    /// <summary>
    /// Filters an in-memory sequence of values based on a domain specification.
    /// </summary>
    /// <typeparam name="T">The candidate type.</typeparam>
    /// <param name="source">The source enumerable sequence.</param>
    /// <param name="specification">The domain specification to evaluate against each element.</param>
    /// <returns>An <see cref="IEnumerable{T}"/> containing elements that satisfy <paramref name="specification"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    public static IEnumerable<T> Where<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        this IEnumerable<T> source,
        ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);
        return Enumerable.Where(source, GetPredicate(specification));
    }

    /// <summary>
    /// Determines whether any element of an in-memory sequence satisfies a domain specification.
    /// </summary>
    /// <typeparam name="T">The candidate type.</typeparam>
    /// <param name="source">The source enumerable sequence.</param>
    /// <param name="specification">The domain specification to evaluate.</param>
    /// <returns><see langword="true"/> if at least one element satisfies <paramref name="specification"/>; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    public static bool Any<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        this IEnumerable<T> source,
        ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);
        return Enumerable.Any(source, GetPredicate(specification));
    }

    /// <summary>
    /// Determines whether all elements of an in-memory sequence satisfy a domain specification.
    /// </summary>
    /// <typeparam name="T">The candidate type.</typeparam>
    /// <param name="source">The source enumerable sequence.</param>
    /// <param name="specification">The domain specification to evaluate.</param>
    /// <returns><see langword="true"/> if every element in <paramref name="source"/> satisfies <paramref name="specification"/>; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    public static bool All<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        this IEnumerable<T> source,
        ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);
        return Enumerable.All(source, GetPredicate(specification));
    }

    /// <summary>
    /// Returns the number of elements in an in-memory sequence that satisfy a domain specification.
    /// </summary>
    /// <typeparam name="T">The candidate type.</typeparam>
    /// <param name="source">The source enumerable sequence.</param>
    /// <param name="specification">The domain specification to evaluate.</param>
    /// <returns>The count of elements in <paramref name="source"/> that satisfy <paramref name="specification"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    public static int Count<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        this IEnumerable<T> source,
        ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);
        return Enumerable.Count(source, GetPredicate(specification));
    }

    /// <summary>
    /// Returns the first element of an in-memory sequence that satisfies a domain specification, or a default value if no such element is found.
    /// </summary>
    /// <typeparam name="T">The candidate type.</typeparam>
    /// <param name="source">The source enumerable sequence.</param>
    /// <param name="specification">The domain specification to evaluate.</param>
    /// <returns>The first matching element, or <see langword="default"/> if no element satisfies <paramref name="specification"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    public static T? FirstOrDefault<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        this IEnumerable<T> source,
        ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);
        return Enumerable.FirstOrDefault(source, GetPredicate(specification));
    }
}
