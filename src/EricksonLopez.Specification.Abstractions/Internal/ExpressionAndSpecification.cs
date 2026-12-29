// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace EricksonLopez.Specification.Internal;

internal sealed class ExpressionAndSpecification<
    [DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicProperties |
        DynamicallyAccessedMemberTypes.PublicFields)] T> : IExpressionSpecification<T>
{
    private readonly IExpressionSpecification<T> _left;
    private readonly IExpressionSpecification<T> _right;
    private readonly Lazy<Expression<Func<T, bool>>> _expression;

    public ExpressionAndSpecification(IExpressionSpecification<T> left, IExpressionSpecification<T> right)
    {
        _left = left;
        _right = right;
        _expression = new Lazy<Expression<Func<T, bool>>>(Build, isThreadSafe: true);
    }

    public bool IsSatisfiedBy(T candidate) => _left.IsSatisfiedBy(candidate) && _right.IsSatisfiedBy(candidate);

    public Expression<Func<T, bool>> ToExpression() => _expression.Value;

    private Expression<Func<T, bool>> Build()
    {
        var leftExpr = _left.ToExpression();
        var rightExpr = _right.ToExpression();
        var param = leftExpr.Parameters[0];
        var rightBody = ParameterReplacer.Replace(rightExpr.Body, rightExpr.Parameters[0], param);
        return Expression.Lambda<Func<T, bool>>(Expression.AndAlso(leftExpr.Body, rightBody), param);
    }
}
