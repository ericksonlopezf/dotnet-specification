// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace EricksonLopez.Specification;

/// <summary>
/// Provides a deep structural equality comparison for expression trees with lexical De Bruijn parameter binding.
/// </summary>
internal sealed class ExpressionEqualityComparer : IEqualityComparer<Expression?>
{
    /// <summary>
    /// Gets the default singleton instance of the comparer.
    /// </summary>
    public static readonly ExpressionEqualityComparer Default = new();

    private ExpressionEqualityComparer() { }

    private const int MaxDepth = 512;

    [ThreadStatic]
    private static int s_depth;

    [ThreadStatic]
    private static List<(ParameterExpression X, ParameterExpression Y)>? s_parameterBindings;

    /// <inheritdoc/>
    [SuppressMessage("Design", "CA1065:Do not raise exceptions in unexpected locations",
        Justification = "Guards against StackOverflowException DoS attack on deeply nested ASTs.")]
    public bool Equals(Expression? x, Expression? y)
    {
        if (s_depth > MaxDepth)
        {
            throw new InvalidOperationException($"Expression tree exceeds maximum supported equality depth of {MaxDepth}.");
        }

        s_depth++;
        try
        {
            if (ReferenceEquals(x, y))
            {
                return s_parameterBindings is null || s_parameterBindings.Count == 0 || AreSharedParametersAligned(x);
            }

            if (x is null || y is null)
            {
                return false;
            }

            if (x.NodeType != y.NodeType || x.Type != y.Type)
            {
                return false;
            }

            return x switch
            {
                BinaryExpression b => EqualsBinary(b, (BinaryExpression)y),
                UnaryExpression u => EqualsUnary(u, (UnaryExpression)y),
                MethodCallExpression m => EqualsMethodCall(m, (MethodCallExpression)y),
                MemberExpression m => EqualsMember(m, (MemberExpression)y),
                ConstantExpression c => EqualsConstant(c, (ConstantExpression)y),
                ParameterExpression p => EqualsParameter(p, (ParameterExpression)y),
                LambdaExpression l => EqualsLambda(l, (LambdaExpression)y),
                ConditionalExpression c => EqualsConditional(c, (ConditionalExpression)y),
                InvocationExpression i => EqualsInvocation(i, (InvocationExpression)y),
                NewExpression n => EqualsNew(n, (NewExpression)y),
                NewArrayExpression n => EqualsNewArray(n, (NewArrayExpression)y),
                MemberInitExpression m => EqualsMemberInit(m, (MemberInitExpression)y),
                ListInitExpression l => EqualsListInit(l, (ListInitExpression)y),
                TypeBinaryExpression t => EqualsTypeBinary(t, (TypeBinaryExpression)y),
                DefaultExpression => true,
                _ => false
            };
        }
        finally
        {
            s_depth--;
        }
    }

    private static bool AreSharedParametersAligned(Expression? node)
    {
        if (node is not ParameterExpression p || s_parameterBindings is null)
        {
            return true;
        }

        int indexX = -1;
        int indexY = -1;
        for (int i = s_parameterBindings.Count - 1; i >= 0; i--)
        {
            if (indexX < 0 && ReferenceEquals(s_parameterBindings[i].X, p))
            {
                indexX = i;
            }

            if (indexY < 0 && ReferenceEquals(s_parameterBindings[i].Y, p))
            {
                indexY = i;
            }
        }

        return indexX == indexY;
    }

    /// <inheritdoc/>
    public int GetHashCode(Expression? obj)
    {
        if (obj is null)
        {
            return 0;
        }

        return ExpressionHasher.ComputeHash(obj);
    }

    private bool EqualsBinary(BinaryExpression x, BinaryExpression y) =>
        x.Method == y.Method &&
        x.IsLifted == y.IsLifted &&
        x.IsLiftedToNull == y.IsLiftedToNull &&
        Equals(x.Left, y.Left) &&
        Equals(x.Right, y.Right) &&
        Equals(x.Conversion, y.Conversion);

