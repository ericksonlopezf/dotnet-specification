// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace EricksonLopez.Specification;

/// <summary>
/// Calculates stable, immutable structural hashes for expression trees using lexical De Bruijn parameter coordinates.
/// </summary>
internal static class ExpressionHasher
{
    private const int NullValueSentinel = unchecked((int)0x9E3779B9);
    private const int NullNodeSentinel = unchecked((int)0x85EBCA6B);

    /// <summary>
    /// Calculates a structural hash for the specified expression.
    /// </summary>
    /// <param name="expression">The expression to hash.</param>
    /// <returns>A hash code representing the structural identity of the expression.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>.</exception>
    public static int ComputeHash(Expression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var visitor = new HashVisitor();
        visitor.Visit(expression);
        return visitor.Hash;
    }

    private sealed class HashVisitor : ExpressionVisitor
    {
        private const int MaxDepth = 512;
        private readonly List<ParameterExpression> _boundParameters = [];
        private int _depth;
        private HashCode _hash;

        internal int Hash => _hash.ToHashCode();

        public override Expression? Visit(Expression? node)
        {
            if (++_depth > MaxDepth)
            {
                throw new InvalidOperationException($"Expression tree exceeds maximum supported hashing depth of {MaxDepth}.");
            }

            try
            {
                if (node is null)
                {
                    _hash.Add(NullNodeSentinel);
                    return null;
                }

                _hash.Add((int)node.NodeType);
                _hash.Add(node.Type);

                return base.Visit(node);
            }
            finally
            {
                _depth--;
            }
        }

        protected override Expression VisitLambda<T>(Expression<T> node)
        {
            _hash.Add(node.Parameters.Count);
            int startCount = _boundParameters.Count;
            for (int i = 0; i < node.Parameters.Count; i++)
            {
                var p = node.Parameters[i];
                _hash.Add(p.Type);
                _hash.Add(p.IsByRef);
                _boundParameters.Add(p);
            }

            try
            {
                Visit(node.Body);
            }
            finally
            {
                _boundParameters.RemoveRange(startCount, node.Parameters.Count);
            }

            return node;
        }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            if (node.Value is null)
            {
                _hash.Add(NullValueSentinel);
            }
            else if (ClosureConstantExtractor.IsExtractableRootType(node.Value.GetType()))
            {
                HashClosure(node.Value, node.Value.GetType());
            }
            else
            {
                _hash.Add(node.Value);
            }

            return node;
        }

        [UnconditionalSuppressMessage("Trimming", "IL2070",
            Justification = "Compiler-generated display classes and Specification subclasses preserve captured state fields.")]
        private void HashClosure(object closure, Type type, HashSet<object>? visited = null)
        {
            visited ??= new HashSet<object>(ReferenceEqualityComparer.Instance);
            if (!visited.Add(closure))
            {
                return;
            }

            _hash.Add(type.FullName);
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

                _hash.Add(field.Name, StringComparer.Ordinal);
                var val = field.GetValue(closure);
                if (val is null)
                {
                    _hash.Add(NullValueSentinel);
                }
                else if (ClosureConstantExtractor.IsExtractableRootType(val.GetType()))
                {
                    HashClosure(val, val.GetType(), visited);
                }
                else
                {
                    _hash.Add(val);
                }
            }
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            _hash.Add(node.Member);
            return base.VisitMember(node);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            _hash.Add(node.Method);
            return base.VisitMethodCall(node);
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            _hash.Add(node.IsByRef);
            for (int i = _boundParameters.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_boundParameters[i], node))
                {
                    _hash.Add(i);
                    return node;
                }
            }

            _hash.Add(-1);
            _hash.Add(node.Name, StringComparer.Ordinal);
            return node;
        }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            _hash.Add(node.Method);
            _hash.Add(node.IsLifted);
            _hash.Add(node.IsLiftedToNull);
            return base.VisitBinary(node);
        }

        protected override Expression VisitUnary(UnaryExpression node)
        {
            _hash.Add(node.Method);
            _hash.Add(node.IsLifted);
            _hash.Add(node.IsLiftedToNull);
            return base.VisitUnary(node);
        }
    }
}
