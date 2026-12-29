// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace EricksonLopez.Specification;

/// <summary>
/// Provides non-generic companion methods and static helpers for <see cref="Specification{T}"/>
/// in accordance with .NET Framework Design Guidelines (CA1000 remediation).
/// </summary>
[SuppressMessage("Naming", "CA1724:Type names should not match namespaces",
    Justification = "Specification intentionally shares its name with the EricksonLopez.Specification namespace as a non-generic companion.")]
public static class Specification
{
    /// <summary>
    /// Combines two specifications using logical AND as a named alternate for operator &amp;.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="left">The left specification.</param>
    /// <param name="right">The right specification.</param>
    /// <returns>A new composite specification representing (<paramref name="left"/> AND <paramref name="right"/>).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="left"/> or <paramref name="right"/> is <see langword="null"/>.</exception>
    public static Specification<T> BitwiseAnd<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        Specification<T> left,
        Specification<T> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return left & right;
    }

    /// <summary>
    /// Combines two specifications using logical OR as a named alternate for operator |.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="left">The left specification.</param>
    /// <param name="right">The right specification.</param>
    /// <returns>A new composite specification representing (<paramref name="left"/> OR <paramref name="right"/>).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="left"/> or <paramref name="right"/> is <see langword="null"/>.</exception>
    public static Specification<T> BitwiseOr<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        Specification<T> left,
        Specification<T> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return left | right;
    }

    /// <summary>
    /// Negates the specified specification as a named alternate for operator !.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="specification">The specification to negate.</param>
    /// <returns>A new negated specification representing (NOT <paramref name="specification"/>).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    public static Specification<T> LogicalNot<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        Specification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return !specification;
    }

    /// <summary>
    /// Creates a specification from the specified predicate expression.
    /// Non-generic companion factory alias to <see cref="Spec.For{T}(Expression{Func{T, bool}})"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="predicate">The predicate expression defining the rule.</param>
    /// <returns>A specification backed by the given predicate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    public static Specification<T> For<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Spec.For(predicate);
    }

    /// <summary>
    /// Creates a specification that is always satisfied (tautology).
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <returns>A specification that always returns <see langword="true"/>.</returns>
    public static Specification<T> True<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>()
    {
        return Spec.True<T>();
    }

    /// <summary>
    /// Creates a specification that is never satisfied (contradiction).
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <returns>A specification that always returns <see langword="false"/>.</returns>
    public static Specification<T> False<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>()
    {
        return Spec.False<T>();
    }

    /// <summary>
    /// Composes all specifications using logical AND.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="specifications">The specifications to compose with AND.</param>
    /// <returns>A specification that is satisfied only when all of <paramref name="specifications"/> are satisfied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specifications"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="specifications"/> contains a <see langword="null"/> element.</exception>
    public static Specification<T> All<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        params Specification<T>[] specifications)
    {
        ArgumentNullException.ThrowIfNull(specifications);
        return Spec.All(specifications);
    }
}
