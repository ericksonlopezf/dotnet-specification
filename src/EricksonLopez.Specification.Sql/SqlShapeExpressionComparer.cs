// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;

namespace EricksonLopez.Specification.Sql;

/// <summary>
/// Compares and hashes expression trees by SQL structural shape and parameter nullability
/// rather than concrete non-null parameter values, enabling high cache hit rates across varied runtime parameters.
/// </summary>
internal sealed class SqlShapeExpressionComparer : IEqualityComparer<Expression?>
{
    public static readonly SqlShapeExpressionComparer Default = new();

    private const int MaxDepth = 512;
    private const int NullParamSentinel = unchecked((int)0x5F3759DF);
    private const int NonNullParamSentinel = unchecked((int)0x7F4A7C15);

    private SqlShapeExpressionComparer() { }

    public bool Equals(Expression? x, Expression? y)
    {
        var bindings = new List<(ParameterExpression X, ParameterExpression Y)>();
        return EqualsCore(x, y, bindings, 0);
    }

    public int GetHashCode(Expression? obj)
    {
        if (obj is null)
        {
            return 0;
        }

        var hash = new HashCode();
        var bound = new List<ParameterExpression>();
        HashCore(obj, ref hash, bound, 0);
        return hash.ToHashCode();
    }

    private static bool EqualsCore(
        Expression? x,
        Expression? y,
        List<(ParameterExpression X, ParameterExpression Y)> bindings,
        int depth)
    {
        if (depth > MaxDepth)
        {
            throw new InvalidOperationException($"Expression tree exceeds maximum supported SQL shape depth of {MaxDepth}.");
        }

        if (x is null || y is null)
        {
            return x is null && y is null;
        }

        // Boolean literal constants (true / false) directly change SQL AST shape (1 = 1 vs 1 = 0)
        if (x is ConstantExpression { Type: var tx } cx && tx == typeof(bool) &&
            y is ConstantExpression { Type: var ty } cy && ty == typeof(bool))
        {
            return Equals(cx.Value, cy.Value);
        }

        // Non-parameter value subtrees (constants / closure member chains / implicit Span conversions)
        // match by SQL parameter shape if both have identical CLR type, nullability, and LIKE-wildcard escape status.
        if (TryClassifyParameterSlot(x, out var xIsNull, out var xHasWildcard) &&
            TryClassifyParameterSlot(y, out var yIsNull, out var yHasWildcard))
        {
            return x.Type == y.Type && xIsNull == yIsNull && xHasWildcard == yHasWildcard;
        }

        if (x.NodeType != y.NodeType || x.Type != y.Type)
        {
            return false;
        }

        return x switch
        {
            ParameterExpression px => EqualsParameter(px, (ParameterExpression)y, bindings),
            LambdaExpression lx => EqualsLambda(lx, (LambdaExpression)y, bindings, depth + 1),
            BinaryExpression bx => bx.Method == ((BinaryExpression)y).Method &&
                                   EqualsCore(bx.Left, ((BinaryExpression)y).Left, bindings, depth + 1) &&
                                   EqualsCore(bx.Right, ((BinaryExpression)y).Right, bindings, depth + 1),
            UnaryExpression ux => ux.Method == ((UnaryExpression)y).Method &&
                                  EqualsCore(ux.Operand, ((UnaryExpression)y).Operand, bindings, depth + 1),
            MemberExpression mx => mx.Member == ((MemberExpression)y).Member &&
                                   EqualsCore(mx.Expression, ((MemberExpression)y).Expression, bindings, depth + 1),
            MethodCallExpression mcx => EqualsMethodCall(mcx, (MethodCallExpression)y, bindings, depth + 1),
            _ => ExpressionEqualityComparer.Default.Equals(x, y)
        };
    }

    private static bool EqualsLambda(
        LambdaExpression x,
        LambdaExpression y,
        List<(ParameterExpression X, ParameterExpression Y)> bindings,
        int depth)
    {
        if (x.Parameters.Count != y.Parameters.Count)
        {
            return false;
        }

        int start = bindings.Count;
        for (int i = 0; i < x.Parameters.Count; i++)
        {
            if (x.Parameters[i].Type != y.Parameters[i].Type)
            {
                return false;
            }

            bindings.Add((x.Parameters[i], y.Parameters[i]));
        }

        try
        {
            return EqualsCore(x.Body, y.Body, bindings, depth);
        }
        finally
        {
            bindings.RemoveRange(start, x.Parameters.Count);
        }
    }

    private static bool EqualsParameter(
        ParameterExpression x,
        ParameterExpression y,
        List<(ParameterExpression X, ParameterExpression Y)> bindings)
    {
        int idxX = -1;
        int idxY = -1;
        for (int i = bindings.Count - 1; i >= 0; i--)
        {
            if (idxX < 0 && ReferenceEquals(bindings[i].X, x))
            {
                idxX = i;
            }

            if (idxY < 0 && ReferenceEquals(bindings[i].Y, y))
            {
                idxY = i;
            }
        }

        if (idxX >= 0 || idxY >= 0)
        {
            return idxX == idxY;
        }

        return x.Type == y.Type && string.Equals(x.Name, y.Name, StringComparison.Ordinal);
    }

