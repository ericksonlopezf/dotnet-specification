// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace EricksonLopez.Specification;

/// <summary>
/// Replaces parameter expressions within an expression tree with bounded recursion depth and DAG memoization.
/// </summary>
internal sealed class ParameterReplacer : ExpressionVisitor
{
    private const int MaxDepth = 512;

    private readonly ParameterExpression _source;
    private readonly ParameterExpression _target;
    private Dictionary<Expression, Expression>? _memo;
    private int _depth;

    private ParameterReplacer(ParameterExpression source, ParameterExpression target)
    {
        _source = source;
        _target = target;
    }

    /// <summary>
    /// Returns an expression equivalent to <paramref name="expression"/> with all unbound references
    /// to <paramref name="source"/> replaced by <paramref name="target"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Expression Replace(
        Expression expression,
        ParameterExpression source,
        ParameterExpression target)
    {
        if (ReferenceEquals(source, target))
        {
            return expression;
        }

        return new ParameterReplacer(source, target).Visit(expression)!;
    }

    /// <inheritdoc/>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node)
    {
        if (node is null)
        {
            return null;
        }

        if (_depth >= MaxDepth)
        {
            throw new InvalidOperationException($"Expression tree exceeds maximum supported parameter replacement depth of {MaxDepth}.");
        }

        if (_memo is not null && _memo.TryGetValue(node, out var cached))
        {
            return cached;
        }

        _depth++;
        try
        {
            var visited = base.Visit(node)!;
            if (_depth > 8 && node is BinaryExpression or UnaryExpression or MethodCallExpression or ConditionalExpression)
            {
                _memo ??= new Dictionary<Expression, Expression>(ReferenceEqualityComparer.Instance);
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
    protected override Expression VisitLambda<T>(Expression<T> node)
    {
        for (int i = 0; i < node.Parameters.Count; i++)
        {
            if (ReferenceEquals(node.Parameters[i], _source))
            {
                return node;
            }
        }

        return base.VisitLambda(node);
    }

    /// <inheritdoc/>
    protected override Expression VisitParameter(ParameterExpression node)
        => ReferenceEquals(node, _source) ? _target : base.VisitParameter(node);
}
