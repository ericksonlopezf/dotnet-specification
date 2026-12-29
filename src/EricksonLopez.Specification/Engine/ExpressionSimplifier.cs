// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq.Expressions;

namespace EricksonLopez.Specification;

/// <summary>
/// Performs short-circuit-preserving constant folding and Boolean simplification on predicate expressions.
/// </summary>
internal sealed class ExpressionSimplifier : ExpressionVisitor
{
    private const int MaxDepth = 512;

    /// <summary>Gets the singleton instance of the simplifier.</summary>
    public static readonly ExpressionSimplifier Default = new();

    private readonly Dictionary<Expression, Expression>? _memo;
    private int _depth;

    private ExpressionSimplifier(bool enableMemo = false)
    {
        if (enableMemo)
        {
            _memo = new Dictionary<Expression, Expression>(ReferenceEqualityComparer.Instance);
        }
    }

    /// <summary>
    /// Simplifies the specified predicate expression by applying constant folding rules.
    /// </summary>
    /// <typeparam name="T">The predicate input type.</typeparam>
    /// <param name="expression">The expression to simplify.</param>
    /// <returns>A simplified expression, or the original expression if no simplification was possible.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="expression"/> exceeds maximum simplification depth.</exception>
    public static Expression<Func<T, bool>> Simplify<T>(Expression<Func<T, bool>> expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var simplifier = new ExpressionSimplifier(enableMemo: true);
        var simplified = simplifier.Visit(expression);
        return (Expression<Func<T, bool>>)simplified!;
    }

    /// <inheritdoc/>
    public override Expression? Visit(Expression? node)
    {
        if (node is null)
        {
            return null;
        }

        if (_depth >= MaxDepth)
        {
            throw new InvalidOperationException($"Expression tree exceeds maximum supported simplification depth of {MaxDepth}.");
        }

        if (_memo is not null && _memo.TryGetValue(node, out var cached))
        {
            return cached;
        }

        _depth++;
        try
        {
            var visited = base.Visit(node)!;
            if (_memo is not null && _depth > 4)
            {
                _memo[node] = visited;
            }

            return visited;
        }
        finally
        {
            _depth--;
        }
    }

    /// <inheritdoc/>
    protected override Expression VisitBinary(BinaryExpression node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var left = Visit(node.Left)!;
        var right = Visit(node.Right)!;

        if (node.NodeType == ExpressionType.AndAlso)
        {
            if (IsConstantTrue(left))
            {
                return right;
            }

            if (IsConstantTrue(right))
            {
                return left;
            }

            if (IsConstantFalse(left))
            {
                return Expression.Constant(false);
            }

            if (IsConstantFalse(right) && IsPureAndExceptionFree(left))
            {
                return Expression.Constant(false);
            }
        }
        else if (node.NodeType == ExpressionType.OrElse)
        {
            if (IsConstantTrue(left))
            {
                return Expression.Constant(true);
            }

            if (IsConstantTrue(right) && IsPureAndExceptionFree(left))
            {
                return Expression.Constant(true);
            }

            if (IsConstantFalse(left))
            {
                return right;
            }

            if (IsConstantFalse(right))
            {
                return left;
            }
        }

        return ReferenceEquals(left, node.Left) && ReferenceEquals(right, node.Right)
            ? node
            : Expression.MakeBinary(node.NodeType, left, right, node.IsLiftedToNull, node.Method, node.Conversion);
    }

    /// <inheritdoc/>
    protected override Expression VisitUnary(UnaryExpression node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.NodeType != ExpressionType.Not)
        {
            return base.VisitUnary(node);
        }

        var operand = Visit(node.Operand)!;

        if (IsConstantTrue(operand))
        {
            return Expression.Constant(false);
        }

        if (IsConstantFalse(operand))
        {
            return Expression.Constant(true);
        }

        if (operand is UnaryExpression { NodeType: ExpressionType.Not, Method: null } inner && node.Method is null)
        {
            return inner.Operand;
        }

        return ReferenceEquals(operand, node.Operand)
            ? node
            : Expression.Not(operand, node.Method);
    }

    private static bool IsPureAndExceptionFree(Expression expr, int depth = 0)
    {
        if (depth > 32)
        {
            return false;
        }

        return expr switch
        {
            ConstantExpression => true,
            ParameterExpression => true,
            MemberExpression { Expression: ParameterExpression, Member: System.Reflection.FieldInfo } => true,
            MemberExpression { Expression: ParameterExpression, Member: System.Reflection.PropertyInfo } => true,
            MemberExpression { Expression: ConstantExpression { Value: not null }, Member: System.Reflection.FieldInfo } => true,
            UnaryExpression { NodeType: ExpressionType.Not or ExpressionType.Convert, Method: null } u =>
                IsPureAndExceptionFree(u.Operand, depth + 1),
            BinaryExpression
            {
                NodeType: ExpressionType.Equal or ExpressionType.NotEqual or
                          ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual or
                          ExpressionType.LessThan or ExpressionType.LessThanOrEqual or
                          ExpressionType.AndAlso or ExpressionType.OrElse,
                Method: null
            } b => IsPureAndExceptionFree(b.Left, depth + 1) && IsPureAndExceptionFree(b.Right, depth + 1),
            _ => false
        };
    }

    private static bool IsConstantTrue(Expression expr)
        => expr is ConstantExpression { Value: true };

    private static bool IsConstantFalse(Expression expr)
        => expr is ConstantExpression { Value: false };
}
