// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace EricksonLopez.Specification.Linq.Internal;

/// <summary>
/// Rewrites C# 14 <c>MemoryExtensions.Contains(ReadOnlySpan&lt;T&gt;.op_Implicit(array), item)</c> nodes
/// into <c>Enumerable.Contains(array, item)</c> using statically closed generic methods (zero <c>MakeGenericMethod</c>),
/// ensuring full compatibility with LINQ providers targeting .NET 8 and .NET 9 (e.g., EF Core 8/9) without AOT/trim warnings.
/// </summary>
internal sealed class SpanContainsNormalizer : ExpressionVisitor
{
    public static readonly SpanContainsNormalizer Instance = new();

    private static readonly Dictionary<Type, MethodInfo> EnumerableContainsMethods = new()
    {
        [typeof(string)] = GetMethod<string>(),
        [typeof(int)] = GetMethod<int>(),
        [typeof(int?)] = GetMethod<int?>(),
        [typeof(long)] = GetMethod<long>(),
        [typeof(long?)] = GetMethod<long?>(),
        [typeof(Guid)] = GetMethod<Guid>(),
        [typeof(Guid?)] = GetMethod<Guid?>(),
        [typeof(short)] = GetMethod<short>(),
        [typeof(short?)] = GetMethod<short?>(),
        [typeof(byte)] = GetMethod<byte>(),
        [typeof(byte?)] = GetMethod<byte?>(),
        [typeof(decimal)] = GetMethod<decimal>(),
        [typeof(decimal?)] = GetMethod<decimal?>(),
        [typeof(double)] = GetMethod<double>(),
        [typeof(double?)] = GetMethod<double?>(),
        [typeof(float)] = GetMethod<float>(),
        [typeof(float?)] = GetMethod<float?>(),
        [typeof(bool)] = GetMethod<bool>(),
        [typeof(bool?)] = GetMethod<bool?>(),
        [typeof(char)] = GetMethod<char>(),
        [typeof(char?)] = GetMethod<char?>(),
        [typeof(DateTime)] = GetMethod<DateTime>(),
        [typeof(DateTime?)] = GetMethod<DateTime?>(),
        [typeof(DateTimeOffset)] = GetMethod<DateTimeOffset>(),
        [typeof(DateTimeOffset?)] = GetMethod<DateTimeOffset?>(),
        [typeof(DateOnly)] = GetMethod<DateOnly>(),
        [typeof(DateOnly?)] = GetMethod<DateOnly?>(),
        [typeof(TimeOnly)] = GetMethod<TimeOnly>(),
        [typeof(TimeOnly?)] = GetMethod<TimeOnly?>(),
    };

    private SpanContainsNormalizer()
    {
    }

    public static Expression<Func<T, bool>> Normalize<T>(Expression<Func<T, bool>> predicate)
        => (Expression<Func<T, bool>>)Instance.Visit(predicate);

    private static MethodInfo GetMethod<TElement>()
        => new Func<IEnumerable<TElement>, TElement, bool>(Enumerable.Contains).Method;

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node.Method.DeclaringType == typeof(MemoryExtensions) &&
            node.Method.Name == nameof(MemoryExtensions.Contains) &&
            (node.Arguments.Count == 2 ||
             (node.Arguments.Count == 3 && node.Arguments[2] is ConstantExpression { Value: null })) &&
            node.Arguments[0] is MethodCallExpression { Method.Name: "op_Implicit", Arguments.Count: 1 } spanConv &&
            EnumerableContainsMethods.TryGetValue(node.Arguments[1].Type, out var enumerableContains))
        {
            var arrayArg = Visit(spanConv.Arguments[0]);
            var itemArg = Visit(node.Arguments[1]);
            if (enumerableContains.GetParameters()[0].ParameterType.IsAssignableFrom(arrayArg.Type))
            {
                return Expression.Call(null, enumerableContains, arrayArg, itemArg);
            }
        }

        return base.VisitMethodCall(node);
    }
}
