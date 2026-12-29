// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace EricksonLopez.Specification;

/// <summary>
/// Represents the logical NOT negation of a specification.
/// </summary>
/// <typeparam name="T">The entity type evaluated by this specification.</typeparam>
internal sealed class NegatedSpecification<
    [DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicProperties |
        DynamicallyAccessedMemberTypes.PublicFields)] T> : Specification<T>
{
    private readonly Specification<T> _inner;
    private readonly int _compositionDepth;

    internal NegatedSpecification(Specification<T> inner)
    {
        _inner = inner;
        _compositionDepth = Math.Min(ExpressionComposer.MaxDepth + 1, 1 + inner.CompositionDepth);
        if (Diagnostics.SpecificationDiagnostics.SpecificationsComposed.Enabled)
        {
            Diagnostics.SpecificationDiagnostics.SpecificationsComposed.Add(1);
        }
    }

    internal Specification<T> Inner => _inner;

    internal override int CompositionDepth => _compositionDepth;

    /// <inheritdoc/>
    protected override Expression<Func<T, bool>> BuildExpression()
    {
        if (_compositionDepth > ExpressionComposer.MaxDepth)
        {
            throw new InvalidOperationException($"Composed expression tree exceeds maximum supported depth of {ExpressionComposer.MaxDepth}.");
        }

        return ExpressionSimplifier.Simplify(ExpressionComposer.Not(_inner.ToExpression()));
    }
}
