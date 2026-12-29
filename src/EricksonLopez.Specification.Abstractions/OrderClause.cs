// Copyright © Erickson Lopez. MIT License.
using System;
using System.Linq;
using System.Linq.Expressions;

namespace EricksonLopez.Specification;

/// <summary>
/// Represents an untyped ordering clause retained for backward compatibility.
/// </summary>
/// <typeparam name="T">The entity type being ordered.</typeparam>
public sealed class OrderClause<T> : IOrderClause<T>, IEquatable<OrderClause<T>>
{
    /// <summary>Gets the key selector expression for ordering.</summary>
    public Expression<Func<T, object?>> KeySelector { get; }

    /// <summary>Gets the ordering direction.</summary>
    public OrderDirection Direction { get; }

    LambdaExpression IOrderClause<T>.KeySelector => KeySelector;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderClause{T}"/> class.
    /// </summary>
    /// <param name="keySelector">The key selector expression.</param>
    /// <param name="direction">The ordering direction.</param>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public OrderClause(Expression<Func<T, object?>> keySelector, OrderDirection direction)
    {
        KeySelector = keySelector ?? throw new ArgumentNullException(nameof(keySelector));
        Direction = direction;
    }

    /// <inheritdoc />
    public IOrderedQueryable<T> ApplyOrderBy(IQueryable<T> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Direction == OrderDirection.Ascending
            ? query.OrderBy(KeySelector)
            : query.OrderByDescending(KeySelector);
    }

    /// <inheritdoc />
    public IOrderedQueryable<T> ApplyThenBy(IOrderedQueryable<T> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Direction == OrderDirection.Ascending
            ? query.ThenBy(KeySelector)
            : query.ThenByDescending(KeySelector);
    }

    /// <inheritdoc />
    public bool Equals(OrderClause<T>? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return Direction == other.Direction &&
               (ReferenceEquals(KeySelector, other.KeySelector) ||
                string.Equals(ExpressionDebugFormatterRegistry.Format(KeySelector), ExpressionDebugFormatterRegistry.Format(other.KeySelector), StringComparison.Ordinal));
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as OrderClause<T>);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Direction, ExpressionDebugFormatterRegistry.Format(KeySelector));
}
