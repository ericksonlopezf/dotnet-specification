// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Linq.Expressions;
using System.Reflection;

namespace EricksonLopez.Specification;

/// <summary>
/// Represents an immutable query specification descriptor defining criteria, ordering, pagination, and projection from <typeparamref name="T"/> to <typeparamref name="TResult"/>.
/// </summary>
/// <typeparam name="T">The source entity type.</typeparam>
/// <typeparam name="TResult">The projected result type.</typeparam>
/// <remarks>
/// This type is immutable and thread-safe. Combinator methods return a new instance without mutating the original.
/// </remarks>
public sealed record QuerySpec<T, TResult>
{
    /// <summary>Gets an empty specification with no constraints.</summary>
    public static readonly QuerySpec<T, TResult> Empty = new();

    private static readonly MethodInfo StringContainsMethod =
        typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;

    private static readonly ConstantExpression NullStringConstant =
        Expression.Constant(null, typeof(string));

    private readonly ImmutableArray<Expression<Func<T, bool>>> _criteria = [];
    private readonly ImmutableArray<IOrderClause<T>> _orderClauses = [];

    /// <summary>Gets the filter predicates combined using logical AND.</summary>
    public ImmutableArray<Expression<Func<T, bool>>> Criteria
    {
        get => _criteria.IsDefault ? [] : _criteria;
        init => _criteria = value.IsDefault ? [] : value;
    }

    /// <summary>Gets the ordering clauses applied in sequence.</summary>
    public ImmutableArray<IOrderClause<T>> OrderClauses
    {
        get => _orderClauses.IsDefault ? [] : _orderClauses;
        init => _orderClauses = value.IsDefault ? [] : value;
    }

    /// <summary>Gets the projection expression from <typeparamref name="T"/> to <typeparamref name="TResult"/>.</summary>
    public Expression<Func<T, TResult>>? Selector { get; init; }

    /// <summary>Gets the number of records to skip for offset-based pagination.</summary>
    public int? SkipCount { get; init; }

    /// <summary>Gets the maximum number of records to return.</summary>
    public int? TakeCount { get; init; }

    /// <summary>Gets a value indicating whether duplicate results should be eliminated.</summary>
    public bool IsDistinct { get; init; }

    /// <summary>Gets the diagnostic query tag or comment, if configured.</summary>
    public string? Tag { get; init; }

    /// <summary>Gets the cursor clause for keyset pagination, if configured.</summary>
    public CursorClause<T>? Cursor { get; init; }

    /// <summary>
    /// Creates a new specification configured for keyset pagination seeking records after the specified cursor.
    /// </summary>
    /// <typeparam name="TKey">The type of the cursor key.</typeparam>
    /// <param name="keySelector">The key selector expression.</param>
    /// <param name="cursorValue">The cursor value to seek after.</param>
    /// <param name="take">The number of records to return.</param>
    /// <returns>A new specification with the cursor and limit applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> or <paramref name="cursorValue"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="take"/> is less than 1.</exception>
    public QuerySpec<T, TResult> SeekAfter<TKey>(Expression<Func<T, TKey>> keySelector, TKey cursorValue, int take) =>
        WithCursor(keySelector, cursorValue, CursorDirection.After, take);

    /// <summary>
    /// Creates a new specification configured for keyset pagination seeking records before the specified cursor.
    /// </summary>
    /// <typeparam name="TKey">The type of the cursor key.</typeparam>
    /// <param name="keySelector">The key selector expression.</param>
    /// <param name="cursorValue">The cursor value to seek before.</param>
    /// <param name="take">The number of records to return.</param>
    /// <returns>A new specification with the cursor and limit applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> or <paramref name="cursorValue"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="take"/> is less than 1.</exception>
    public QuerySpec<T, TResult> SeekBefore<TKey>(Expression<Func<T, TKey>> keySelector, TKey cursorValue, int take) =>
        WithCursor(keySelector, cursorValue, CursorDirection.Before, take);

