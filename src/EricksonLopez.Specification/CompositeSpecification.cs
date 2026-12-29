// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace EricksonLopez.Specification;

/// <summary>
/// Represents the logical AND or OR composition of two specifications.
/// </summary>
/// <typeparam name="T">The entity type evaluated by this specification.</typeparam>
internal sealed class CompositeSpecification<
    [DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicProperties |
        DynamicallyAccessedMemberTypes.PublicFields)] T> : Specification<T>
{
    private readonly Specification<T> _left;
    private readonly Specification<T> _right;
    private readonly CompositionKind _kind;
    private readonly int _compositionDepth;

    internal CompositeSpecification(Specification<T> left, Specification<T> right, CompositionKind kind)
    {
        _left = left;
        _right = right;
        _kind = kind;
        _compositionDepth = Math.Min(ExpressionComposer.MaxDepth + 1, 1 + Math.Max(left.CompositionDepth, right.CompositionDepth));
        if (Diagnostics.SpecificationDiagnostics.SpecificationsComposed.Enabled)
        {
            Diagnostics.SpecificationDiagnostics.SpecificationsComposed.Add(1);
        }
    }

    internal override int CompositionDepth => _compositionDepth;

    /// <inheritdoc/>
    protected override Expression<Func<T, bool>> BuildExpression()
    {
        if (_compositionDepth > ExpressionComposer.MaxDepth)
        {
            throw new InvalidOperationException($"Composed expression tree exceeds maximum supported depth of {ExpressionComposer.MaxDepth}.");
        }

        var leftExpr = _left.ToExpression();
        var rightExpr = _right.ToExpression();

        var composed = _kind switch
        {
            CompositionKind.And => ExpressionComposer.And(leftExpr, rightExpr),
            CompositionKind.Or => ExpressionComposer.Or(leftExpr, rightExpr),
            _ => throw new InvalidOperationException($"Unknown composition kind: {_kind}")
        };

        if (leftExpr.Body is ConstantExpression || rightExpr.Body is ConstantExpression)
        {
            return ExpressionSimplifier.Simplify(composed);
        }

        return composed;
    }
}
