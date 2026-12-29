// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace EricksonLopez.Specification;

/// <summary>
/// Defines a specification that can be converted to an expression tree for query providers.
/// </summary>
/// <typeparam name="T">The entity type evaluated by this specification.</typeparam>
public interface IExpressionSpecification<
    [DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicProperties |
        DynamicallyAccessedMemberTypes.PublicFields)] T> : ISpecification<T>
{
    /// <summary>
    /// Converts this specification to a LINQ expression tree.
    /// </summary>
    /// <returns>An expression tree representing the specification predicate.</returns>
    Expression<Func<T, bool>> ToExpression();

    /// <summary>
    /// Returns a human-readable string representation of this specification's expression.
    /// </summary>
    /// <returns>A string representation of the specification expression.</returns>
    /// <remarks>
    /// The default implementation delegates to <see cref="ExpressionDebugFormatterRegistry"/>.
    /// </remarks>
    string ToDebugString() => ExpressionDebugFormatterRegistry.Format(ToExpression());

    /// <summary>
    /// Compiles or retrieves the cached predicate delegate for this specification expression.
    /// </summary>
    /// <returns>A compiled predicate delegate.</returns>
    /// <remarks>
    /// <para>
    /// For reference types, the default implementation wraps the compiled delegate with a null-candidate guard
    /// that throws <see cref="ArgumentNullException"/> if invoked with <see langword="null"/>.
    /// </para>
    /// <para>
    /// This method requires dynamic code generation and is not compatible with Native AOT or trimmed deployments;
    /// prefer <see cref="ISpecification{T}.IsSatisfiedBy"/> or an interpreted evaluator in AOT environments.
    /// </para>
    /// </remarks>
    [RequiresDynamicCode("Compiles the specification expression to a delegate at runtime. Not compatible with Native AOT.")]
    [RequiresUnreferencedCode("Expression compilation may require types that are trimmed.")]
    Func<T, bool> ToCompiledPredicate()
    {
        var expression = ToExpression();
        if (typeof(T).IsValueType)
        {
            return expression.Compile();
        }

        var param = expression.Parameters[0];
        var ctor = typeof(ArgumentNullException).GetConstructor([typeof(string)])!;
        var nullCheck = Expression.IfThen(
            Expression.ReferenceEqual(param, Expression.Constant(null, typeof(T))),
            Expression.Throw(Expression.New(ctor, Expression.Constant("candidate"))));
        return Expression.Lambda<Func<T, bool>>(
            Expression.Block(typeof(bool), nullCheck, expression.Body),
            param).Compile();
    }
}

