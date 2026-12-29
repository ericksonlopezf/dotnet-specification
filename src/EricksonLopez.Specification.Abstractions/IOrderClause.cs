// Copyright © Erickson Lopez. MIT License.
using System.Linq;
using System.Linq.Expressions;

namespace EricksonLopez.Specification;

/// <summary>
/// Defines an ordering clause for entity queries.
/// </summary>
/// <typeparam name="T">The entity type being ordered.</typeparam>
public interface IOrderClause<T>
{
    /// <summary>Gets the untyped lambda key selector expression.</summary>
    LambdaExpression KeySelector { get; }

    /// <summary>Gets the ordering direction.</summary>
    OrderDirection Direction { get; }

    /// <summary>
    /// Applies primary ordering to a queryable sequence.
    /// </summary>
    /// <param name="query">The source queryable sequence to order.</param>
    /// <returns>An <see cref="IOrderedQueryable{T}"/> sorted according to <see cref="KeySelector"/> and <see cref="Direction"/>.</returns>
    IOrderedQueryable<T> ApplyOrderBy(IQueryable<T> query);

    /// <summary>
    /// Applies secondary ordering to an already ordered queryable sequence.
    /// </summary>
    /// <param name="query">The ordered queryable sequence to refine.</param>
    /// <returns>An <see cref="IOrderedQueryable{T}"/> with the secondary sort applied.</returns>
    IOrderedQueryable<T> ApplyThenBy(IOrderedQueryable<T> query);
}
