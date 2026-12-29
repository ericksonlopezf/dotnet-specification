// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace EricksonLopez.Specification;

/// <summary>
/// Rewrites member-access chains rooted on compiler-generated closure instances or
/// specification instances into direct constant expressions containing the evaluated runtime values.
/// </summary>
internal sealed class ClosureConstantExtractor : ExpressionVisitor
{
    private const int MaxDepth = 512;
    private int _depth;

    internal ClosureConstantExtractor() { }

    /// <summary>
    /// Rewrites the specified expression tree to replace closure and specification instance member accesses with direct constants.
    /// </summary>
    /// <param name="expression">The expression to rewrite.</param>
    /// <returns>The rewritten expression tree without references to display classes or specification instances.</returns>
    [return: NotNullIfNotNull(nameof(expression))]
    public static Expression? Extract(Expression? expression)
    {
        if (expression is null)
        {
            return null;
        }

        return new ClosureConstantExtractor().Visit(expression)!;
    }

    public override Expression? Visit(Expression? node)
    {
        if (node is null)
        {
            return null;
        }

        if (_depth >= MaxDepth)
        {
            throw new InvalidOperationException($"Expression tree exceeds maximum supported extraction depth of {MaxDepth}.");
        }

        _depth++;
        try
        {
            return base.Visit(node);
        }
        finally
        {
            _depth--;
        }
    }

    protected override Expression VisitMember(MemberExpression node)
    {
        if (TryExtractClosureMember(node, out var constant))
        {
            return constant;
        }

        return base.VisitMember(node);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Compiler-generated display classes and Specification subclasses preserve captured state fields.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "Compiler-generated display classes and Specification subclasses preserve captured state fields.")]
    [SuppressMessage("Design", "CA1031:DoNotCatchGeneralExceptionTypes",
        Justification = "Reflection extraction must safely fall back so runtime evaluation preserves exact exception semantics.")]
    private static bool TryExtractClosureMember(MemberExpression node, [NotNullWhen(true)] out ConstantExpression? constant)
    {
        constant = null;

        var members = new List<MemberInfo>();
        Expression? current = node;

        while (true)
        {
            if (current is MemberExpression memberExpr)
            {
                members.Add(memberExpr.Member);
                current = memberExpr.Expression;
            }
            else if (current is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } unary)
            {
                current = unary.Operand;
            }
            else
            {
                break;
            }
        }

        if (current is not ConstantExpression { Value: not null } rootConstant)
        {
            return false;
        }

        var rootType = rootConstant.Value.GetType();
        if (!IsExtractableRootType(rootType))
        {
            return false;
        }

        object? currentTarget = rootConstant.Value;
        for (int i = members.Count - 1; i >= 0; i--)
        {
            if (currentTarget is null)
            {
                // An intermediate receiver in a member chain (e.g., nullConfig.MinPrice) is null:
                // do NOT collapse to Constant(null), so runtime evaluation throws NullReferenceException matching C#.
                return false;
            }

            var member = members[i];
            try
            {
                if (member is FieldInfo fi)
                {
                    currentTarget = fi.GetValue(currentTarget);
                }
                else if (member is PropertyInfo pi)
                {
                    currentTarget = pi.GetValue(currentTarget);
                }
                else
                {
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        if (currentTarget is null && node.Type.IsValueType && Nullable.GetUnderlyingType(node.Type) is null)
        {
            return false;
        }

        if (currentTarget is not null && !node.Type.IsInstanceOfType(currentTarget))
        {
            var targetUnderlying = Nullable.GetUnderlyingType(node.Type) ?? node.Type;
            try
            {
                currentTarget = targetUnderlying.IsEnum
                    ? Enum.ToObject(targetUnderlying, currentTarget)
                    : Convert.ChangeType(currentTarget, targetUnderlying, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch
            {
                return false;
            }
        }

        constant = Expression.Constant(currentTarget, node.Type);
        return true;
    }

    internal static bool IsExtractableRootType(Type type)
    {
        if (IsClosureType(type))
        {
            return true;
        }

        for (Type? current = type; current is not null && current != typeof(object); current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(Specification<>))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool IsClosureType(Type type)
    {
        return type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false) ||
               type.Name.Contains("DisplayClass", StringComparison.Ordinal);
    }
}
