// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace EricksonLopez.Specification;

/// <summary>
/// Provides a 100% Native AOT-safe interpreted evaluator for domain predicate expressions
/// with observational parity against JIT-compiled expression delegates.
/// </summary>
public static class ExpressionInterpreter
{
    private const int MaxDepth = 512;

    private readonly struct EvalScope
    {
        private readonly ParameterExpression _rootParam;
        private readonly object? _rootValue;
        private readonly KeyValuePair<ParameterExpression, object?>[]? _extras;

        public EvalScope(ParameterExpression rootParam, object? rootValue)
        {
            _rootParam = rootParam;
            _rootValue = rootValue;
            _extras = null;
        }

        private EvalScope(ParameterExpression rootParam, object? rootValue, KeyValuePair<ParameterExpression, object?>[] extras)
        {
            _rootParam = rootParam;
            _rootValue = rootValue;
            _extras = extras;
        }

        public EvalScope With(ParameterExpression param, object? value)
        {
            if (_extras is null)
            {
                return new EvalScope(_rootParam, _rootValue, [new KeyValuePair<ParameterExpression, object?>(param, value)]);
            }

            var next = new KeyValuePair<ParameterExpression, object?>[_extras.Length + 1];
            Array.Copy(_extras, next, _extras.Length);
            next[_extras.Length] = new KeyValuePair<ParameterExpression, object?>(param, value);
            return new EvalScope(_rootParam, _rootValue, next);
        }

        public EvalScope WithMany(System.Collections.ObjectModel.ReadOnlyCollection<ParameterExpression> parameters, object?[] values)
        {
            var current = this;
            for (int i = 0; i < parameters.Count; i++)
            {
                current = current.With(parameters[i], values[i]);
            }

            return current;
        }

        public bool TryResolve(ParameterExpression param, out object? value)
        {
            if (_extras is not null)
            {
                for (int i = _extras.Length - 1; i >= 0; i--)
                {
                    if (ReferenceEquals(_extras[i].Key, param))
                    {
                        value = _extras[i].Value;
                        return true;
                    }
                }
            }

            if (ReferenceEquals(_rootParam, param))
            {
                value = _rootValue;
                return true;
            }

            value = null;
            return false;
        }
    }

