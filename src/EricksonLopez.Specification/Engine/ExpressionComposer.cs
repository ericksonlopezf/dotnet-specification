// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace EricksonLopez.Specification;

/// <summary>
/// Provides efficient, provider-safe expression composition without <c>Expression.Invoke</c>.
/// All compositions inline expression bodies using parameter rebinding and balanced tree construction.
/// </summary>
public static class ExpressionComposer
{
    /// <summary>
    /// Specifies the maximum supported depth for composed expression trees to prevent recursion depth exhaustion.
    /// </summary>
    public const int MaxDepth = 64;

    private static int GetDepth(Expression? expr)
    {
        if (expr is null)
        {
            return 0;
        }

        var memo = new Dictionary<Expression, int>(ReferenceEqualityComparer.Instance);
        return GetDepthCore(expr, memo, 0);
    }

    private static int GetDepthCore(Expression? expr, Dictionary<Expression, int> memo, int stackDepth)
    {
        if (expr is null)
        {
            return 0;
        }

        if (stackDepth > MaxDepth + 2)
        {
            return stackDepth;
        }

        if (memo.TryGetValue(expr, out var cached))
        {
            return cached;
        }

        int depth = expr switch
        {
            BinaryExpression b => 1 + Math.Max(GetDepthCore(b.Left, memo, stackDepth + 1), GetDepthCore(b.Right, memo, stackDepth + 1)),
            UnaryExpression u => 1 + GetDepthCore(u.Operand, memo, stackDepth + 1),
            MethodCallExpression m => 1 + GetMaxMethodDepth(m, memo, stackDepth + 1),
            LambdaExpression l => GetDepthCore(l.Body, memo, stackDepth + 1),
            ConditionalExpression c => 1 + Math.Max(GetDepthCore(c.Test, memo, stackDepth + 1), Math.Max(GetDepthCore(c.IfTrue, memo, stackDepth + 1), GetDepthCore(c.IfFalse, memo, stackDepth + 1))),
            _ => 1
        };

        memo[expr] = depth;
        return depth;
    }

    private static int GetMaxMethodDepth(MethodCallExpression m, Dictionary<Expression, int> memo, int stackDepth)
    {
        int max = m.Object is not null ? GetDepthCore(m.Object, memo, stackDepth) : 0;
        for (int i = 0; i < m.Arguments.Count; i++)
        {
            int argDepth = GetDepthCore(m.Arguments[i], memo, stackDepth);
            if (argDepth > max)
            {
                max = argDepth;
            }
        }

        return max;
    }

    /// <summary>
    /// Combines two predicate expressions with a logical AND (<c>x =&gt; left(x) &amp;&amp; right(x)</c>).
    /// </summary>
    /// <typeparam name="T">The input type of both predicates.</typeparam>
    /// <param name="left">The left-hand predicate.</param>
    /// <param name="right">The right-hand predicate.</param>
    /// <returns>A new expression that is the logical AND of both predicates.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="left"/> or <paramref name="right"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The composed expression tree exceeds <see cref="MaxDepth"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Expression<Func<T, bool>> And<T>(
        Expression<Func<T, bool>> left,
        Expression<Func<T, bool>> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        if (ReferenceEquals(left, right) || ExpressionEqualityComparer.Default.Equals(left, right))
        {
            return left;
        }

        int leftDepth = GetDepth(left.Body);
        int rightDepth = GetDepth(right.Body);
        int composedDepth = 1 + Math.Max(leftDepth, rightDepth);
        if (composedDepth > MaxDepth)
        {
            throw new InvalidOperationException($"Composed expression tree exceeds maximum supported depth of {MaxDepth}.");
        }

        var parameter = left.Parameters[0];
        var rightBody = ParameterReplacer.Replace(right.Body, right.Parameters[0], parameter);
        var body = Expression.AndAlso(left.Body, rightBody);