    private bool EqualsUnary(UnaryExpression x, UnaryExpression y) =>
        x.Method == y.Method &&
        x.IsLifted == y.IsLifted &&
        x.IsLiftedToNull == y.IsLiftedToNull &&
        Equals(x.Operand, y.Operand);

    private bool EqualsMethodCall(MethodCallExpression x, MethodCallExpression y) =>
        x.Method == y.Method &&
        Equals(x.Object, y.Object) &&
        EqualsReadOnlyCollection(x.Arguments, y.Arguments);

    private bool EqualsMember(MemberExpression x, MemberExpression y) =>
        x.Member == y.Member &&
        Equals(x.Expression, y.Expression);

    private static bool EqualsConstant(ConstantExpression x, ConstantExpression y)
    {
        if (ReferenceEquals(x.Value, y.Value))
        {
            return true;
        }

        if (x.Value is null || y.Value is null)
        {
            return false;
        }

        var typeX = x.Value.GetType();
        var typeY = y.Value.GetType();
        if (typeX != typeY)
        {
            return false;
        }

        if (ClosureConstantExtractor.IsExtractableRootType(typeX))
        {
            return EqualsClosure(x.Value, y.Value, typeX);
        }

        return Equals(x.Value, y.Value);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Compiler-generated display classes and Specification subclasses preserve captured state fields.")]
    private static bool EqualsClosure(object x, object y, Type type, HashSet<object>? visited = null)
    {
        visited ??= new HashSet<object>(ReferenceEqualityComparer.Instance);
        if (!visited.Add(x))
        {
            return true;
        }

        var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                         .OrderBy(f => f.Name, StringComparer.Ordinal);

        foreach (var field in fields)
        {
            if (field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(Lazy<>))
            {
                continue;
            }

            if (typeof(Delegate).IsAssignableFrom(field.FieldType))
            {
                continue;
            }

            var valX = field.GetValue(x);
            var valY = field.GetValue(y);

            if (ReferenceEquals(valX, valY))
            {
                continue;
            }

            if (valX is null || valY is null)
            {
                return false;
            }

            var valType = valX.GetType();
            if (valType != valY.GetType())
            {
                return false;
            }

            if (ClosureConstantExtractor.IsExtractableRootType(valType))
            {
                if (!EqualsClosure(valX, valY, valType, visited))
                {
                    return false;
                }
            }
            else if (!Equals(valX, valY))
            {
                return false;
            }
        }

        return true;
    }

    private static bool EqualsParameter(ParameterExpression x, ParameterExpression y)
    {
        if (x.Type != y.Type || x.IsByRef != y.IsByRef)
        {
            return false;
        }

        var bindings = s_parameterBindings;
        if (bindings is not null && bindings.Count > 0)
        {
            int indexX = -1;
            int indexY = -1;
            for (int i = bindings.Count - 1; i >= 0; i--)
            {
                if (indexX < 0 && ReferenceEquals(bindings[i].X, x))
                {
                    indexX = i;
                }

                if (indexY < 0 && ReferenceEquals(bindings[i].Y, y))
                {
                    indexY = i;
                }
            }

            if (indexX >= 0 || indexY >= 0)
            {
                return indexX == indexY;
            }
        }

        // Unbound free parameters outside any LambdaExpression must match by name and type.
        return string.Equals(x.Name, y.Name, StringComparison.Ordinal);
    }

    private bool EqualsLambda(LambdaExpression x, LambdaExpression y)
    {
        if (x.Parameters.Count != y.Parameters.Count)
        {
            return false;
        }

        for (int i = 0; i < x.Parameters.Count; i++)
        {
            if (x.Parameters[i].Type != y.Parameters[i].Type ||
                x.Parameters[i].IsByRef != y.Parameters[i].IsByRef)
            {
                return false;
            }
        }

        var bindings = s_parameterBindings ??= [];
        int startCount = bindings.Count;
        for (int i = 0; i < x.Parameters.Count; i++)
        {
            bindings.Add((x.Parameters[i], y.Parameters[i]));
        }

        try
        {
            return Equals(x.Body, y.Body);
        }
        finally
        {
            bindings.RemoveRange(startCount, x.Parameters.Count);
        }
    }

    private bool EqualsConditional(ConditionalExpression x, ConditionalExpression y) =>
        Equals(x.Test, y.Test) &&
        Equals(x.IfTrue, y.IfTrue) &&
        Equals(x.IfFalse, y.IfFalse);

    private bool EqualsInvocation(InvocationExpression x, InvocationExpression y) =>
        Equals(x.Expression, y.Expression) &&
        EqualsReadOnlyCollection(x.Arguments, y.Arguments);

    private bool EqualsNew(NewExpression x, NewExpression y) =>
        x.Constructor == y.Constructor &&
        EqualsReadOnlyCollection(x.Arguments, y.Arguments) &&
        EqualsReadOnlyCollection(x.Members, y.Members);

    private bool EqualsNewArray(NewArrayExpression x, NewArrayExpression y) =>
        EqualsReadOnlyCollection(x.Expressions, y.Expressions);

    private bool EqualsMemberInit(MemberInitExpression x, MemberInitExpression y) =>
        EqualsNew(x.NewExpression, y.NewExpression) &&
        EqualsReadOnlyCollection(x.Bindings, y.Bindings, EqualsMemberBinding);

    private bool EqualsListInit(ListInitExpression x, ListInitExpression y) =>
        EqualsNew(x.NewExpression, y.NewExpression) &&
        EqualsReadOnlyCollection(x.Initializers, y.Initializers, EqualsElementInit);

    private bool EqualsTypeBinary(TypeBinaryExpression x, TypeBinaryExpression y) =>
        x.TypeOperand == y.TypeOperand &&
        Equals(x.Expression, y.Expression);

    private bool EqualsMemberBinding(MemberBinding x, MemberBinding y)
    {
        if (x.BindingType != y.BindingType)
        {
            return false;
        }

        if (x.Member != y.Member)
        {
            return false;
        }

        return x switch
        {
            MemberAssignment ma => Equals(ma.Expression, ((MemberAssignment)y).Expression),
            MemberMemberBinding mb => EqualsReadOnlyCollection(mb.Bindings, ((MemberMemberBinding)y).Bindings, EqualsMemberBinding),
            MemberListBinding mlb => EqualsReadOnlyCollection(mlb.Initializers, ((MemberListBinding)y).Initializers, EqualsElementInit),
            _ => false
        };
    }

    private bool EqualsElementInit(ElementInit x, ElementInit y) =>
        x.AddMethod == y.AddMethod &&
        EqualsReadOnlyCollection(x.Arguments, y.Arguments);

    [SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance",
        Justification = "Generic overload supports polymorphic expression collections and reflective unit tests.")]
    private bool EqualsReadOnlyCollection<T>(IReadOnlyList<T>? x, IReadOnlyList<T>? y) where T : Expression
    {
        if (ReferenceEquals(x, y))
        {
            return true;
        }

        if (x is null || y is null)
        {
            return false;
        }

        if (x.Count != y.Count)
        {
            return false;
        }

        for (int i = 0; i < x.Count; i++)
        {
            if (!Equals(x[i], y[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool EqualsReadOnlyCollection<T>(IReadOnlyList<T>? x, IReadOnlyList<T>? y, Func<T, T, bool> equals)
    {
        if (ReferenceEquals(x, y))
        {
            return true;
        }

        if (x is null || y is null)
        {
            return false;
        }

        if (x.Count != y.Count)
        {
            return false;
        }

        for (int i = 0; i < x.Count; i++)
        {
            if (!equals(x[i], y[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool EqualsReadOnlyCollection(System.Collections.ObjectModel.ReadOnlyCollection<MemberInfo>? x, System.Collections.ObjectModel.ReadOnlyCollection<MemberInfo>? y)
    {
        if (ReferenceEquals(x, y))
        {
            return true;
        }

        if (x is null || y is null)
        {
            return false;
        }

        if (x.Count != y.Count)
        {
            return false;
        }

        for (int i = 0; i < x.Count; i++)
        {
            if (x[i] != y[i])
            {
                return false;
            }
        }

        return true;
    }
}
