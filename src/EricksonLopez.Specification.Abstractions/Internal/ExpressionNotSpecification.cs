// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace EricksonLopez.Specification.Internal;

internal sealed class ExpressionNotSpecification<
    [DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicProperties |
        DynamicallyAccessedMemberTypes.PublicFields)] T> : IExpressionSpecification<T>
{
    internal IExpressionSpecification<T> Inner { get; }
    private readonly Lazy<Expression<Func<T, bool>>> _expression;

    public ExpressionNotSpecification(IExpressionSpecification<T> inner)
    {
        Inner = inner;
        _expression = new Lazy<Expression<Func<T, bool>>>(Build, isThreadSafe: true);
    }

    public bool IsSatisfiedBy(T candidate) => !Inner.IsSatisfiedBy(candidate);

    public Expression<Func<T, bool>> ToExpression() => _expression.Value;

    private Expression<Func<T, bool>> Build()
    {
        var innerExpr = Inner.ToExpression();
        var body = innerExpr.Body is UnaryExpression { NodeType: ExpressionType.Not } innerNot
            ? innerNot.Operand
            : Expression.Not(innerExpr.Body);
        return Expression.Lambda<Func<T, bool>>(body, innerExpr.Parameters[0]);
    }
}
