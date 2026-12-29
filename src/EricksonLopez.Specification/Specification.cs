// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Threading;

namespace EricksonLopez.Specification;

/// <summary>
/// Encapsulates a domain specification as an expression tree that can be evaluated in memory and translated by query providers.
/// </summary>
/// <typeparam name="T">The entity or value object type this specification evaluates.</typeparam>
/// <remarks>
/// Guarantees thread safety. The underlying expression tree is lazily built and cached upon first access.
/// </remarks>
[SuppressMessage("Naming", "CA1724:Type names should not match namespaces",
    Justification = "Specification<T> intentionally shares its name with the EricksonLopez.Specification namespace.")]
public abstract class Specification<
    [DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicProperties |
        DynamicallyAccessedMemberTypes.PublicFields)] T> : IExpressionSpecification<T>
{
    private readonly Lazy<Expression<Func<T, bool>>> _expression;
    private Func<T, bool>? _cachedPredicate;

    static Specification()
    {
        ExpressionDebugFormatterRegistry.Formatter = ExpressionDebugFormatter.Format;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Specification{T}"/> class.
    /// </summary>
    protected Specification()
    {
        _expression = new Lazy<Expression<Func<T, bool>>>(BuildExpression, isThreadSafe: true);
        if (Diagnostics.SpecificationDiagnostics.SpecificationsCreated.Enabled)
        {
            Diagnostics.SpecificationDiagnostics.SpecificationsCreated.Add(1);
        }
    }

    internal virtual int CompositionDepth => 0;

    internal int GetCompositionDepth() => CompositionDepth;

    /// <summary>
    /// Builds the expression tree that represents this specification business rule.
    /// </summary>
    /// <returns>An expression tree representing the predicate.</returns>
    protected abstract Expression<Func<T, bool>> BuildExpression();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Expression<Func<T, bool>> ToExpression() => _expression.Value;

    /// <summary>
    /// Determines whether the specified <paramref name="candidate"/> satisfies this specification.
    /// </summary>
    /// <param name="candidate">The candidate entity or value object to evaluate.</param>
    /// <returns><see langword="true"/> if the candidate satisfies the specification; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// In JIT runtimes (<c>RuntimeFeature.IsDynamicCodeCompiled == true</c>), evaluates via the cached compiled delegate.
    /// In Native AOT runtimes, transparently evaluates via <see cref="ExpressionInterpreter"/> without runtime IL generation.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="candidate"/> is <see langword="null"/> when <typeparamref name="T"/> is a reference type.</exception>
    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode",
        Justification = "Guarded by RuntimeFeature.IsDynamicCodeCompiled; Native AOT uses ExpressionInterpreter.")]
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "Guarded by RuntimeFeature.IsDynamicCodeCompiled and DynamicallyAccessedMembers on T.")]
    public bool IsSatisfiedBy(T candidate)
    {
        if (!typeof(T).IsValueType && candidate is null)
        {
            throw new ArgumentNullException(nameof(candidate));
        }

        if (Diagnostics.SpecificationDiagnostics.SpecificationsEvaluated.Enabled)
        {
            Diagnostics.SpecificationDiagnostics.SpecificationsEvaluated.Add(1);
        }

        if (!RuntimeFeature.IsDynamicCodeCompiled)
        {
            return ExpressionInterpreter.EvaluateCore(ToExpression(), candidate);
        }

        return ToCompiledPredicate()(candidate);
    }

    /// <inheritdoc/>
    public string ToDebugString() => ExpressionDebugFormatter.Format(ToExpression());

    /// <summary>
    /// Compiles or retrieves the cached delegate for this specification expression.
    /// </summary>
    /// <returns>A compiled predicate delegate.</returns>
    /// <remarks>
    /// Results are cached globally by expression structural equality. This method requires dynamic code generation
    /// and is not compatible with Native AOT or trimmed deployments; use <see cref="IsSatisfiedBy"/> in AOT environments.
    /// </remarks>
    [RequiresDynamicCode("Compiles the specification expression to a delegate at runtime. Not compatible with Native AOT.")]
    [RequiresUnreferencedCode("Expression compilation may require types that are trimmed.")]
    public Func<T, bool> ToCompiledPredicate()
    {
        var predicate = Volatile.Read(ref _cachedPredicate);
        if (predicate is not null)
        {
            return predicate;
        }

        predicate = ExpressionCompilationCache.GetOrCompile(ToExpression());
        Interlocked.CompareExchange(ref _cachedPredicate, predicate, null);
        return _cachedPredicate;
    }

    /// <summary>
    /// Composes this specification with another using logical AND.
    /// </summary>
    /// <param name="other">The specification to combine with.</param>
    /// <returns>A new composite specification.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    public Specification<T> And(Specification<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new CompositeSpecification<T>(this, other, CompositionKind.And);
    }

    ISpecification<T> ISpecification<T>.And(ISpecification<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other is Specification<T> spec)
        {
            return And(spec);
        }

        if (other is IExpressionSpecification<T> exprSpec)
        {
            return And(Spec.For(exprSpec.ToExpression()));
        }

        return new Internal.AndSpecification<T>(this, other);
    }

    /// <summary>
    /// Composes this specification with another using logical OR.
    /// </summary>
    /// <param name="other">The specification to combine with.</param>
    /// <returns>A new composite specification.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    public Specification<T> Or(Specification<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new CompositeSpecification<T>(this, other, CompositionKind.Or);
    }

    ISpecification<T> ISpecification<T>.Or(ISpecification<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other is Specification<T> spec)
        {
            return Or(spec);
        }

        if (other is IExpressionSpecification<T> exprSpec)
        {
            return Or(Spec.For(exprSpec.ToExpression()));
        }

        return new Internal.OrSpecification<T>(this, other);
    }

    /// <summary>
    /// Creates a new specification that represents the logical negation of this specification.
    /// </summary>
    /// <returns>A new specification that is satisfied when this specification is not.</returns>
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
        Justification = "Not is the canonical domain Specification negation operator.")]
    public virtual Specification<T> Not()
        => this is NegatedSpecification<T> negated
            ? negated.Inner
            : new NegatedSpecification<T>(this);

    ISpecification<T> ISpecification<T>.Not() => Not();

    /// <summary>
    /// Converts this specification to an equivalent <see cref="QuerySpec{T}"/>.
    /// </summary>
    /// <returns>A new query specification constrained by this specification predicate.</returns>
    public QuerySpec<T> ToQuerySpec()
        => QuerySpec<T>.Empty.Where(ToExpression());

    /// <summary>
    /// Applies this specification predicate to the specified query specification.
    /// </summary>
    /// <param name="querySpec">The query specification to apply this predicate to.</param>
    /// <returns>A new query specification containing the existing query settings and this predicate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="querySpec"/> is <see langword="null"/>.</exception>
    public QuerySpec<T> ToQuerySpec(QuerySpec<T> querySpec)
    {
        ArgumentNullException.ThrowIfNull(querySpec);
        return querySpec.Where(ToExpression());
    }

    /// <summary>
    /// Converts a <see cref="Specification{T}"/> to a <see cref="QuerySpec{T}"/>.
    /// </summary>
    /// <param name="specification">The specification to convert.</param>
    /// <returns>A new query specification constrained by the specification predicate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    public static implicit operator QuerySpec<T>(Specification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return specification.ToQuerySpec();
    }

    /// <summary>
    /// Combines two specifications using logical AND.
    /// </summary>
    /// <param name="left">The left-hand specification operand.</param>
    /// <param name="right">The right-hand specification operand.</param>
    /// <returns>A composite specification satisfied when both <paramref name="left"/> and <paramref name="right"/> are satisfied.</returns>
    /// <remarks>
    /// Caution: <c>&amp;</c> has higher operator precedence than <c>|</c> in C#. Always parenthesize mixed AND/OR specification expressions (e.g., <c>tenantSpec &amp; (specA | specB)</c>).
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="left"/> or <paramref name="right"/> is <see langword="null"/>.</exception>
    public static Specification<T> operator &(Specification<T> left, Specification<T> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return left.And(right);
    }

    /// <summary>
    /// Combines two specifications using logical AND as a named alternative to <see cref="operator &amp;"/>.
    /// </summary>
    /// <param name="left">The left-hand specification operand.</param>
    /// <param name="right">The right-hand specification operand.</param>
    /// <returns>A composite specification satisfied when both <paramref name="left"/> and <paramref name="right"/> are satisfied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="left"/> or <paramref name="right"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
        Justification = "Named operator alternate required by CA2225 alongside non-generic Specification.BitwiseAnd companion.")]
    public static Specification<T> BitwiseAnd(Specification<T> left, Specification<T> right) => left & right;

    /// <summary>
    /// Combines two specifications using logical OR.
    /// </summary>
    /// <param name="left">The left-hand specification operand.</param>
    /// <param name="right">The right-hand specification operand.</param>
    /// <returns>A composite specification satisfied when either <paramref name="left"/> or <paramref name="right"/> is satisfied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="left"/> or <paramref name="right"/> is <see langword="null"/>.</exception>
    public static Specification<T> operator |(Specification<T> left, Specification<T> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return left.Or(right);
    }

    /// <summary>
    /// Combines two specifications using logical OR as a named alternative to <see cref="operator |"/>.
    /// </summary>
    /// <param name="left">The left-hand specification operand.</param>
    /// <param name="right">The right-hand specification operand.</param>
    /// <returns>A composite specification satisfied when either <paramref name="left"/> or <paramref name="right"/> is satisfied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="left"/> or <paramref name="right"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
        Justification = "Named operator alternate required by CA2225 alongside non-generic Specification.BitwiseOr companion.")]
    public static Specification<T> BitwiseOr(Specification<T> left, Specification<T> right) => left | right;

    /// <summary>
    /// Negates the specified specification.
    /// </summary>
    /// <param name="specification">The specification to negate.</param>
    /// <returns>A specification satisfied when <paramref name="specification"/> is not satisfied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    public static Specification<T> operator !(Specification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return specification.Not();
    }

    /// <summary>
    /// Negates the specified specification as a named alternative to <see cref="operator !"/>.
    /// </summary>
    /// <param name="specification">The specification to negate.</param>
    /// <returns>A specification satisfied when <paramref name="specification"/> is not satisfied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
        Justification = "Named operator alternate required by CA2225 alongside non-generic Specification.LogicalNot companion.")]
    public static Specification<T> LogicalNot(Specification<T> specification) => !specification;

    /// <summary>
    /// Determines whether the specification evaluates to false for short-circuit composition in <c>&amp;&amp;</c> expressions.
    /// Do not use a <see cref="Specification{T}"/> directly as an <c>if</c> or loop condition; call <see cref="IsSatisfiedBy"/> instead.
    /// </summary>
    /// <param name="specification">The specification instance evaluated by the C# short-circuit operator protocol.</param>
    /// <returns>Always returns <see langword="false"/> to ensure both operands of <c>&amp;&amp;</c> are evaluated for expression composition.</returns>
    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates",
        Justification = "Short-circuit operator pair (true/false) is an internal C# language idiom for && and || composition.")]
    public static bool operator false(Specification<T> specification) => false;

    /// <summary>
    /// Determines whether the specification evaluates to true for short-circuit composition in <c>||</c> expressions.
    /// Do not use a <see cref="Specification{T}"/> directly as an <c>if</c> or loop condition; call <see cref="IsSatisfiedBy"/> instead.
    /// </summary>
    /// <param name="specification">The specification instance evaluated by the C# short-circuit operator protocol.</param>
    /// <returns>Always returns <see langword="false"/> to ensure both operands of <c>||</c> are evaluated for expression composition.</returns>
    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates",
        Justification = "Short-circuit operator pair (true/false) is an internal C# language idiom for && and || composition.")]
    public static bool operator true(Specification<T> specification) => false;
}