        return Expression.Lambda<Func<T, bool>>(body, parameter);
    }

    /// <summary>
    /// Combines two predicate expressions using logical OR (<c>x =&gt; left(x) || right(x)</c>) with parameter rebinding.
    /// </summary>
    /// <typeparam name="T">The predicate parameter type.</typeparam>
    /// <param name="left">The left operand expression.</param>
    /// <param name="right">The right operand expression.</param>
    /// <returns>A new expression representing <c>left OR right</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="left"/> or <paramref name="right"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The composed expression tree exceeds <see cref="MaxDepth"/>.</exception>
    public static Expression<Func<T, bool>> Or<T>(
        Expression<Func<T, bool>> left,
        Expression<Func<T, bool>> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        if (ReferenceEquals(left, right) || ExpressionEqualityComparer.Default.Equals(left, right))
        {
            return left;
        }

        int leftDepth = GetDepth(left.Body);
        int rightDepth = GetDepth(right.Body);
        int composedDepth = 1 + Math.Max(leftDepth, rightDepth);
        if (composedDepth > MaxDepth)
        {
            throw new InvalidOperationException($"Composed expression tree exceeds maximum supported depth of {MaxDepth}.");
        }

        var param = left.Parameters[0];
        var rightBody = ParameterReplacer.Replace(right.Body, right.Parameters[0], param);
        return Expression.Lambda<Func<T, bool>>(
            Expression.OrElse(left.Body, rightBody), param);
    }

    /// <summary>
    /// Negates a predicate expression (<c>x =&gt; !predicate(x)</c>).
    /// </summary>
    /// <typeparam name="T">The input type of the predicate.</typeparam>
    /// <param name="predicate">The predicate to negate.</param>
    /// <returns>A new expression that is the logical NOT of the predicate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The composed expression tree exceeds <see cref="MaxDepth"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Expression<Func<T, bool>> Not<T>(Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);

        int depth = 1 + GetDepth(predicate.Body);
        if (depth > MaxDepth)
        {
            throw new InvalidOperationException($"Composed expression tree exceeds maximum supported depth of {MaxDepth}.");
        }

        return Expression.Lambda<Func<T, bool>>(
            Expression.Not(predicate.Body), predicate.Parameters[0]);
    }

    /// <summary>
    /// Combines a span of predicate expressions with logical AND using a balanced binary tree (<c>O(log2 N)</c> height).
    /// </summary>
    /// <typeparam name="T">The input type of all predicates.</typeparam>
    /// <param name="predicates">The predicates to combine. Must not be empty or contain null elements.</param>
    /// <returns>A single expression representing the logical AND of all predicates.</returns>
    /// <exception cref="ArgumentException"><paramref name="predicates"/> is empty or contains a null element.</exception>
    /// <exception cref="InvalidOperationException">The composed expression tree exceeds <see cref="MaxDepth"/>.</exception>
    public static Expression<Func<T, bool>> AndAll<T>(
        ReadOnlySpan<Expression<Func<T, bool>>> predicates)
    {
        if (predicates.IsEmpty)
        {
            throw new ArgumentException("At least one predicate is required.", nameof(predicates));
        }

        return ComposeBalanced(predicates, isAnd: true);
    }

    /// <summary>
    /// Combines a span of predicate expressions with logical OR using a balanced binary tree (<c>O(log2 N)</c> height).
    /// </summary>
    /// <typeparam name="T">The input type of all predicates.</typeparam>
    /// <param name="predicates">The predicates to combine. Must not be empty or contain null elements.</param>
    /// <returns>A single expression representing the logical OR of all predicates.</returns>
    /// <exception cref="ArgumentException"><paramref name="predicates"/> is empty or contains a null element.</exception>
    /// <exception cref="InvalidOperationException">The composed expression tree exceeds <see cref="MaxDepth"/>.</exception>
    public static Expression<Func<T, bool>> OrAny<T>(
        ReadOnlySpan<Expression<Func<T, bool>>> predicates)
    {
        if (predicates.IsEmpty)
        {
            throw new ArgumentException("At least one predicate is required.", nameof(predicates));
        }

        return ComposeBalanced(predicates, isAnd: false);
    }

    private static Expression<Func<T, bool>> ComposeBalanced<T>(
        ReadOnlySpan<Expression<Func<T, bool>>> predicates,
        bool isAnd)
    {
        for (int i = 0; i < predicates.Length; i++)
        {
            if (predicates[i] is null)
            {
                throw new ArgumentException("Predicates span cannot contain null elements.", nameof(predicates));
            }
        }

        if (predicates.Length == 1)
        {
            return predicates[0];
        }

        // Deduplicate adjacent or identical predicates while preserving evaluation order
        var distinct = new List<Expression<Func<T, bool>>>(predicates.Length) { predicates[0] };
        for (int i = 1; i < predicates.Length; i++)
        {
            var candidate = predicates[i];
            bool duplicate = false;
            for (int j = 0; j < distinct.Count; j++)
            {
                if (ReferenceEquals(distinct[j], candidate) || ExpressionEqualityComparer.Default.Equals(distinct[j], candidate))
                {
                    duplicate = true;
                    break;
                }
            }

            if (!duplicate)
            {
                distinct.Add(candidate);
            }
        }

        if (distinct.Count == 1)
        {
            return distinct[0];
        }

        var rootParam = distinct[0].Parameters[0];
        var body = BuildBalancedNode(distinct, 0, distinct.Count, rootParam, isAnd);

        if (GetDepth(body) > MaxDepth)
        {
            throw new InvalidOperationException($"Composed expression tree exceeds maximum supported depth of {MaxDepth}.");
        }

        return Expression.Lambda<Func<T, bool>>(body, rootParam);
    }

    private static Expression BuildBalancedNode<T>(
        List<Expression<Func<T, bool>>> predicates,
        int start,
        int end,
        ParameterExpression rootParam,
        bool isAnd)
    {
        int count = end - start;
        if (count == 1)
        {
            var leaf = predicates[start];
            return ParameterReplacer.Replace(leaf.Body, leaf.Parameters[0], rootParam);
        }

        int mid = start + (count / 2);
        var left = BuildBalancedNode(predicates, start, mid, rootParam, isAnd);
        var right = BuildBalancedNode(predicates, mid, end, rootParam, isAnd);

        return isAnd
            ? Expression.AndAlso(left, right)
            : Expression.OrElse(left, right);
    }
}
