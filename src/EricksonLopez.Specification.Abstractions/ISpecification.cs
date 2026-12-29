// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;

namespace EricksonLopez.Specification;

/// <summary>
/// Defines a domain-level specification used to evaluate whether a candidate satisfies business criteria.
/// </summary>
/// <typeparam name="T">The type of candidate being evaluated.</typeparam>
/// <remarks>
/// Represents a minimal and AOT-safe specification contract, providing in-memory rule evaluation without external persistence dependencies.
/// </remarks>
public interface ISpecification<
    [DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicProperties |
        DynamicallyAccessedMemberTypes.PublicFields)] T>
{
    /// <summary>
    /// Determines whether the specified <paramref name="candidate"/> satisfies this specification.
    /// </summary>
    /// <param name="candidate">The candidate to evaluate.</param>
    /// <returns><see langword="true"/> if the candidate satisfies the specification; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="candidate"/> is <see langword="null"/> when <typeparamref name="T"/> is a reference type.</exception>
    bool IsSatisfiedBy(T candidate);

    /// <summary>
    /// Composes this specification with another using logical AND.
    /// </summary>
    /// <param name="other">The other specification to compose with.</param>
    /// <returns>A composite specification that is satisfied when both specifications are satisfied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
        Justification = "And is the canonical domain Specification composition operator.")]
    ISpecification<T> And(ISpecification<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (this is IExpressionSpecification<T> leftExpr && other is IExpressionSpecification<T> rightExpr)
        {
            return new Internal.ExpressionAndSpecification<T>(leftExpr, rightExpr);
        }

        return new Internal.AndSpecification<T>(this, other);
    }

    /// <summary>
    /// Composes this specification with another using logical OR.
    /// </summary>
    /// <param name="other">The other specification to compose with.</param>
    /// <returns>A composite specification that is satisfied when either specification is satisfied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
        Justification = "Or is the canonical domain Specification composition operator.")]
    ISpecification<T> Or(ISpecification<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (this is IExpressionSpecification<T> leftExpr && other is IExpressionSpecification<T> rightExpr)
        {
            return new Internal.ExpressionOrSpecification<T>(leftExpr, rightExpr);
        }

        return new Internal.OrSpecification<T>(this, other);
    }

    /// <summary>
    /// Inverts this specification using logical NOT.
    /// </summary>
    /// <returns>A composite specification that is satisfied when this specification is not satisfied.</returns>
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
        Justification = "Not is the canonical domain Specification negation operator.")]
    ISpecification<T> Not()
    {
        if (this is Internal.ExpressionNotSpecification<T> exprNot)
        {
            return exprNot.Inner;
        }

        if (this is Internal.NotSpecification<T> notSpec)
        {
            return notSpec.Inner;
        }

        if (this is IExpressionSpecification<T> exprSpec)
        {
            return new Internal.ExpressionNotSpecification<T>(exprSpec);
        }

        return new Internal.NotSpecification<T>(this);
    }
}
