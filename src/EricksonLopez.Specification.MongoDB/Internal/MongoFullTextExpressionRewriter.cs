// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;

namespace EricksonLopez.Specification.MongoDB.Internal;

/// <summary>
/// Rewrites <c>FullTextExtensions.MatchesFullText</c> calls inside LINQ expression trees
/// into MongoDB LINQ3-translatable case-insensitive escaped regular expression predicates.
/// </summary>
internal sealed class MongoFullTextExpressionRewriter : ExpressionVisitor
{
    private const string FullTextExtensionsTypeName = "EricksonLopez.Specification.FullTextExtensions";
    private const string MatchesFullTextMethodName = "MatchesFullText";

    internal static readonly MongoFullTextExpressionRewriter Instance = new();

    private static readonly MethodInfo RegexIsMatchMethod =
        typeof(Regex).GetMethod(nameof(Regex.IsMatch), [typeof(string), typeof(string), typeof(RegexOptions)])!;

    private static readonly MethodInfo StringToLowerMethod =
        typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;

    private static readonly MethodInfo StringContainsMethod =
        typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;

    private MongoFullTextExpressionRewriter()
    {
    }

    internal Expression<Func<TDocument, bool>> Rewrite<TDocument>(Expression<Func<TDocument, bool>> predicate) =>
        (Expression<Func<TDocument, bool>>)Visit(predicate);

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node.Arguments.Count == 2 &&
            string.Equals(node.Method.Name, MatchesFullTextMethodName, StringComparison.Ordinal) &&
            string.Equals(node.Method.DeclaringType?.FullName, FullTextExtensionsTypeName, StringComparison.Ordinal))
        {
            var targetExpr = Visit(node.Arguments[0]);
            var phraseExpr = Visit(node.Arguments[1]);

            if (TryEvaluateString(phraseExpr, out var phrase))
            {
                if (string.IsNullOrWhiteSpace(phrase))
                {
                    return Expression.Constant(false);
                }

                var escapedPattern = Regex.Escape(phrase);
                var notNull = Expression.NotEqual(targetExpr, Expression.Constant(null, typeof(string)));
                var regexMatch = Expression.Call(
                    RegexIsMatchMethod,
                    targetExpr,
                    Expression.Constant(escapedPattern, typeof(string)),
                    Expression.Constant(RegexOptions.IgnoreCase, typeof(RegexOptions)));

                return Expression.AndAlso(notNull, regexMatch);
            }

            // Document-dependent fallback: target != null && phrase != null && target.ToLower().Contains(phrase.ToLower())
            var leftNotNull = Expression.NotEqual(targetExpr, Expression.Constant(null, typeof(string)));
            var rightNotNull = Expression.NotEqual(phraseExpr, Expression.Constant(null, typeof(string)));
            var contains = Expression.Call(
                Expression.Call(targetExpr, StringToLowerMethod),
                StringContainsMethod,
                Expression.Call(phraseExpr, StringToLowerMethod));

            return Expression.AndAlso(Expression.AndAlso(leftNotNull, rightNotNull), contains);
        }

        return base.VisitMethodCall(node);
    }

    private static bool TryEvaluateString(Expression expr, out string? value)
    {
        if (expr is ConstantExpression ce)
        {
            value = ce.Value as string;
            return ce.Value is null or string;
        }

        var members = new Stack<MemberInfo>();
        Expression? current = expr;
        while (current is not null)
        {
            if (current is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary)
            {
                current = unary.Operand;
                continue;
            }

            if (current is MemberExpression me)
            {
                members.Push(me.Member);
                if (me.Expression is null)
                {
                    return TryReadMemberChain(null, members, out value);
                }

                if (me.Expression is ConstantExpression rootConst)
                {
                    return TryReadMemberChain(rootConst.Value, members, out value);
                }

                current = me.Expression;
                continue;
            }

            break;
        }

        value = null;
        return false;
    }

    private static bool TryReadMemberChain(object? target, Stack<MemberInfo> members, out string? value)
    {
        object? current = target;
        while (members.Count > 0)
        {
            var member = members.Pop();
            if (member is FieldInfo fi)
            {
                if (!fi.IsStatic && current is null)
                {
                    value = null;
                    return false;
                }

                current = fi.GetValue(current);
            }
            else if (member is PropertyInfo pi && pi.GetIndexParameters().Length == 0)
            {
                var getter = pi.GetGetMethod(nonPublic: true);
                if (getter is null || (!getter.IsStatic && current is null))
                {
                    value = null;
                    return false;
                }

                current = getter.Invoke(current, null);
            }
            else
            {
                value = null;
                return false;
            }
        }

        value = current as string;
        return current is null or string;
    }
}
