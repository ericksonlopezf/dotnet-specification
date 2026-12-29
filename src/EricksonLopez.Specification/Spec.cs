// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace EricksonLopez.Specification;

/// <summary>
/// Provides factory methods for creating specifications from lambda expressions without subclassing.
/// </summary>
public static class Spec
{
    private static readonly MethodInfo MatchesFullTextMethod =
        ((MethodCallExpression)((Expression<Func<string, bool>>)(s => FullTextExtensions.MatchesFullText(s, string.Empty))).Body).Method;

    private static readonly MethodInfo StringContainsMethod =
        ((MethodCallExpression)((Expression<Func<string, bool>>)(s => s.Contains(string.Empty))).Body).Method;

    private static readonly ConstantExpression NullStringConstant =
        Expression.Constant(null, typeof(string));

    /// <summary>
    /// Creates a specification from the specified predicate expression.
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specification.</typeparam>
    /// <param name="predicate">The predicate expression defining the specification criteria.</param>
    /// <returns>A <see cref="Specification{T}"/> backed by <paramref name="predicate"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    public static Specification<T> For<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return new LambdaSpecification<T>(predicate);
    }

    /// <summary>
    /// Creates a specification that is always satisfied (tautology).
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specification.</typeparam>
    /// <returns>A <see cref="Specification{T}"/> whose predicate always evaluates to <see langword="true"/>.</returns>
    public static Specification<T> True<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>()
    {
        return new LambdaSpecification<T>(_ => true);
    }

    /// <summary>
    /// Creates a specification that is never satisfied (contradiction).
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specification.</typeparam>
    /// <returns>A <see cref="Specification{T}"/> whose predicate always evaluates to <see langword="false"/>.</returns>
    public static Specification<T> False<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>()
    {
        return new LambdaSpecification<T>(_ => false);
    }

    /// <summary>
    /// Composes all specifications using logical AND.
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specifications.</typeparam>
    /// <param name="specifications">The specifications to combine; returns <see cref="True{T}"/> when empty.</param>
    /// <returns>A <see cref="Specification{T}"/> satisfied only when all provided specifications are satisfied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specifications"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="specifications"/> contains a <see langword="null"/> element.</exception>
    public static Specification<T> All<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(params Specification<T>[] specifications)
    {
        ArgumentNullException.ThrowIfNull(specifications);

        if (specifications.Length == 0)
        {
            return True<T>();
        }

        for (int i = 0; i < specifications.Length; i++)
        {
            if (specifications[i] is null)
            {
                throw new ArgumentException("Specifications collection cannot contain null elements.", nameof(specifications));
            }
        }

        if (specifications.Length == 1)
        {
            return specifications[0];
        }

        var expressions = new Expression<Func<T, bool>>[specifications.Length];
        for (int i = 0; i < specifications.Length; i++)
        {
            expressions[i] = specifications[i].ToExpression();
        }

        return new LambdaSpecification<T>(ExpressionComposer.AndAll<T>(expressions.AsSpan()));
    }

    /// <summary>
    /// Composes a sequence of specifications using logical AND.
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specifications.</typeparam>
    /// <param name="specifications">The sequence of specifications to combine; returns <see cref="True{T}"/> when empty.</param>
    /// <returns>A <see cref="Specification{T}"/> satisfied only when all specifications in <paramref name="specifications"/> are satisfied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specifications"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="specifications"/> contains a <see langword="null"/> element.</exception>
    public static Specification<T> All<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(IEnumerable<Specification<T>> specifications)
    {
        ArgumentNullException.ThrowIfNull(specifications);

        if (specifications is IReadOnlyList<Specification<T>> list)
        {
            if (list.Count == 0)
            {
                return True<T>();
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is null)
                {
                    throw new ArgumentException("Specifications collection cannot contain null elements.", nameof(specifications));
                }
            }

            if (list.Count == 1)
            {
                return list[0];
            }

            var expressions = new Expression<Func<T, bool>>[list.Count];
            for (var i = 0; i < list.Count; i++)
            {
                expressions[i] = list[i].ToExpression();
            }

            return new LambdaSpecification<T>(ExpressionComposer.AndAll<T>(expressions.AsSpan()));
        }

        return All(specifications.ToArray());
    }

    /// <summary>
    /// Composes all specifications using logical OR.
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specifications.</typeparam>
    /// <param name="specifications">The specifications to combine; returns <see cref="False{T}"/> when empty.</param>
    /// <returns>A <see cref="Specification{T}"/> satisfied when at least one provided specification is satisfied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specifications"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="specifications"/> contains a <see langword="null"/> element.</exception>
    public static Specification<T> Any<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(params Specification<T>[] specifications)
    {
        ArgumentNullException.ThrowIfNull(specifications);

        if (specifications.Length == 0)
        {
            return False<T>();
        }

        for (int i = 0; i < specifications.Length; i++)
        {
            if (specifications[i] is null)
            {
                throw new ArgumentException("Specifications collection cannot contain null elements.", nameof(specifications));
            }
        }

        if (specifications.Length == 1)
        {
            return specifications[0];
        }

        var expressions = new Expression<Func<T, bool>>[specifications.Length];
        for (int i = 0; i < specifications.Length; i++)
        {
            expressions[i] = specifications[i].ToExpression();
        }

        return new LambdaSpecification<T>(ExpressionComposer.OrAny<T>(expressions.AsSpan()));
    }

    /// <summary>
    /// Composes a sequence of specifications using logical OR.
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specifications.</typeparam>
    /// <param name="specifications">The sequence of specifications to combine; returns <see cref="False{T}"/> when empty.</param>
    /// <returns>A <see cref="Specification{T}"/> satisfied when at least one specification in <paramref name="specifications"/> is satisfied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specifications"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="specifications"/> contains a <see langword="null"/> element.</exception>
    public static Specification<T> Any<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(IEnumerable<Specification<T>> specifications)
    {
        ArgumentNullException.ThrowIfNull(specifications);

        if (specifications is IReadOnlyList<Specification<T>> list)
        {
            if (list.Count == 0)
            {
                return False<T>();
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is null)
                {
                    throw new ArgumentException("Specifications collection cannot contain null elements.", nameof(specifications));
                }
            }

            if (list.Count == 1)
            {
                return list[0];
            }

            var expressions = new Expression<Func<T, bool>>[list.Count];
            for (var i = 0; i < list.Count; i++)
            {
                expressions[i] = list[i].ToExpression();
            }

            return new LambdaSpecification<T>(ExpressionComposer.OrAny<T>(expressions.AsSpan()));
        }

        return Any(specifications.ToArray());
    }

    /// <summary>
    /// Creates a specification that determines whether a property value is inclusively between the lower and upper bounds.
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specification.</typeparam>
    /// <typeparam name="TProperty">The comparable property type.</typeparam>
    /// <param name="propertySelector">The expression selecting the property to test.</param>
    /// <param name="lower">The inclusive lower bound.</param>
    /// <param name="upper">The inclusive upper bound.</param>
    /// <returns>A <see cref="Specification{T}"/> checking <c>property &gt;= lower &amp;&amp; property &lt;= upper</c> (with null-guard for reference types).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="propertySelector"/> is <see langword="null"/>, or <paramref name="lower"/> or <paramref name="upper"/> is <see langword="null"/> when <typeparamref name="TProperty"/> is a reference type.</exception>
    /// <exception cref="ArgumentException"><paramref name="lower"/> is greater than <paramref name="upper"/>.</exception>
    public static Specification<T> Between<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T, TProperty>(
        Expression<Func<T, TProperty>> propertySelector,
        TProperty lower,
        TProperty upper)
        where TProperty : IComparable<TProperty>
    {
        ArgumentNullException.ThrowIfNull(propertySelector);
        if (!typeof(TProperty).IsValueType)
        {
            ArgumentNullException.ThrowIfNull(lower);
            ArgumentNullException.ThrowIfNull(upper);
        }

        if (lower.CompareTo(upper) > 0)
        {
            throw new ArgumentException($"Lower bound '{lower}' cannot be greater than upper bound '{upper}'.", nameof(lower));
        }

        var param = propertySelector.Parameters[0];
        var propExpr = propertySelector.Body;

        var lowerConstant = Expression.Constant(lower, typeof(TProperty));
        var upperConstant = Expression.Constant(upper, typeof(TProperty));

        var gte = Expression.GreaterThanOrEqual(propExpr, lowerConstant);
        var lte = Expression.LessThanOrEqual(propExpr, upperConstant);
        var and = Expression.AndAlso(gte, lte);

        if (!typeof(TProperty).IsValueType)
        {
            var notNull = Expression.NotEqual(propExpr, Expression.Constant(null, typeof(TProperty)));
            and = Expression.AndAlso(notNull, and);
        }

        var lambda = Expression.Lambda<Func<T, bool>>(and, param);
        return new LambdaSpecification<T>(lambda);
    }

    /// <summary>
    /// Creates a specification that determines whether a nullable property value is inclusively between the lower and upper bounds.
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specification.</typeparam>
    /// <typeparam name="TProperty">The comparable underlying value type of the nullable property.</typeparam>
    /// <param name="propertySelector">The expression selecting the nullable property to test.</param>
    /// <param name="lower">The inclusive lower bound.</param>
    /// <param name="upper">The inclusive upper bound.</param>
    /// <returns>A <see cref="Specification{T}"/> satisfied when the property is non-null and within [<paramref name="lower"/>, <paramref name="upper"/>].</returns>
    /// <exception cref="ArgumentNullException"><paramref name="propertySelector"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="lower"/> is greater than <paramref name="upper"/>.</exception>
    public static Specification<T> Between<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T, TProperty>(
        Expression<Func<T, TProperty?>> propertySelector,
        TProperty lower,
        TProperty upper)
        where TProperty : struct, IComparable<TProperty>
    {
        ArgumentNullException.ThrowIfNull(propertySelector);
        if (lower.CompareTo(upper) > 0)
        {
            throw new ArgumentException($"Lower bound '{lower}' cannot be greater than upper bound '{upper}'.", nameof(lower));
        }

        var param = propertySelector.Parameters[0];
        var propExpr = propertySelector.Body;

        var nullConstant = Expression.Constant(null, typeof(TProperty?));
        var notNull = Expression.NotEqual(propExpr, nullConstant);

        var lowerConstant = Expression.Constant((TProperty?)lower, typeof(TProperty?));
        var upperConstant = Expression.Constant((TProperty?)upper, typeof(TProperty?));

        var gte = Expression.GreaterThanOrEqual(propExpr, lowerConstant);
        var lte = Expression.LessThanOrEqual(propExpr, upperConstant);
        var inRange = Expression.AndAlso(gte, lte);
        var and = Expression.AndAlso(notNull, inRange);

        var lambda = Expression.Lambda<Func<T, bool>>(and, param);
        return new LambdaSpecification<T>(lambda);
    }

    /// <summary>
    /// Creates a specification that determines whether a property value is inclusively between the lower and upper bounds.
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specification.</typeparam>
    /// <typeparam name="TProperty">The comparable property type.</typeparam>
    /// <param name="propertySelector">The expression selecting the property to test.</param>
    /// <param name="lower">The inclusive lower bound.</param>
    /// <param name="upper">The inclusive upper bound.</param>
    /// <returns>A <see cref="Specification{T}"/> checking inclusive range membership.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="propertySelector"/> is <see langword="null"/>, or <paramref name="lower"/> or <paramref name="upper"/> is <see langword="null"/> when <typeparamref name="TProperty"/> is a reference type.</exception>
    /// <exception cref="ArgumentException"><paramref name="lower"/> is greater than <paramref name="upper"/>.</exception>
    public static Specification<T> InRange<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T, TProperty>(
        Expression<Func<T, TProperty>> propertySelector,
        TProperty lower,
        TProperty upper)
        where TProperty : IComparable<TProperty>
    {
        return Between(propertySelector, lower, upper);
    }

    /// <summary>
    /// Creates a specification that performs a case-insensitive full-text search match against a string property.
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specification.</typeparam>
    /// <param name="propertySelector">The expression selecting the string property to search.</param>
    /// <param name="searchPhrase">The search phrase to match via <see cref="FullTextExtensions.MatchesFullText"/>.</param>
    /// <returns>A <see cref="Specification{T}"/> evaluating full-text matching on the selected property.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="propertySelector"/> or <paramref name="searchPhrase"/> is <see langword="null"/>.</exception>
    public static Specification<T> FullText<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        Expression<Func<T, string?>> propertySelector,
        string searchPhrase)
    {
        return MatchesFullText(propertySelector, searchPhrase);
    }

    /// <summary>
    /// Creates a specification that performs a case-insensitive full-text search match against a string property.
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specification.</typeparam>
    /// <param name="propertySelector">The expression selecting the string property to search.</param>
    /// <param name="searchPhrase">The search phrase to match via <see cref="FullTextExtensions.MatchesFullText"/>.</param>
    /// <returns>A <see cref="Specification{T}"/> evaluating full-text matching on the selected property.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="propertySelector"/> or <paramref name="searchPhrase"/> is <see langword="null"/>.</exception>
    public static Specification<T> MatchesFullText<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        Expression<Func<T, string?>> propertySelector,
        string searchPhrase)
    {
        ArgumentNullException.ThrowIfNull(propertySelector);
        ArgumentNullException.ThrowIfNull(searchPhrase);

        var param = propertySelector.Parameters[0];
        var propExpr = propertySelector.Body;
        var queryExpr = Expression.Constant(searchPhrase, typeof(string));

        var call = Expression.Call(MatchesFullTextMethod, propExpr, queryExpr);
        var lambda = Expression.Lambda<Func<T, bool>>(call, param);
        return new LambdaSpecification<T>(lambda);
    }

    /// <summary>
    /// Creates a specification that performs a null-safe search for a phrase across one or more string properties using logical OR.
    /// </summary>
    /// <typeparam name="T">The entity type evaluated by the specification.</typeparam>
    /// <param name="searchPhrase">The search term to look for. The comparison is case-sensitive (uses <see cref="string.Contains(string)"/>).</param>
    /// <param name="propertySelectors">The string property selectors to search within.</param>
    /// <returns>A <see cref="Specification{T}"/> satisfied when any selected property is non-null and contains <paramref name="searchPhrase"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="searchPhrase"/>, <paramref name="propertySelectors"/>, or any element of <paramref name="propertySelectors"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="propertySelectors"/> is empty.</exception>
    public static Specification<T> Search<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        string searchPhrase,
        params Expression<Func<T, string?>>[] propertySelectors)
    {
        ArgumentNullException.ThrowIfNull(searchPhrase);
        ArgumentNullException.ThrowIfNull(propertySelectors);
        if (propertySelectors.Length == 0)
        {
            throw new ArgumentException("At least one property selector must be provided.", nameof(propertySelectors));
        }

        var param = Expression.Parameter(typeof(T), "x");
        var phraseExpr = Expression.Constant(searchPhrase, typeof(string));

        Expression? combined = null;
        foreach (var selector in propertySelectors)
        {
            ArgumentNullException.ThrowIfNull(selector);
            var replacedBody = ParameterReplacer.Replace(selector.Body, selector.Parameters[0], param);
            var notNull = Expression.NotEqual(replacedBody, NullStringConstant);
            var call = Expression.Call(replacedBody, StringContainsMethod, phraseExpr);
            var guarded = Expression.AndAlso(notNull, call);

            combined = combined is null
                ? guarded
                : Expression.OrElse(combined, guarded);
        }

        var lambda = Expression.Lambda<Func<T, bool>>(combined!, param);
        return new LambdaSpecification<T>(lambda);
    }
}
