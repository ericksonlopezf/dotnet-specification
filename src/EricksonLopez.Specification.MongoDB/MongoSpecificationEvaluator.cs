// Copyright © Erickson Lopez. MIT License.
using System;
using System.Linq.Expressions;
using System.Reflection;
using EricksonLopez.Specification.MongoDB.Internal;
using MongoDB.Driver;

namespace EricksonLopez.Specification.MongoDB;

/// <summary>
/// Evaluates and compiles <see cref="QuerySpec{T}"/> descriptors into MongoDB filter and sort definitions.
/// </summary>
public static class MongoSpecificationEvaluator
{
    private static readonly MethodInfo StringCompareMethod =
        typeof(string).GetMethod(nameof(string.Compare), [typeof(string), typeof(string)])!;

    private static readonly MethodInfo ComparableCompareToObjectMethod =
        typeof(IComparable).GetMethod(nameof(IComparable.CompareTo), [typeof(object)])!;

    /// <summary>
    /// Builds a MongoDB <see cref="FilterDefinition{TDocument}"/> from the specified specification criteria and keyset cursor.
    /// </summary>
    /// <typeparam name="TDocument">The MongoDB document type.</typeparam>
    /// <param name="specification">The query specification.</param>
    /// <returns>A combined <see cref="FilterDefinition{TDocument}"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="specification"/> defines a cursor whose value is <see langword="null"/> or incompatible with the cursor key selector.</exception>
    /// <exception cref="NotSupportedException"><paramref name="specification"/> defines a cursor whose key type does not support relational ordering.</exception>
    public static FilterDefinition<TDocument> GetFilter<TDocument>(QuerySpec<TDocument> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        var builder = Builders<TDocument>.Filter;
        var filter = builder.Empty;

        if (!specification.Criteria.IsDefaultOrEmpty)
        {
            foreach (var criterion in specification.Criteria)
            {
                var rewritten = MongoFullTextExpressionRewriter.Instance.Rewrite(criterion);
                filter &= builder.Where(rewritten);
            }
        }

        if (specification.Cursor is { } cursor)
        {
            var cursorPredicate = BuildCursorPredicate(cursor);
            filter &= builder.Where(cursorPredicate);
        }

        return filter;
    }

    /// <summary>
    /// Builds MongoDB filter criteria ignoring keyset pagination cursors (used for total count queries).
    /// </summary>
    internal static FilterDefinition<TDocument> GetCriteriaOnlyFilter<TDocument>(QuerySpec<TDocument> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return specification.Cursor is null
            ? GetFilter(specification)
            : GetFilter(specification with { Cursor = null });
    }

    /// <summary>
    /// Builds a MongoDB <see cref="SortDefinition{TDocument}"/> from the specified specification ordering expressions and keyset cursor.
    /// </summary>
    /// <typeparam name="TDocument">The MongoDB document type.</typeparam>
    /// <param name="specification">The query specification.</param>
    /// <returns>A combined <see cref="SortDefinition{TDocument}"/>, or <see langword="null"/> if no order or cursor was specified.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    public static SortDefinition<TDocument>? GetSort<TDocument>(QuerySpec<TDocument> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        var builder = Builders<TDocument>.Sort;

        if (specification.OrderClauses.IsDefaultOrEmpty)
        {
            if (specification.Cursor is not { } cursorOnly)
            {
                return null;
            }

            var cursorField = new ExpressionFieldDefinition<TDocument>(cursorOnly.KeySelector);
            return cursorOnly.Direction == CursorDirection.After
                ? builder.Ascending(cursorField)
                : builder.Descending(cursorField);
        }

        SortDefinition<TDocument>? combinedSort = null;
        for (int i = 0; i < specification.OrderClauses.Length; i++)
        {
            var order = specification.OrderClauses[i];
            var effectiveDirection = order.Direction;

            if (i == 0 &&
                specification.Cursor is { Direction: CursorDirection.Before } beforeCursor &&
                effectiveDirection == OrderDirection.Ascending &&
                AreSameKeyMember(order.KeySelector, beforeCursor.KeySelector))
            {
                effectiveDirection = OrderDirection.Descending;
            }

            var sortDef = effectiveDirection == OrderDirection.Ascending
                ? builder.Ascending(new ExpressionFieldDefinition<TDocument>(order.KeySelector))
                : builder.Descending(new ExpressionFieldDefinition<TDocument>(order.KeySelector));

            combinedSort = combinedSort is null ? sortDef : builder.Combine(combinedSort, sortDef);
        }