    private static bool EqualsMethodCall(
        MethodCallExpression x,
        MethodCallExpression y,
        List<(ParameterExpression X, ParameterExpression Y)> bindings,
        int depth)
    {
        if (x.Method != y.Method || x.Arguments.Count != y.Arguments.Count)
        {
            return false;
        }

        if (!EqualsCore(x.Object, y.Object, bindings, depth))
        {
            return false;
        }

        for (int i = 0; i < x.Arguments.Count; i++)
        {
            if (!EqualsCore(x.Arguments[i], y.Arguments[i], bindings, depth))
            {
                return false;
            }
        }

        return true;
    }

    private static void HashCore(
        Expression node,
        ref HashCode hash,
        List<ParameterExpression> bound,
        int depth)
    {
        if (depth > MaxDepth)
        {
            throw new InvalidOperationException($"Expression tree exceeds maximum supported SQL shape depth of {MaxDepth}.");
        }

        if (node is ConstantExpression { Type: var t } boolConst && t == typeof(bool))
        {
            hash.Add((int)ExpressionType.Constant);
            hash.Add(boolConst.Value);
            return;
        }

        if (TryClassifyParameterSlot(node, out var isNull, out var hasWildcard))
        {
            hash.Add(node.Type);
            hash.Add(isNull ? NullParamSentinel : NonNullParamSentinel);
            hash.Add(hasWildcard);
            return;
        }

        hash.Add((int)node.NodeType);
        hash.Add(node.Type);

        switch (node)
        {
            case ParameterExpression p:
                {
                    for (int i = bound.Count - 1; i >= 0; i--)
                    {
                        if (ReferenceEquals(bound[i], p))
                        {
                            hash.Add(i);
                            return;
                        }
                    }

                    hash.Add(-1);
                    hash.Add(p.Name, StringComparer.Ordinal);
                    break;
                }
            case LambdaExpression l:
                {
                    hash.Add(l.Parameters.Count);
                    int start = bound.Count;
                    for (int i = 0; i < l.Parameters.Count; i++)
                    {
                        hash.Add(l.Parameters[i].Type);
                        bound.Add(l.Parameters[i]);
                    }

                    try
                    {
                        HashCore(l.Body, ref hash, bound, depth + 1);
                    }
                    finally
                    {
                        bound.RemoveRange(start, l.Parameters.Count);
                    }

                    break;
                }
            case BinaryExpression b:
                hash.Add(b.Method);
                HashCore(b.Left, ref hash, bound, depth + 1);
                HashCore(b.Right, ref hash, bound, depth + 1);
                break;
            case UnaryExpression u:
                hash.Add(u.Method);
                HashCore(u.Operand, ref hash, bound, depth + 1);
                break;
            case MemberExpression m:
                hash.Add(m.Member);
                if (m.Expression is not null)
                {
                    HashCore(m.Expression, ref hash, bound, depth + 1);
                }

                break;
            case MethodCallExpression mc:
                hash.Add(mc.Method);
                if (mc.Object is not null)
                {
                    HashCore(mc.Object, ref hash, bound, depth + 1);
                }

                for (int i = 0; i < mc.Arguments.Count; i++)
                {
                    HashCore(mc.Arguments[i], ref hash, bound, depth + 1);
                }

                break;
            default:
                hash.Add(ExpressionHasher.ComputeHash(node));
                break;
        }
    }

    private static bool TryClassifyParameterSlot(
        Expression expr,
        out bool isNull,
        out bool hasWildcard)
    {
        isNull = false;
        hasWildcard = false;

        if (expr is LambdaExpression or ParameterExpression or ConstantExpression)
        {
            return false;
        }

        if (!TryEvaluateSimpleSlot(expr, out var val))
        {
            return false;
        }

        isNull = val is null;
        if (val is string s)
        {
            hasWildcard = s.AsSpan().IndexOfAny('%', '_', '\\') >= 0;
        }

        return true;
    }

    [SuppressMessage("Design", "CA1031:DoNotCatchGeneralExceptionTypes",
        Justification = "Slot classification falls back safely when member access throws.")]
    private static bool TryEvaluateSimpleSlot(Expression expr, out object? value)
    {
        value = null;
        switch (expr)
        {
            case ConstantExpression c:
                if (c.Type == typeof(bool))
                {
                    // Keep boolean constants structural when used directly, except as captured field roots
                    return false;
                }

                value = c.Value;
                return true;

            case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } u:
                return TryEvaluateSimpleSlot(u.Operand, out value);

            case MethodCallExpression { Method: { Name: "op_Implicit", DeclaringType: { IsGenericType: true } dt } } spanCall
                when (dt.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>) || dt.GetGenericTypeDefinition() == typeof(Span<>)) &&
                     spanCall.Arguments.Count == 1:
                return TryEvaluateSimpleSlot(spanCall.Arguments[0], out value);

            case MemberExpression m:
                {
                    object? target = null;
                    if (m.Expression is not null)
                    {
                        if (m.Expression is ConstantExpression rootConst)
                        {
                            target = rootConst.Value;
                        }
                        else if (!TryEvaluateSimpleSlot(m.Expression, out target))
                        {
                            return false;
                        }

                        if (target is null)
                        {
                            return false;
                        }
                    }

                    try
                    {
                        if (m.Member is FieldInfo fi)
                        {
                            value = fi.GetValue(fi.IsStatic ? null : target);
                            return true;
                        }

                        if (m.Member is PropertyInfo { GetMethod: not null } pi)
                        {
                            value = pi.GetValue(pi.GetMethod.IsStatic ? null : target);
                            return true;
                        }
                    }
                    catch
                    {
                        return false;
                    }

                    return false;
                }

            default:
                return false;
        }
    }
}
