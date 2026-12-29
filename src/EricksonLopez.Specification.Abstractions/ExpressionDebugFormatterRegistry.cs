// Copyright © Erickson Lopez. MIT License.
using System;
using System.Linq.Expressions;
using System.Threading;

namespace EricksonLopez.Specification;

/// <summary>
/// Provides a thread-safe registry for expression debug formatting across architectural layers.
/// </summary>
public static class ExpressionDebugFormatterRegistry
{
    private static readonly Func<Expression, string> DefaultFormatter = static expr => expr.ToString();
    private static Func<Expression, string> _formatter = DefaultFormatter;

    /// <summary>
    /// Gets or sets the debug formatter delegate.
    /// </summary>
    /// <value>
    /// The active expression formatter delegate. Assigning <see langword="null"/> restores the default <see cref="object.ToString"/> formatter.
    /// </value>
    public static Func<Expression, string> Formatter
    {
        get => Volatile.Read(ref _formatter);
        set => Volatile.Write(ref _formatter, value ?? DefaultFormatter);
    }

    /// <summary>
    /// Formats an expression using the registered formatter.
    /// </summary>
    /// <param name="expression">The expression to format.</param>
    /// <returns>A formatted string representation of the expression.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>.</exception>
    public static string Format(Expression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return Volatile.Read(ref _formatter)(expression);
    }
}
