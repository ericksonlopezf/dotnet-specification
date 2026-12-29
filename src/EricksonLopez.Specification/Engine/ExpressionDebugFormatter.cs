// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;

namespace EricksonLopez.Specification;

/// <summary>
/// Provides human-readable string formatting for predicate expression trees with bounded recursion depth.
/// </summary>
internal sealed class ExpressionDebugFormatter : ExpressionVisitor
{
    private const int MaxDepth = 512;

    /// <summary>Gets the singleton instance of the formatter.</summary>
    public static readonly ExpressionDebugFormatter Default = new();

    static ExpressionDebugFormatter()
    {
        ExpressionDebugFormatterRegistry.Formatter = Format;
    }

    private ExpressionDebugFormatter() { }

    /// <summary>
    /// Formats the specified expression tree as a human-readable string.
    /// </summary>
    /// <param name="expression">The expression tree to format.</param>
    /// <returns>A formatted string representation of the expression.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="expression"/> exceeds maximum formatting depth.</exception>
    public static string Format(Expression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var builder = new FormatVisitor();
        var body = expression is LambdaExpression lambda ? lambda.Body : expression;
        builder.Visit(body);
        return builder.ToString();
    }

    /// <summary>
    /// Formats the specified expression tree as a human-readable string.
    /// </summary>
    public static string Format<T>(Expression<Func<T, bool>> expression) => Format((Expression)expression);

    private sealed class FormatVisitor : ExpressionVisitor
    {
        private readonly StringBuilder _sb = new();
        private int _depth;

        public override string ToString() => _sb.ToString();

        public override Expression? Visit(Expression? node)
        {
            if (node is null)
            {
                return null;
            }

            if (_depth >= MaxDepth)
            {
                throw new InvalidOperationException($"Expression tree exceeds maximum supported formatting depth of {MaxDepth}.");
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

        protected override Expression VisitBinary(BinaryExpression node)
        {
            if (node.NodeType == ExpressionType.AndAlso)
            {
                _sb.Append('(');
                Visit(node.Left);
                _sb.Append(") AND (");
                Visit(node.Right);
                _sb.Append(')');
                return node;
            }

            if (node.NodeType == ExpressionType.OrElse)
            {
                _sb.Append('(');
                Visit(node.Left);
                _sb.Append(") OR (");
                Visit(node.Right);
                _sb.Append(')');
                return node;
            }

            if (node.NodeType == ExpressionType.Coalesce)
            {
                _sb.Append('(');
                Visit(node.Left);
                _sb.Append(" ?? ");
                Visit(node.Right);
                _sb.Append(')');
                return node;
            }

            Visit(node.Left);
            _sb.Append(' ');
            _sb.Append(FormatOperator(node.NodeType));
            _sb.Append(' ');
            Visit(node.Right);
            return node;
        }

        protected override Expression VisitUnary(UnaryExpression node)
        {
            if (node.NodeType == ExpressionType.Not)
            {
                _sb.Append("NOT(");
                Visit(node.Operand);
                _sb.Append(')');
                return node;
            }

            Visit(node.Operand);
            return node;
        }

        [SuppressMessage("Design", "CA1031:DoNotCatchGeneralExceptionTypes",
            Justification = "Debug formatter falls back to member name if reflection fails.")]
        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression is ParameterExpression)
            {
                _sb.Append(node.Member.Name);
                return node;
            }

            if (node.Expression is ConstantExpression constExpr && constExpr.Value is not null)
            {
                try
                {
                    var val = node.Member is FieldInfo fi
                        ? fi.GetValue(constExpr.Value)
                        : ((PropertyInfo)node.Member).GetValue(constExpr.Value);
                    FormatValue(val);
                    return node;
                }
                catch
                {
                    _sb.Append(node.Member.Name);
                    return node;
                }
            }

            _sb.Append(node.Member.Name);
            return node;
        }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            FormatValue(node.Value);
            return node;
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Object?.Type == typeof(string))
            {
                Visit(node.Object);
                _sb.Append(' ');
                _sb.Append(node.Method.Name switch
                {
                    nameof(string.Contains) => "CONTAINS",
                    nameof(string.StartsWith) => "STARTS_WITH",
                    nameof(string.EndsWith) => "ENDS_WITH",
                    _ => node.Method.Name
                });
                _sb.Append('(');
                if (node.Arguments.Count > 0)
                {
                    Visit(node.Arguments[0]);
                }

                _sb.Append(')');
                return node;
            }

            if (node.Method.Name == "Contains")
            {
                var columnExpr = (node.Object is null && node.Arguments.Count == 2)
                    ? node.Arguments[1]
                    : (node.Object is not null && node.Arguments.Count == 1)
                        ? node.Arguments[0]
                        : null;

                if (columnExpr is not null)
                {
                    Visit(columnExpr);
                    _sb.Append(" IN (...)");
                    return node;
                }
            }

            if (node.Method.Name == "Between")
            {
                if (node.Object is not null && node.Arguments.Count == 2)
                {
                    Visit(node.Object);
                    _sb.Append(" BETWEEN (");
                    Visit(node.Arguments[0]);
                    _sb.Append(", ");
                    Visit(node.Arguments[1]);
                    _sb.Append(')');
                    return node;
                }

                if (node.Object is null && node.Arguments.Count == 3)
                {
                    Visit(node.Arguments[0]);
                    _sb.Append(" BETWEEN (");
                    Visit(node.Arguments[1]);
                    _sb.Append(", ");
                    Visit(node.Arguments[2]);
                    _sb.Append(')');
                    return node;
                }
            }

            _sb.Append(node.Method.Name);
            _sb.Append('(');
            for (var i = 0; i < node.Arguments.Count; i++)
            {
                if (i > 0)
                {
                    _sb.Append(", ");
                }

                Visit(node.Arguments[i]);
            }

            _sb.Append(')');
            return node;
        }

        protected override Expression VisitConditional(ConditionalExpression node)
        {
            _sb.Append('(');
            Visit(node.Test);
            _sb.Append(" ? ");
            Visit(node.IfTrue);
            _sb.Append(" : ");
            Visit(node.IfFalse);
            _sb.Append(')');
            return node;
        }

        protected override Expression VisitTypeBinary(TypeBinaryExpression node)
        {
            Visit(node.Expression);
            _sb.Append(" IS ");
            _sb.Append(node.TypeOperand.Name);
            return node;
        }

        private void FormatValue(object? value)
        {
            _sb.Append(value switch
            {
                null => "null",
                string s => $"\"{s}\"",
                bool b => b ? "true" : "false",
                _ => value.ToString() ?? "null"
            });
        }

        private static string FormatOperator(ExpressionType type) => type switch
        {
            ExpressionType.Equal => "==",
            ExpressionType.NotEqual => "!=",
            ExpressionType.GreaterThan => ">",
            ExpressionType.GreaterThanOrEqual => ">=",
            ExpressionType.LessThan => "<",
            ExpressionType.LessThanOrEqual => "<=",
            _ => type.ToString()
        };
    }
}