    /// <summary>
    /// Evaluates whether a predicate expression is satisfied by a candidate value without runtime IL compilation.
    /// </summary>
    /// <typeparam name="T">The candidate type.</typeparam>
    /// <param name="expression">The predicate expression to evaluate.</param>
    /// <param name="candidate">The candidate value to test.</param>
    /// <returns><see langword="true"/> if the candidate satisfies the expression; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>, or <paramref name="candidate"/> is <see langword="null"/> when <typeparamref name="T"/> is a reference type.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="expression"/> exceeds the maximum supported depth or references a disallowed method or type.</exception>
    /// <exception cref="NotSupportedException"><paramref name="expression"/> contains an expression node or operator not supported by the interpreter.</exception>
    public static bool Evaluate<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        Expression<Func<T, bool>> expression,
        T candidate)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (!typeof(T).IsValueType && candidate is null)
        {
            throw new ArgumentNullException(nameof(candidate));
        }

        if (Diagnostics.SpecificationDiagnostics.SpecificationsEvaluated.Enabled)
        {
            Diagnostics.SpecificationDiagnostics.SpecificationsEvaluated.Add(1);
        }

        return EvaluateCore(expression, candidate);
    }

    internal static bool EvaluateCore<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        Expression<Func<T, bool>> expression,
        T candidate)
    {
        var result = EvaluateNode(expression.Body, expression.Parameters[0], candidate, 0);
        return result is bool b && b;
    }

    private static object? EvaluateNode<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        Expression node,
        ParameterExpression param,
        T candidate,
        int depth)
    {
        return EvaluateNodeScoped<T>(node, new EvalScope(param, candidate), depth);
    }

    private static object? EvaluateNodeScoped<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        Expression node,
        in EvalScope scope,
        int depth)
    {
        if (depth > MaxDepth)
        {
            throw new InvalidOperationException($"Expression tree exceeds maximum supported evaluation depth of {MaxDepth}.");
        }

        return node switch
        {
            ConstantExpression c => c.Value,
            ParameterExpression p when scope.TryResolve(p, out var boundVal) => boundVal,
            MemberExpression m => EvaluateMember<T>(m, in scope, depth + 1),
            BinaryExpression b => EvaluateBinary<T>(b, in scope, depth + 1),
            UnaryExpression u => EvaluateUnary<T>(u, in scope, depth + 1),
            ConditionalExpression cond => EvaluateConditional<T>(cond, in scope, depth + 1),
            TypeBinaryExpression tb => EvaluateTypeBinary<T>(tb, in scope, depth + 1),
            MethodCallExpression mc => EvaluateMethodCall<T>(mc, in scope, depth + 1),
            NewExpression ne => EvaluateNew<T>(ne, in scope, depth + 1),
            NewArrayExpression na => EvaluateNewArray<T>(na, in scope, depth + 1),
            DefaultExpression de => de.Type.IsValueType && Nullable.GetUnderlyingType(de.Type) is null ? CreateDefaultValueType(de.Type) : null,
            InvocationExpression inv => EvaluateInvocation<T>(inv, in scope, depth + 1),
            _ => throw new NotSupportedException(
                $"Expression node type '{node.NodeType}' is not supported by the interpreted evaluator. " +
                "Use ToCompiledPredicate() in JIT environments for full expression support.")
        };
    }

    [UnconditionalSuppressMessage("Trimming", "IL2067",
        Justification = "Value types present in an expression tree have their default metadata preserved by the compiler.")]
    private static object? CreateDefaultValueType(Type valueType)
        => System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(valueType);

    [SuppressMessage("Usage", "CA2201:Do not raise reserved exception types",
        Justification = "Interpreter intentionally reproduces CLR NullReferenceException semantics on null dereference for parity with Expression.Compile().")]
    [DoesNotReturn]
    private static object? ThrowNullReference(string message)
        => throw new NullReferenceException(message);

    [SuppressMessage("Usage", "CA2208:Instantiate argument exceptions correctly",
        Justification = "Reproduces System.Linq.Enumerable parameter name 'source' when evaluating LINQ operators on a null sequence.")]
    [DoesNotReturn]
    private static void ThrowNullLinqSource()
        => throw new ArgumentNullException("source");

    private static object? InvokeUnwrapped(Func<object?> action)
    {
        try
        {
            return action();
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            return null;
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2072",
        Justification = "EvaluateMember reflects over declared properties and fields preserved via DynamicallyAccessedMembers on T.")]
    private static object? EvaluateMember<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        MemberExpression m,
        in EvalScope scope,
        int depth)
    {
        object? instance = null;
        if (m.Expression is not null)
        {
            instance = EvaluateNodeScoped<T>(m.Expression, in scope, depth);
            if (instance is null)
            {
                if (Nullable.GetUnderlyingType(m.Expression.Type) is not null)
                {
                    if (m.Member.Name == "HasValue")
                    {
                        return false;
                    }

                    if (m.Member.Name == "Value")
                    {
                        throw new InvalidOperationException("Nullable object must have a value.");
                    }
                }

                return ThrowNullReference($"Object reference not set to an instance of an object while accessing member '{m.Member.Name}'.");
            }

            if (Nullable.GetUnderlyingType(m.Expression.Type) is not null)
            {
                if (m.Member.Name == "HasValue")
                {
                    return true;
                }

                if (m.Member.Name == "Value")
                {
                    return instance;
                }
            }
        }

        return m.Member switch
        {
            PropertyInfo p => InvokeUnwrapped(() => p.GetValue(instance)),
            FieldInfo f => InvokeUnwrapped(() => f.GetValue(instance)),
            _ => throw new NotSupportedException($"Unsupported member type: {m.Member.GetType().Name}")
        };
    }

    private static object? EvaluateBinary<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        BinaryExpression b,
        in EvalScope scope,
        int depth)
    {
        if (b.NodeType == ExpressionType.AndAlso && b.Method is null)
        {
            var left = EvaluateNodeScoped<T>(b.Left, in scope, depth);
            if (left is false)
            {
                return false;
            }

            var right = EvaluateNodeScoped<T>(b.Right, in scope, depth);
            if (right is false)
            {
                return false;
            }

            if (left is null || right is null)
            {
                return null;
            }

            return true;
        }

        if (b.NodeType == ExpressionType.OrElse && b.Method is null)
        {
            var left = EvaluateNodeScoped<T>(b.Left, in scope, depth);
            if (left is true)
            {
                return true;
            }

            var right = EvaluateNodeScoped<T>(b.Right, in scope, depth);
            if (right is true)
            {
                return true;
            }

            if (left is null || right is null)
            {
                return null;
            }

            return false;
        }

        if (b.NodeType == ExpressionType.Coalesce)
        {
            var left = EvaluateNodeScoped<T>(b.Left, in scope, depth);
            if (left is not null)
            {
                if (b.Conversion is not null)
                {
                    return EvaluateNodeScoped<T>(
                        b.Conversion.Body,
                        scope.With(b.Conversion.Parameters[0], left),
                        depth + 1);
                }

                return left;
            }

            return EvaluateNodeScoped<T>(b.Right, in scope, depth);
        }

        if (b.NodeType == ExpressionType.ArrayIndex)
        {
            var arrayObj = EvaluateNodeScoped<T>(b.Left, in scope, depth)
                ?? ThrowNullReference("Cannot index into a null array reference.")!;
            var indexObj = EvaluateNodeScoped<T>(b.Right, in scope, depth)
                ?? throw new InvalidOperationException("Array index cannot be null.");
            int index = Convert.ToInt32(indexObj, CultureInfo.InvariantCulture);
            return ((Array)arrayObj).GetValue(index);
        }

        var leftVal = EvaluateNodeScoped<T>(b.Left, in scope, depth);
        var rightVal = EvaluateNodeScoped<T>(b.Right, in scope, depth);

        // Non-short-circuit Kleene 3-valued Boolean operators (&, |, ^)
        if ((b.Type == typeof(bool) || b.Type == typeof(bool?)) && b.Method is null)
        {
            if (b.NodeType == ExpressionType.And)
            {
                if (leftVal is false || rightVal is false)
                {
                    return false;
                }

                if (leftVal is null || rightVal is null)
                {
                    return null;
                }

                return true;
            }

            if (b.NodeType == ExpressionType.Or)
            {
                if (leftVal is true || rightVal is true)
                {
                    return true;
                }

                if (leftVal is null || rightVal is null)
                {
                    return null;
                }

                return false;
            }

            if (b.NodeType == ExpressionType.ExclusiveOr)
            {
                if (leftVal is null || rightVal is null)
                {
                    return null;
                }

                return (bool)leftVal ^ (bool)rightVal;
            }
        }

        // Custom operator method defined on value objects, DateTime, decimal, Guid, etc.
        if (b.Method is not null)
        {
            EnsureSafeMethod(b.Method);
            if (b.IsLifted)
            {
                if (b.IsLiftedToNull)
                {
                    if (leftVal is null || rightVal is null)
                    {
                        return null;
                    }
                }
                else if (leftVal is null || rightVal is null)
                {
                    return b.NodeType switch
                    {
                        ExpressionType.Equal => leftVal is null && rightVal is null,
                        ExpressionType.NotEqual => !(leftVal is null && rightVal is null),
                        ExpressionType.GreaterThan or
                        ExpressionType.GreaterThanOrEqual or
                        ExpressionType.LessThan or
                        ExpressionType.LessThanOrEqual => false,
                        _ => null
                    };
                }
            }

            return InvokeUnwrapped(() => b.Method.Invoke(null, [leftVal, rightVal]));
        }

        // IEEE 754 floating-point comparisons (NaN != NaN, -0.0 == +0.0)
        if (leftVal is double ld && rightVal is double rd)
        {
            return EvaluateDoubleBinary(b.NodeType, ld, rd);
        }

        if (leftVal is float lf && rightVal is float rf)
        {
            return EvaluateFloatBinary(b.NodeType, lf, rf);
        }

        if (leftVal is null || rightVal is null)
        {
            if (b.IsLiftedToNull && IsArithmeticOrBitwise(b.NodeType))
            {
                return null;
            }

            return b.NodeType switch
            {
                ExpressionType.Equal => leftVal is null && rightVal is null,
                ExpressionType.NotEqual => !(leftVal is null && rightVal is null),
                ExpressionType.GreaterThan or
                ExpressionType.GreaterThanOrEqual or
                ExpressionType.LessThan or
                ExpressionType.LessThanOrEqual => false,
                _ => throw new NotSupportedException($"Binary operator '{b.NodeType}' is not supported by the interpreted evaluator.")
            };
        }

        if (IsArithmeticOrBitwise(b.NodeType))
        {
            return EvaluateArithmeticOrBitwise(b.NodeType, leftVal, rightVal);
        }

        return b.NodeType switch
        {
            ExpressionType.Equal => EqualsValues(leftVal, rightVal),
            ExpressionType.NotEqual => !EqualsValues(leftVal, rightVal),
            ExpressionType.GreaterThan => CompareValues(leftVal, rightVal) > 0,
            ExpressionType.GreaterThanOrEqual => CompareValues(leftVal, rightVal) >= 0,
            ExpressionType.LessThan => CompareValues(leftVal, rightVal) < 0,
            ExpressionType.LessThanOrEqual => CompareValues(leftVal, rightVal) <= 0,
            _ => throw new NotSupportedException($"Binary operator '{b.NodeType}' is not supported by the interpreted evaluator.")
        };
    }

    private static bool EqualsValues(object leftVal, object rightVal)
    {
        if (leftVal is double ld && rightVal is double rd)
        {
            return ld == rd;
        }

        if (leftVal is float lf && rightVal is float rf)
        {
            return lf == rf;
        }

        return Equals(leftVal, rightVal);
    }

    private static object EvaluateDoubleBinary(ExpressionType nodeType, double left, double right) => nodeType switch
    {
        ExpressionType.Equal => left == right,
        ExpressionType.NotEqual => left != right,
        ExpressionType.GreaterThan => left > right,
        ExpressionType.GreaterThanOrEqual => left >= right,
        ExpressionType.LessThan => left < right,
        ExpressionType.LessThanOrEqual => left <= right,
        ExpressionType.Add or ExpressionType.AddChecked => left + right,
        ExpressionType.Subtract or ExpressionType.SubtractChecked => left - right,
        ExpressionType.Multiply or ExpressionType.MultiplyChecked => left * right,
        ExpressionType.Divide => left / right,
        ExpressionType.Modulo => left % right,
        _ => throw new NotSupportedException($"Binary operator '{nodeType}' is not supported by the interpreted evaluator.")
    };

    private static object EvaluateFloatBinary(ExpressionType nodeType, float left, float right) => nodeType switch
    {
        ExpressionType.Equal => left == right,
        ExpressionType.NotEqual => left != right,
        ExpressionType.GreaterThan => left > right,
        ExpressionType.GreaterThanOrEqual => left >= right,
        ExpressionType.LessThan => left < right,
        ExpressionType.LessThanOrEqual => left <= right,
        ExpressionType.Add or ExpressionType.AddChecked => left + right,
        ExpressionType.Subtract or ExpressionType.SubtractChecked => left - right,
        ExpressionType.Multiply or ExpressionType.MultiplyChecked => left * right,
        ExpressionType.Divide => left / right,
        ExpressionType.Modulo => left % right,
        _ => throw new NotSupportedException($"Binary operator '{nodeType}' is not supported by the interpreted evaluator.")
    };

    private static bool IsArithmeticOrBitwise(ExpressionType nodeType) => nodeType is
        ExpressionType.Add or ExpressionType.AddChecked or
        ExpressionType.Subtract or ExpressionType.SubtractChecked or
        ExpressionType.Multiply or ExpressionType.MultiplyChecked or
        ExpressionType.Divide or ExpressionType.Modulo or
        ExpressionType.And or ExpressionType.Or or ExpressionType.ExclusiveOr or
        ExpressionType.LeftShift or ExpressionType.RightShift;

    private static object EvaluateArithmeticOrBitwise(ExpressionType nodeType, object left, object right)
    {
        if (left is int li && right is int ri)
        {
            return nodeType switch
            {
                ExpressionType.Add => unchecked(li + ri),
                ExpressionType.AddChecked => checked(li + ri),
                ExpressionType.Subtract => unchecked(li - ri),
                ExpressionType.SubtractChecked => checked(li - ri),
                ExpressionType.Multiply => unchecked(li * ri),
                ExpressionType.MultiplyChecked => checked(li * ri),
                ExpressionType.Divide => li / ri,
                ExpressionType.Modulo => li % ri,
                ExpressionType.And => li & ri,
                ExpressionType.Or => li | ri,
                ExpressionType.ExclusiveOr => li ^ ri,
                ExpressionType.LeftShift => li << ri,
                ExpressionType.RightShift => li >> ri,
                _ => throw new NotSupportedException($"Binary operator '{nodeType}' is not supported by the interpreted evaluator.")
            };
        }

        if (left is long ll && right is long rl)
        {
            return nodeType switch
            {
                ExpressionType.Add => unchecked(ll + rl),
                ExpressionType.AddChecked => checked(ll + rl),
                ExpressionType.Subtract => unchecked(ll - rl),
                ExpressionType.SubtractChecked => checked(ll - rl),
                ExpressionType.Multiply => unchecked(ll * rl),
                ExpressionType.MultiplyChecked => checked(ll * rl),
                ExpressionType.Divide => ll / rl,
                ExpressionType.Modulo => ll % rl,
                ExpressionType.And => ll & rl,
                ExpressionType.Or => ll | rl,
                ExpressionType.ExclusiveOr => ll ^ rl,
                _ => throw new NotSupportedException($"Binary operator '{nodeType}' is not supported by the interpreted evaluator.")
            };
        }

        if (left is long llShift && right is int riShift)
        {
            return nodeType switch
            {
                ExpressionType.LeftShift => llShift << riShift,
                ExpressionType.RightShift => llShift >> riShift,
                _ => throw new NotSupportedException($"Binary operator '{nodeType}' is not supported by the interpreted evaluator.")
            };
        }

        if (left is decimal lm && right is decimal rm)
        {
            return nodeType switch
            {
                ExpressionType.Add or ExpressionType.AddChecked => lm + rm,
                ExpressionType.Subtract or ExpressionType.SubtractChecked => lm - rm,
                ExpressionType.Multiply or ExpressionType.MultiplyChecked => lm * rm,
                ExpressionType.Divide => lm / rm,
                ExpressionType.Modulo => lm % rm,
                _ => throw new NotSupportedException($"Binary operator '{nodeType}' is not supported by the interpreted evaluator.")
            };
        }

        throw new NotSupportedException($"Binary operator '{nodeType}' is not supported for operand types '{left.GetType().Name}' and '{right.GetType().Name}'.");
    }

    private static object? EvaluateConditional<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        ConditionalExpression cond,
        in EvalScope scope,
        int depth)
    {
        var test = EvaluateNodeScoped<T>(cond.Test, in scope, depth);
        return test is true
            ? EvaluateNodeScoped<T>(cond.IfTrue, in scope, depth)
            : EvaluateNodeScoped<T>(cond.IfFalse, in scope, depth);
    }

    private static object? EvaluateTypeBinary<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        TypeBinaryExpression tb,
        in EvalScope scope,
        int depth)
    {
        if (tb.NodeType == ExpressionType.TypeIs)
        {
            var operand = EvaluateNodeScoped<T>(tb.Expression, in scope, depth);
            return operand is not null && tb.TypeOperand.IsAssignableFrom(operand.GetType());
        }

        throw new NotSupportedException($"TypeBinary operator '{tb.NodeType}' is not supported by the interpreted evaluator.");
    }

    private static object? EvaluateUnary<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        UnaryExpression u,
        in EvalScope scope,
        int depth)
    {
        if (u.NodeType == ExpressionType.Quote)
        {
            return u.Operand;
        }

        var operand = EvaluateNodeScoped<T>(u.Operand, in scope, depth);

        if (u.Method is not null)
        {
            EnsureSafeMethod(u.Method);
            if (u.IsLiftedToNull && operand is null)
            {
                return null;
            }

            return InvokeUnwrapped(() => u.Method.Invoke(null, [operand]));
        }

        return u.NodeType switch
        {
            ExpressionType.Not => EvaluateNot(u, operand),
            ExpressionType.OnesComplement => EvaluateOnesComplement(u, operand),
            ExpressionType.Negate => EvaluateNegate(u, operand, isChecked: false),
            ExpressionType.NegateChecked => EvaluateNegate(u, operand, isChecked: true),
            ExpressionType.UnaryPlus => operand,
            ExpressionType.Convert => ConvertOperand(operand, u.Type, isChecked: false),
            ExpressionType.ConvertChecked => ConvertOperand(operand, u.Type, isChecked: true),
            ExpressionType.TypeAs => operand is not null && u.Type.IsAssignableFrom(operand.GetType()) ? operand : null,
            ExpressionType.ArrayLength => ((Array)(operand ?? ThrowNullReference("Cannot read length of a null array.")!)).Length,
            _ => throw new NotSupportedException($"Unary operator '{u.NodeType}' is not supported by the interpreted evaluator.")
        };
    }

    private static object? EvaluateNot(UnaryExpression u, object? operand)
    {
        if (operand is null)
        {
            if (u.IsLiftedToNull || Nullable.GetUnderlyingType(u.Type) is not null)
            {
                return null;
            }

            return true;
        }

        if (operand is bool b)
        {
            return !b;
        }

        return EvaluateOnesComplement(u, operand);
    }

    private static object? EvaluateOnesComplement(UnaryExpression u, object? operand)
    {
        if (operand is null)
        {
            return u.IsLiftedToNull ? null : throw new InvalidOperationException("Cannot apply bitwise complement to null.");
        }

        return operand switch
        {
            int i => ~i,
            long l => ~l,
            uint ui => ~ui,
            ulong ul => ~ul,
            short s => (short)~s,
            ushort us => (ushort)~us,
            byte by => (byte)~by,
            sbyte sb => (sbyte)~sb,
            _ => throw new NotSupportedException($"OnesComplement is not supported on type '{operand.GetType().Name}'.")
        };
    }

    private static object? EvaluateNegate(UnaryExpression u, object? operand, bool isChecked)
    {
        if (operand is null)
        {
            return u.IsLiftedToNull ? null : throw new InvalidOperationException("Cannot negate null.");
        }

        return operand switch
        {
            int i => isChecked ? checked(-i) : unchecked(-i),
            long l => isChecked ? checked(-l) : unchecked(-l),
            decimal m => -m,
            double d => -d,
            float f => -f,
            short s => isChecked ? checked((short)-s) : unchecked((short)-s),
            sbyte sb => isChecked ? checked((sbyte)-sb) : unchecked((sbyte)-sb),
            _ => throw new NotSupportedException($"Unary negate is not supported on type '{operand.GetType().Name}'.")
        };
    }

    private static object? ConvertOperand(object? operand, Type targetType, bool isChecked)
    {
        if (operand is null)
        {
            if (targetType.IsValueType && Nullable.GetUnderlyingType(targetType) is null)
            {
                throw new InvalidOperationException($"Nullable object must have a value when converting to '{targetType.Name}'.");
            }

            return null;
        }

        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;

        if (underlying.IsInstanceOfType(operand))
        {
            return operand;
        }

        if (underlying.IsEnum)
        {
            return Enum.ToObject(underlying, operand);
        }

        if (!isChecked && operand is IConvertible)
        {
            if (underlying == typeof(int) && operand is long lToInt)
            {
                return unchecked((int)lToInt);
            }

            if (underlying == typeof(byte) && operand is int iToByte)
            {
                return unchecked((byte)iToByte);
            }
        }

        return Convert.ChangeType(operand, underlying, CultureInfo.InvariantCulture);
    }

    private static object? EvaluateNew<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        NewExpression ne,
        in EvalScope scope,
        int depth)
    {
        if (ne.Constructor is null)
        {
            return CreateDefaultValueType(ne.Type);
        }

        if (ne.Constructor.DeclaringType is not null)
        {
            EnsureSafeType(ne.Constructor.DeclaringType, ne.Constructor.Name);
        }

        var args = new object?[ne.Arguments.Count];
        for (int i = 0; i < ne.Arguments.Count; i++)
        {
            args[i] = EvaluateNodeScoped<T>(ne.Arguments[i], in scope, depth);
        }

        return InvokeUnwrapped(() => ne.Constructor.Invoke(args));
    }

    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode",
        Justification = "Handles common primitive/reference array element types explicitly for AOT before Array.CreateInstance fallback.")]
    private static Array EvaluateNewArray<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        NewArrayExpression na,
        in EvalScope scope,
        int depth)
    {
        var elementType = na.Type.GetElementType()!;
        if (na.NodeType != ExpressionType.NewArrayInit)
        {
            throw new NotSupportedException($"NewArray operator '{na.NodeType}' is not supported by the interpreted evaluator.");
        }

        int len = na.Expressions.Count;
        var array = CreateTypedArray(elementType, len);
        for (int i = 0; i < len; i++)
        {
            array.SetValue(EvaluateNodeScoped<T>(na.Expressions[i], in scope, depth), i);
        }

        return array;
    }

    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode",
        Justification = "Common value-type arrays are allocated statically; reference-type arrays share object[] representation in Native AOT.")]
    private static Array CreateTypedArray(Type elementType, int length)
    {
        if (elementType == typeof(int)) return new int[length];
        if (elementType == typeof(long)) return new long[length];
        if (elementType == typeof(string)) return new string[length];
        if (elementType == typeof(Guid)) return new Guid[length];
        if (elementType == typeof(decimal)) return new decimal[length];
        if (elementType == typeof(double)) return new double[length];
        if (elementType == typeof(bool)) return new bool[length];
        if (elementType == typeof(byte)) return new byte[length];
        if (elementType == typeof(char)) return new char[length];
        if (elementType == typeof(DateTime)) return new DateTime[length];
        if (elementType == typeof(DateTimeOffset)) return new DateTimeOffset[length];
        if (elementType == typeof(object)) return new object[length];
        return Array.CreateInstance(elementType, length);
    }

    private static object? EvaluateInvocation<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        InvocationExpression inv,
        in EvalScope scope,
        int depth)
    {
        var argValues = new object?[inv.Arguments.Count];
        for (int i = 0; i < inv.Arguments.Count; i++)
        {
            argValues[i] = EvaluateNodeScoped<T>(inv.Arguments[i], in scope, depth);
        }

        var targetExpr = inv.Expression is UnaryExpression { NodeType: ExpressionType.Quote } q ? q.Operand : inv.Expression;
        if (targetExpr is LambdaExpression lambda)
        {
            var innerScope = scope.WithMany(lambda.Parameters, argValues);
            return EvaluateNodeScoped<T>(lambda.Body, in innerScope, depth + 1);
        }

        var targetDelegate = EvaluateNodeScoped<T>(inv.Expression, in scope, depth) as Delegate
            ?? (Delegate)ThrowNullReference("Cannot invoke a null delegate.")!;
        return InvokeUnwrapped(() => targetDelegate.DynamicInvoke(argValues));
    }

    private static object? EvaluateMethodCall<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        MethodCallExpression mc,
        in EvalScope scope,
        int depth)
    {
        EnsureSafeMethod(mc.Method);

        // AOT-safe direct interpretation of LINQ sequence operators with nested lambdas (zero Reflection.Emit!)
        if ((mc.Method.DeclaringType == typeof(Enumerable) || mc.Method.DeclaringType == typeof(Queryable)) &&
            TryEvaluateLinqSequenceCall<T>(mc, in scope, depth, out var linqResult))
        {
            return linqResult;
        }

        // C# 14 / .NET 10 ByRefLike span conversions and MemoryExtensions.Contains cannot be boxed via MethodInfo.Invoke
        if (mc.Method.Name == "op_Implicit" &&
            mc.Arguments.Count == 1 &&
            mc.Method.DeclaringType is { IsGenericType: true } spanDeclType &&
            (spanDeclType.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>) ||
             spanDeclType.GetGenericTypeDefinition() == typeof(Span<>)))
        {
            return EvaluateNodeScoped<T>(mc.Arguments[0], in scope, depth);
        }

        if (mc.Method.DeclaringType == typeof(MemoryExtensions) &&
            mc.Method.Name == nameof(MemoryExtensions.Contains) &&
            mc.Arguments.Count is 2 or 3)
        {
            return EvaluateMemoryExtensionsContains<T>(mc, in scope, depth);
        }

        object? instance = null;
        if (mc.Object is not null)
        {
            instance = EvaluateNodeScoped<T>(mc.Object, in scope, depth);
            if (instance is null && !mc.Method.IsStatic)
            {
                if (Nullable.GetUnderlyingType(mc.Object.Type) is Type nullableUnderlying)
                {
                    if (mc.Method.Name == "GetValueOrDefault")
                    {
                        return mc.Arguments.Count == 1
                            ? EvaluateNodeScoped<T>(mc.Arguments[0], in scope, depth)
                            : CreateDefaultValueType(nullableUnderlying);
                    }

                    if (mc.Method.Name == nameof(ToString))
                    {
                        return string.Empty;
                    }

                    if (mc.Method.Name == nameof(Equals) && mc.Arguments.Count == 1)
                    {
                        return EvaluateNodeScoped<T>(mc.Arguments[0], in scope, depth) is null;
                    }

                    if (mc.Method.Name == nameof(GetHashCode))
                    {
                        return 0;
                    }
                }

                return ThrowNullReference($"Object reference not set to an instance of an object while calling '{mc.Method.Name}'.");
            }
        }

        var args = new object?[mc.Arguments.Count];
        for (var i = 0; i < mc.Arguments.Count; i++)
        {
            args[i] = EvaluateNodeScoped<T>(mc.Arguments[i], in scope, depth);
        }

        return InvokeUnwrapped(() => mc.Method.Invoke(instance, args));
    }

    private static bool EvaluateMemoryExtensionsContains<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        MethodCallExpression mc,
        in EvalScope scope,
        int depth)
    {
        var sourceObj = EvaluateNodeScoped<T>(mc.Arguments[0], in scope, depth);
        var itemObj = EvaluateNodeScoped<T>(mc.Arguments[1], in scope, depth);
        var comparerObj = mc.Arguments.Count == 3
            ? EvaluateNodeScoped<T>(mc.Arguments[2], in scope, depth)
            : null;

        if (sourceObj is null)
        {
            return false;
        }

        if (comparerObj is not null)
        {
            if (comparerObj is not System.Collections.IEqualityComparer nonGenericComparer)
            {
                throw new NotSupportedException(
                    $"Custom comparer '{comparerObj.GetType().Name}' must implement System.Collections.IEqualityComparer for AOT-safe MemoryExtensions.Contains evaluation.");
            }

            if (sourceObj is System.Collections.IEnumerable seqWithComparer)
            {
                foreach (var element in seqWithComparer)
                {
                    if (nonGenericComparer.Equals(element, itemObj))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        if (sourceObj is System.Collections.IEnumerable sequence)
        {
            foreach (var element in sequence)
            {
                if (Equals(element, itemObj))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static LambdaExpression? ExtractSubLambda(Expression expr)
    {
        if (expr is UnaryExpression { NodeType: ExpressionType.Quote } quote)
        {
            expr = quote.Operand;
        }

        return expr as LambdaExpression;
    }

    private static bool TryEvaluateLinqSequenceCall<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        MethodCallExpression mc,
        in EvalScope scope,
        int depth,
        out object? result)
    {
        result = null;
        if (mc.Arguments.Count == 0)
        {
            return false;
        }

        LambdaExpression? subLambda = mc.Arguments.Count >= 2 ? ExtractSubLambda(mc.Arguments[1]) : null;
        bool hasLambdaArg = subLambda is not null;

        // Only intercept sequence operators when a sub-lambda is present OR when the source was produced by an interpreted Where/Select
        var methodName = mc.Method.Name;
        bool isSupportedOperator = methodName is
            nameof(Enumerable.Any) or
            nameof(Enumerable.All) or
            nameof(Enumerable.Count) or
            nameof(Enumerable.LongCount) or
            nameof(Enumerable.Where) or
            nameof(Enumerable.Select) or
            nameof(Enumerable.First) or
            nameof(Enumerable.FirstOrDefault) or
            nameof(Enumerable.Single) or
            nameof(Enumerable.SingleOrDefault) or
            nameof(Enumerable.Contains);

        if (!isSupportedOperator)
        {
            return false;
        }

        var sourceObj = EvaluateNodeScoped<T>(mc.Arguments[0], in scope, depth);
        if (!hasLambdaArg && sourceObj is not InterpretedSequence)
        {
            return false;
        }

        if (sourceObj is null)
        {
            ThrowNullLinqSource();
        }

        var sequence = (IEnumerable)sourceObj;

        switch (methodName)
        {
            case nameof(Enumerable.Any):
                {
                    foreach (var item in sequence)
                    {
                        if (subLambda is null || EvaluatePredicateLambda<T>(subLambda, item, in scope, depth))
                        {
                            result = true;
                            return true;
                        }
                    }

                    result = false;
                    return true;
                }
            case nameof(Enumerable.All):
                {
                    if (subLambda is null)
                    {
                        return false;
                    }

                    foreach (var item in sequence)
                    {
                        if (!EvaluatePredicateLambda<T>(subLambda, item, in scope, depth))
                        {
                            result = false;
                            return true;
                        }
                    }

                    result = true;
                    return true;
                }
            case nameof(Enumerable.Count):
                {
                    int count = 0;
                    foreach (var item in sequence)
                    {
                        if (subLambda is null || EvaluatePredicateLambda<T>(subLambda, item, in scope, depth))
                        {
                            checked { count++; }
                        }
                    }

                    result = count;
                    return true;
                }
            case nameof(Enumerable.LongCount):
                {
                    long count = 0;
                    foreach (var item in sequence)
                    {
                        if (subLambda is null || EvaluatePredicateLambda<T>(subLambda, item, in scope, depth))
                        {
                            checked { count++; }
                        }
                    }

                    result = count;
                    return true;
                }
            case nameof(Enumerable.Where):
                {
                    if (subLambda is null || subLambda.Parameters.Count != 1)
                    {
                        return false;
                    }

                    var filtered = new List<object?>();
                    foreach (var item in sequence)
                    {
                        if (EvaluatePredicateLambda<T>(subLambda, item, in scope, depth))
                        {
                            filtered.Add(item);
                        }
                    }

                    result = new InterpretedSequence(filtered);
                    return true;
                }
            case nameof(Enumerable.Select):
                {
                    if (subLambda is null || subLambda.Parameters.Count != 1)
                    {
                        return false;
                    }

                    var projected = new List<object?>();
                    foreach (var item in sequence)
                    {
                        var innerScope = scope.With(subLambda.Parameters[0], item);
                        projected.Add(EvaluateNodeScoped<T>(subLambda.Body, in innerScope, depth + 1));
                    }

                    result = new InterpretedSequence(projected);
                    return true;
                }
            case nameof(Enumerable.Contains):
                {
                    if (mc.Arguments.Count != 2)
                    {
                        return false;
                    }

                    var targetVal = EvaluateNodeScoped<T>(mc.Arguments[1], in scope, depth);
                    foreach (var item in sequence)
                    {
                        if (Equals(item, targetVal))
                        {
                            result = true;
                            return true;
                        }
                    }

                    result = false;
                    return true;
                }
            case nameof(Enumerable.First):
            case nameof(Enumerable.FirstOrDefault):
                {
                    foreach (var item in sequence)
                    {
                        if (subLambda is null || EvaluatePredicateLambda<T>(subLambda, item, in scope, depth))
                        {
                            result = item;
                            return true;
                        }
                    }

                    if (methodName == nameof(Enumerable.First))
                    {
                        throw new InvalidOperationException("Sequence contains no matching element.");
                    }

                    result = mc.Method.ReturnType.IsValueType && Nullable.GetUnderlyingType(mc.Method.ReturnType) is null
                        ? CreateDefaultValueType(mc.Method.ReturnType)
                        : null;
                    return true;
                }
            case nameof(Enumerable.Single):
            case nameof(Enumerable.SingleOrDefault):
                {
                    bool found = false;
                    object? match = null;
                    foreach (var item in sequence)
                    {
                        if (subLambda is null || EvaluatePredicateLambda<T>(subLambda, item, in scope, depth))
                        {
                            if (found)
                            {
                                throw new InvalidOperationException("Sequence contains more than one matching element.");
                            }

                            found = true;
                            match = item;
                        }
                    }

                    if (found)
                    {
                        result = match;
                        return true;
                    }

                    if (methodName == nameof(Enumerable.Single))
                    {
                        throw new InvalidOperationException("Sequence contains no matching element.");
                    }

                    result = mc.Method.ReturnType.IsValueType && Nullable.GetUnderlyingType(mc.Method.ReturnType) is null
                        ? CreateDefaultValueType(mc.Method.ReturnType)
                        : null;
                    return true;
                }
            default:
                return false;
        }
    }

    private static bool EvaluatePredicateLambda<
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.PublicFields)] T>(
        LambdaExpression lambda,
        object? item,
        in EvalScope scope,
        int depth)
    {
        var innerScope = scope.With(lambda.Parameters[0], item);
        var val = EvaluateNodeScoped<T>(lambda.Body, in innerScope, depth + 1);
        return val is bool b && b;
    }

    private sealed class InterpretedSequence : IEnumerable<object?>
    {
        private readonly List<object?> _items;

        public InterpretedSequence(List<object?> items) => _items = items;

        public IEnumerator<object?> GetEnumerator() => _items.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();
    }

    private static readonly HashSet<Type> SafeAllowedTypes =
    [
        typeof(string),
        typeof(bool),
        typeof(char),
        typeof(byte),
        typeof(sbyte),
        typeof(short),
        typeof(ushort),
        typeof(int),
        typeof(uint),
        typeof(long),
        typeof(ulong),
        typeof(float),
        typeof(double),
        typeof(decimal),
        typeof(DateTime),
        typeof(DateTimeOffset),
        typeof(TimeSpan),
        typeof(DateOnly),
        typeof(TimeOnly),
        typeof(Guid),
        typeof(Math),
        typeof(MathF),
        typeof(Enumerable),
        typeof(Queryable),
        typeof(MemoryExtensions),
        typeof(StringComparer),
        typeof(object),
        typeof(IEnumerable),
        typeof(IEnumerable<>),
        typeof(ICollection<>),
        typeof(IList<>),
        typeof(IReadOnlyCollection<>),
        typeof(IReadOnlyList<>),
        typeof(List<>),
        typeof(HashSet<>),
        typeof(ISet<>),
        typeof(IReadOnlySet<>),
        typeof(Dictionary<,>),
        typeof(IDictionary<,>),
        typeof(IReadOnlyDictionary<,>),
        typeof(KeyValuePair<,>),
        typeof(Array),
        typeof(ReadOnlySpan<>),
        typeof(Span<>),
        typeof(Nullable<>),
        typeof(Nullable),
        typeof(Convert)
    ];

    private static void EnsureSafeMethod(MethodInfo method)
    {
        var declaringType = method.DeclaringType;
        if (declaringType is null)
        {
            throw new InvalidOperationException("Methods without a declaring type are not permitted in interpreted specification evaluation for security reasons.");
        }

        EnsureSafeType(declaringType, method.Name);
    }

    private static void EnsureSafeType(Type declaringType, string memberName)
    {
        if (SafeAllowedTypes.Contains(declaringType))
        {
            return;
        }

        if (declaringType.IsGenericType && SafeAllowedTypes.Contains(declaringType.GetGenericTypeDefinition()))
        {
            return;
        }

        var asmName = declaringType.Assembly.GetName().Name ?? string.Empty;
        if (declaringType.Assembly == typeof(ExpressionInterpreter).Assembly ||
            asmName.StartsWith("EricksonLopez.Specification", StringComparison.Ordinal))
        {
            return;
        }

        if (declaringType.Assembly == typeof(object).Assembly ||
            asmName.StartsWith("System.", StringComparison.Ordinal) ||
            asmName.StartsWith("Microsoft.", StringComparison.Ordinal) ||
            asmName.Equals("System", StringComparison.Ordinal) ||
            asmName.Equals("mscorlib", StringComparison.Ordinal) ||
            asmName.Equals("netstandard", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Method '{memberName}' on type '{declaringType.FullName}' is not permitted in interpreted specification evaluation for security reasons.");
        }
    }

    private static int CompareValues(object? left, object? right)
    {
        if (left is IComparable comparable)
        {
            if (right is not null && right.GetType() != left.GetType())
            {
                try
                {
                    right = Convert.ChangeType(right, left.GetType(), CultureInfo.InvariantCulture);
                }
                catch (InvalidCastException)
                {
                    // Fall back to direct comparison
                }
                catch (FormatException)
                {
                    // Fall back to direct comparison
                }
                catch (OverflowException)
                {
                    // Fall back to direct comparison
                }
            }

            return comparable.CompareTo(right);
        }

        throw new NotSupportedException(
            $"Cannot compare values of type '{left?.GetType().Name ?? "null"}'. " +
            "Type must implement IComparable.");
    }
}