    /// <summary>
    /// Creates a new specification with keyset pagination applied.
    /// </summary>
    /// <typeparam name="TKey">The type of the cursor key.</typeparam>
    /// <param name="keySelector">The key selector expression.</param>
    /// <param name="cursorValue">The cursor value.</param>
    /// <param name="direction">The seek direction.</param>
    /// <param name="take">The maximum number of records to return.</param>
    /// <returns>A new specification with keyset pagination applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> or <paramref name="cursorValue"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="take"/> is less than 1.</exception>
    public QuerySpec<T, TResult> WithCursor<TKey>(
        Expression<Func<T, TKey>> keySelector,
        TKey cursorValue,
        CursorDirection direction,
        int take)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        if (cursorValue is null)
        {
            throw new ArgumentNullException(nameof(cursorValue));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);

        var clause = new CursorClause<T>(ConvertKeySelector(keySelector), cursorValue, direction);
        return this with { Cursor = clause, TakeCount = take, SkipCount = null };
    }

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> with an additional AND predicate.
    /// </summary>
    /// <param name="predicate">The predicate to add.</param>
    /// <returns>A new specification with the predicate appended to the criteria.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    public QuerySpec<T, TResult> Where(Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return this with { Criteria = Criteria.Add(predicate) };
    }

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> with a null-safe search filter across one or more string properties using logical OR.
    /// </summary>
    /// <param name="searchPhrase">The search term to look for. The comparison is case-sensitive (uses <see cref="string.Contains(string)"/>).</param>
    /// <param name="propertySelectors">The string property selectors to search within.</param>
    /// <returns>A new specification with the search criteria applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="searchPhrase"/>, <paramref name="propertySelectors"/>, or any element of <paramref name="propertySelectors"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="propertySelectors"/> is empty.</exception>
    public QuerySpec<T, TResult> Search(string searchPhrase, params Expression<Func<T, string?>>[] propertySelectors)
    {
        ArgumentNullException.ThrowIfNull(searchPhrase);
        ArgumentNullException.ThrowIfNull(propertySelectors);
        if (propertySelectors.Length == 0)
        {
            throw new ArgumentException("At least one property selector must be provided.", nameof(propertySelectors));
        }

        var first = propertySelectors[0];
        ArgumentNullException.ThrowIfNull(first);
        var param = first.Parameters[0];
        var phraseExpr = Expression.Constant(searchPhrase, typeof(string));

        Expression? combined = null;
        foreach (var selector in propertySelectors)
        {
            ArgumentNullException.ThrowIfNull(selector);
            var replacedBody = ReplaceParameter(selector.Body, selector.Parameters[0], param);
            var notNull = Expression.NotEqual(replacedBody, NullStringConstant);
            var call = Expression.Call(replacedBody, StringContainsMethod, phraseExpr);
            var guarded = Expression.AndAlso(notNull, call);
            combined = combined is null ? guarded : Expression.OrElse(combined, guarded);
        }

        var lambda = Expression.Lambda<Func<T, bool>>(combined!, param);
        return Where(lambda);
    }

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> with the specified diagnostic query tag applied.
    /// </summary>
    /// <param name="tag">The diagnostic query tag or comment.</param>
    /// <returns>A new specification with the tag applied.</returns>
    /// <exception cref="ArgumentException"><paramref name="tag"/> is <see langword="null"/>, whitespace, or contains null characters.</exception>
    public QuerySpec<T, TResult> TagWith(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        if (tag.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("Query tag cannot contain null characters.", nameof(tag));
        }

        return this with { Tag = tag };
    }

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> with the specified projection.
    /// </summary>
    /// <param name="selector">The projection expression.</param>
    /// <returns>A new specification with the projection applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    public QuerySpec<T, TResult> Select(Expression<Func<T, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        return this with { Selector = selector };
    }

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> with an ascending order clause appended to <see cref="OrderClauses"/>.
    /// </summary>
    /// <typeparam name="TKey">The type of the ordering key.</typeparam>
    /// <param name="keySelector">The key selector.</param>
    /// <returns>A new specification with the ordering clause appended.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public QuerySpec<T, TResult> OrderBy<TKey>(Expression<Func<T, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        var clause = new OrderClause<T, TKey>(keySelector, OrderDirection.Ascending);
        return this with { OrderClauses = OrderClauses.Add(clause) };
    }

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> with a descending order clause appended to <see cref="OrderClauses"/>.
    /// </summary>
    /// <typeparam name="TKey">The type of the ordering key.</typeparam>
    /// <param name="keySelector">The key selector.</param>
    /// <returns>A new specification with the ordering clause appended.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public QuerySpec<T, TResult> OrderByDescending<TKey>(Expression<Func<T, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        var clause = new OrderClause<T, TKey>(keySelector, OrderDirection.Descending);
        return this with { OrderClauses = OrderClauses.Add(clause) };
    }

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> replacing any existing ordering clauses with a single ascending order.
    /// </summary>
    /// <typeparam name="TKey">The type of the ordering key.</typeparam>
    /// <param name="keySelector">The key selector.</param>
    /// <returns>A new specification with primary ascending order replaced.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public QuerySpec<T, TResult> ResetOrderBy<TKey>(Expression<Func<T, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        return this with { OrderClauses = [new OrderClause<T, TKey>(keySelector, OrderDirection.Ascending)] };
    }

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> replacing any existing ordering clauses with a single descending order.
    /// </summary>
    /// <typeparam name="TKey">The type of the ordering key.</typeparam>
    /// <param name="keySelector">The key selector.</param>
    /// <returns>A new specification with primary descending order replaced.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public QuerySpec<T, TResult> ResetOrderByDescending<TKey>(Expression<Func<T, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        return this with { OrderClauses = [new OrderClause<T, TKey>(keySelector, OrderDirection.Descending)] };
    }

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> with all ordering clauses cleared.
    /// </summary>
    /// <returns>A new specification with empty <see cref="OrderClauses"/>.</returns>
    public QuerySpec<T, TResult> ClearOrdering() => this with { OrderClauses = [] };

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> with a secondary ascending order applied.
    /// </summary>
    /// <typeparam name="TKey">The type of the sort key.</typeparam>
    /// <param name="keySelector">A function to extract a key from an element.</param>
    /// <returns>A new specification with the secondary ordering applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public QuerySpec<T, TResult> ThenBy<TKey>(Expression<Func<T, TKey>> keySelector) =>
        OrderBy(keySelector);

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> with a secondary descending order applied.
    /// </summary>
    /// <typeparam name="TKey">The type of the sort key.</typeparam>
    /// <param name="keySelector">A function to extract a key from an element.</param>
    /// <returns>A new specification with the secondary descending ordering applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public QuerySpec<T, TResult> ThenByDescending<TKey>(Expression<Func<T, TKey>> keySelector) =>
        OrderByDescending(keySelector);

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> with offset-based pagination applied, clearing any active keyset cursor.
    /// </summary>
    /// <param name="page">The 1-based page number.</param>
    /// <param name="pageSize">The number of records per page. Must be positive.</param>
    /// <returns>A new specification with pagination applied.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="page"/> or <paramref name="pageSize"/> is less than 1, or the calculated skip offset overflows <see cref="int.MaxValue"/>.
    /// </exception>
    public QuerySpec<T, TResult> Page(int page, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        long skip = (long)(page - 1) * pageSize;
        if (skip > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(page), "The calculated skip offset exceeds Int32.MaxValue.");
        }

        return this with
        {
            SkipCount = (int)skip,
            TakeCount = pageSize,
            Cursor = null
        };
    }

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> that skips the first <paramref name="count"/> records, clearing any active keyset cursor.
    /// </summary>
    /// <param name="count">The number of records to skip. Must be non-negative.</param>
    /// <returns>A new specification with the skip count applied.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public QuerySpec<T, TResult> Skip(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return this with { SkipCount = count, Cursor = null };
    }

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> that returns at most <paramref name="count"/> records.
    /// </summary>
    /// <param name="count">The maximum number of records to return. Must be positive.</param>
    /// <returns>A new specification with the take count applied.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than 1.</exception>
    public QuerySpec<T, TResult> Take(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        return this with { TakeCount = count };
    }

    /// <summary>
    /// Creates a new <see cref="QuerySpec{T, TResult}"/> that eliminates duplicate results.
    /// </summary>
    /// <returns>A new specification with distinct enabled.</returns>
    public QuerySpec<T, TResult> Distinct() => this with { IsDistinct = true };

    /// <summary>
    /// Determines whether the specified <see cref="QuerySpec{T, TResult}"/> is structurally equal to the current instance.
    /// </summary>
    /// <param name="other">The <see cref="QuerySpec{T, TResult}"/> instance to compare with the current instance.</param>
    /// <returns><see langword="true"/> if the specified specification is structurally equal to this instance; otherwise, <see langword="false"/>.</returns>
    public bool Equals(QuerySpec<T, TResult>? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (SkipCount != other.SkipCount ||
            TakeCount != other.TakeCount ||
            IsDistinct != other.IsDistinct ||
            !string.Equals(Tag, other.Tag, StringComparison.Ordinal) ||
            !Equals(Cursor, other.Cursor))
        {
            return false;
        }

        if (!ReferenceEquals(Selector, other.Selector))
        {
            if (Selector is null || other.Selector is null)
            {
                return false;
            }

            if (!string.Equals(ExpressionDebugFormatterRegistry.Format(Selector), ExpressionDebugFormatterRegistry.Format(other.Selector), StringComparison.Ordinal))
            {
                return false;
            }
        }

        var criteriaA = Criteria;
        var criteriaB = other.Criteria;
        if (criteriaA.Length != criteriaB.Length)
        {
            return false;
        }

        for (int i = 0; i < criteriaA.Length; i++)
        {
            if (!ReferenceEquals(criteriaA[i], criteriaB[i]) &&
                !string.Equals(ExpressionDebugFormatterRegistry.Format(criteriaA[i]), ExpressionDebugFormatterRegistry.Format(criteriaB[i]), StringComparison.Ordinal))
            {
                return false;
            }
        }

        var ordersA = OrderClauses;
        var ordersB = other.OrderClauses;
        if (ordersA.Length != ordersB.Length)
        {
            return false;
        }

        for (int i = 0; i < ordersA.Length; i++)
        {
            if (!Equals(ordersA[i], ordersB[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(SkipCount);
        hash.Add(TakeCount);
        hash.Add(IsDistinct);
        hash.Add(Tag, StringComparer.Ordinal);
        hash.Add(Cursor);
        if (Selector is not null)
        {
            hash.Add(ExpressionDebugFormatterRegistry.Format(Selector), StringComparer.Ordinal);
        }

        foreach (var criterion in Criteria)
        {
            hash.Add(ExpressionDebugFormatterRegistry.Format(criterion), StringComparer.Ordinal);
        }

        foreach (var order in OrderClauses)
        {
            hash.Add(order);
        }

        return hash.ToHashCode();
    }

    private static Expression<Func<T, object?>> ConvertKeySelector<TKey>(Expression<Func<T, TKey>> keySelector)
    {
        var param = keySelector.Parameters[0];
        var body = Expression.Convert(keySelector.Body, typeof(object));
        return Expression.Lambda<Func<T, object?>>(body, param);
    }

    private static Expression ReplaceParameter(Expression expression, ParameterExpression source, ParameterExpression target)
        => ParameterReplacer.Replace(expression, source, target);
}