        return combinedSort;
    }

    /// <summary>
    /// Applies specification criteria, keyset cursor, sorting, diagnostic comment tag, and pagination to an <see cref="IFindFluent{TDocument, TDocument}"/> query.
    /// </summary>
    /// <typeparam name="TDocument">The MongoDB document type.</typeparam>
    /// <param name="findFluent">The source fluent find instance.</param>
    /// <param name="specification">The query specification.</param>
    /// <returns>The configured fluent find query.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="findFluent"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="specification"/> has <see cref="QuerySpec{T}.IsDistinct"/> enabled.</exception>
    public static IFindFluent<TDocument, TDocument> ApplySpecification<TDocument>(
        this IFindFluent<TDocument, TDocument> findFluent,
        QuerySpec<TDocument> specification)
    {
        ArgumentNullException.ThrowIfNull(findFluent);
        ArgumentNullException.ThrowIfNull(specification);

        if (specification.IsDistinct)
        {
            throw new NotSupportedException(
                "Unprojected Distinct queries are not supported by MongoDB Find pipelines. Use IMongoCollection.DistinctAsync instead.");
        }

        var filter = GetFilter(specification);
        if (filter != Builders<TDocument>.Filter.Empty)
        {
            findFluent.Filter = (findFluent.Filter is null || findFluent.Filter == Builders<TDocument>.Filter.Empty)
                ? filter
                : Builders<TDocument>.Filter.And(findFluent.Filter, filter);
        }

        if (!string.IsNullOrWhiteSpace(specification.Tag) && findFluent.Options is not null)
        {
            findFluent.Options.Comment = specification.Tag;
        }

        var sort = GetSort(specification);
        if (sort is not null)
        {
            findFluent = findFluent.Sort(sort);
        }

        if (specification.SkipCount.HasValue)
        {
            findFluent = findFluent.Skip(specification.SkipCount.Value);
        }

        if (specification.TakeCount.HasValue)
        {
            findFluent = findFluent.Limit(specification.TakeCount.Value);
        }

        return findFluent;
    }

    /// <summary>
    /// Configures a find query on the specified collection using the criteria, keyset cursor, ordering, and pagination from a <see cref="QuerySpec{T}"/>
    /// without duplicating filters.
    /// </summary>
    /// <typeparam name="TDocument">The MongoDB document type.</typeparam>
    /// <param name="collection">The source MongoDB collection.</param>
    /// <param name="specification">The query specification.</param>
    /// <returns>A configured fluent find instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="specification"/> has <see cref="QuerySpec{T}.IsDistinct"/> enabled.</exception>
    public static IFindFluent<TDocument, TDocument> Find<TDocument>(
        this IMongoCollection<TDocument> collection,
        QuerySpec<TDocument> specification)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(specification);

        var findFluent = collection.Find(Builders<TDocument>.Filter.Empty);
        return findFluent.ApplySpecification(specification);
    }

    private static Expression<Func<TDocument, bool>> BuildCursorPredicate<TDocument>(CursorClause<TDocument> cursor)
    {
        if (cursor.Value is null)
        {
            throw new ArgumentException("Cursor threshold value cannot be null.", nameof(cursor));
        }

        var keyBody = UnwrapObjectConvert(cursor.KeySelector.Body);
        var keyType = keyBody.Type;
        var underlyingType = Nullable.GetUnderlyingType(keyType) ?? keyType;

        if (!underlyingType.IsInstanceOfType(cursor.Value))
        {
            throw new ArgumentException(
                $"Cursor value of type '{cursor.Value.GetType().Name}' is not compatible with key selector type '{keyType.Name}'.",
                nameof(cursor));
        }

        var valueConstant = Expression.Constant(cursor.Value, keyType);
        Expression comparison;

        if (underlyingType == typeof(string))
        {
            var compareCall = Expression.Call(StringCompareMethod, keyBody, valueConstant);
            var zero = Expression.Constant(0);
            var cmp = cursor.Direction == CursorDirection.After
                ? Expression.GreaterThan(compareCall, zero)
                : Expression.LessThan(compareCall, zero);
            comparison = Expression.AndAlso(
                Expression.NotEqual(keyBody, Expression.Constant(null, typeof(string))),
                cmp);
        }
        else
        {
            comparison = TryBuildDirectComparison(keyBody, valueConstant, cursor.Direction)
                ?? BuildComparableComparison(keyBody, cursor.Value, underlyingType, cursor.Direction);
        }

        return Expression.Lambda<Func<TDocument, bool>>(comparison, cursor.KeySelector.Parameters);
    }

    private static BinaryExpression? TryBuildDirectComparison(
        Expression left,
        Expression right,
        CursorDirection direction)
    {
        try
        {
            return direction == CursorDirection.After
                ? Expression.GreaterThan(left, right)
                : Expression.LessThan(left, right);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static BinaryExpression BuildComparableComparison(
        Expression left,
        object cursorValue,
        Type underlyingType,
        CursorDirection direction)
    {
        if (!typeof(IComparable).IsAssignableFrom(underlyingType))
        {
            throw new NotSupportedException($"Cursor key type '{underlyingType.Name}' does not support relational ordering.");
        }

        Expression unboxed = left.Type != underlyingType
            ? Expression.Convert(left, underlyingType)
            : left;

        var target = Expression.Convert(unboxed, typeof(IComparable));
        var arg = Expression.Constant(cursorValue, typeof(object));
        var call = Expression.Call(target, ComparableCompareToObjectMethod, arg);
        var zero = Expression.Constant(0);
        var cmp = direction == CursorDirection.After
            ? Expression.GreaterThan(call, zero)
            : Expression.LessThan(call, zero);

        if (left.Type != underlyingType || !left.Type.IsValueType)
        {
            var notNullGuard = Expression.NotEqual(left, Expression.Constant(null, left.Type));
            return Expression.AndAlso(notNullGuard, cmp);
        }

        return cmp;
    }

    private static Expression UnwrapObjectConvert(Expression expression)
    {
        while (expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary &&
               unary.Type == typeof(object))
        {
            expression = unary.Operand;
        }

        return expression;
    }

    private static bool AreSameKeyMember(LambdaExpression first, LambdaExpression second)
    {
        var firstBody = UnwrapObjectConvert(first.Body);
        var secondBody = UnwrapObjectConvert(second.Body);
        return firstBody is MemberExpression m1 &&
               secondBody is MemberExpression m2 &&
               m1.Member == m2.Member;
    }
}
