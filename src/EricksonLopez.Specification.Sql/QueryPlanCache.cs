// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq.Expressions;
using System.Threading;

namespace EricksonLopez.Specification.Sql;

/// <summary>
/// Provides a bounded <c>O(1)</c> LRU (Least Recently Used) cache for generated <see cref="QueryModel"/> plans,
/// keyed by SQL AST shape, parameter nullability, table name, and column name resolver.
/// </summary>
public static class QueryPlanCache
{
    private const int DefaultCapacity = 512;
    private static int _capacity = DefaultCapacity;

    private static readonly Lock _sync = new();
    private static readonly Dictionary<CacheKey, LinkedListNode<CacheEntry>> _map = new();
    private static readonly LinkedList<CacheEntry> _lruList = new();

    /// <summary>
    /// Gets or sets the maximum number of query plans retained in the cache.
    /// </summary>
    /// <value>
    /// A positive integer specifying the cache capacity. The default value is <c>512</c>.
    /// </value>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than 1.</exception>
    public static int Capacity
    {
        get
        {
            lock (_sync)
            {
                return _capacity;
            }
        }
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            lock (_sync)
            {
                _capacity = value;
                while (_map.Count > _capacity)
                {
                    var last = _lruList.Last!;
                    _lruList.RemoveLast();
                    _map.Remove(last.Value.Key);
                }
            }
        }
    }

    /// <summary>
    /// Gets the current number of query plans held in the cache.
    /// </summary>
    public static int Count
    {
        get
        {
            lock (_sync)
            {
                return _map.Count;
            }
        }
    }

    /// <summary>
    /// Attempts to retrieve a cached <see cref="QueryModel"/> for the specified criteria and table using <see cref="SnakeCaseColumnNameResolver.Default"/>.
    /// </summary>
    /// <param name="criteria">The predicate expression defining the query shape.</param>
    /// <param name="tableName">The target SQL table name.</param>
    /// <param name="plan">When this method returns <see langword="true"/>, contains the cached <see cref="QueryModel"/>; otherwise, <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if a matching plan was found in the cache; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="criteria"/> or <paramref name="tableName"/> is <see langword="null"/>.</exception>
    public static bool TryGetPlan(Expression criteria, string tableName, out QueryModel plan)
        => TryGetPlan(criteria, tableName, SnakeCaseColumnNameResolver.Default, out plan);

    /// <summary>
    /// Attempts to retrieve a cached <see cref="QueryModel"/> for the specified criteria, table, and column name resolver.
    /// </summary>
    /// <param name="criteria">The predicate expression defining the query shape.</param>
    /// <param name="tableName">The target SQL table name.</param>
    /// <param name="columnNameResolver">The column name resolver used when translating the query.</param>
    /// <param name="plan">When this method returns <see langword="true"/>, contains the cached <see cref="QueryModel"/>; otherwise, <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if a matching plan was found in the cache; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="criteria"/>, <paramref name="tableName"/>, or <paramref name="columnNameResolver"/> is <see langword="null"/>.</exception>
    public static bool TryGetPlan(Expression criteria, string tableName, IColumnNameResolver columnNameResolver, out QueryModel plan)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(tableName);
        ArgumentNullException.ThrowIfNull(columnNameResolver);

        var key = new CacheKey([criteria], tableName, columnNameResolver);
        return TryGetByKey(key, out plan);
    }

    internal static bool TryGetCriteriaPlan<T>(
        ImmutableArray<Expression<Func<T, bool>>> criteria,
        string tableName,
        IColumnNameResolver columnNameResolver,
        out QueryModel plan)
    {
        if (criteria.IsDefaultOrEmpty)
        {
            plan = null!;
            return false;
        }

        var exprs = new Expression[criteria.Length];
        for (int i = 0; i < criteria.Length; i++)
        {
            exprs[i] = criteria[i];
        }

        var key = new CacheKey(exprs, tableName, columnNameResolver);
        return TryGetByKey(key, out plan);
    }

    private static bool TryGetByKey(in CacheKey key, out QueryModel plan)
    {
        lock (_sync)
        {
            if (_map.TryGetValue(key, out var node))
            {
                if (node != _lruList.First)
                {
                    _lruList.Remove(node);
                    _lruList.AddFirst(node);
                }

                plan = node.Value.Plan;
                return true;
            }
        }

        plan = null!;
        return false;
    }

    /// <summary>
    /// Stores or updates a <see cref="QueryModel"/> in the LRU cache using <see cref="SnakeCaseColumnNameResolver.Default"/>.
    /// </summary>
    /// <param name="criteria">The predicate expression defining the query shape.</param>
    /// <param name="tableName">The target SQL table name.</param>
    /// <param name="plan">The <see cref="QueryModel"/> plan to cache.</param>
    /// <exception cref="ArgumentNullException"><paramref name="criteria"/>, <paramref name="tableName"/>, or <paramref name="plan"/> is <see langword="null"/>.</exception>
    public static void SetPlan(Expression criteria, string tableName, QueryModel plan)
        => SetPlan(criteria, tableName, SnakeCaseColumnNameResolver.Default, plan);

    /// <summary>
    /// Stores or updates a <see cref="QueryModel"/> in the LRU cache for the specified column name resolver.
    /// </summary>
    /// <param name="criteria">The predicate expression defining the query shape.</param>
    /// <param name="tableName">The target SQL table name.</param>
    /// <param name="columnNameResolver">The column name resolver associated with the plan.</param>
    /// <param name="plan">The <see cref="QueryModel"/> plan to cache.</param>
    /// <exception cref="ArgumentNullException"><paramref name="criteria"/>, <paramref name="tableName"/>, <paramref name="columnNameResolver"/>, or <paramref name="plan"/> is <see langword="null"/>.</exception>
    public static void SetPlan(Expression criteria, string tableName, IColumnNameResolver columnNameResolver, QueryModel plan)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(tableName);
        ArgumentNullException.ThrowIfNull(columnNameResolver);
        ArgumentNullException.ThrowIfNull(plan);

        var key = new CacheKey([criteria], tableName, columnNameResolver);
        SetByKey(key, plan);
    }

    internal static void SetCriteriaPlan<T>(
        ImmutableArray<Expression<Func<T, bool>>> criteria,
        string tableName,
        IColumnNameResolver columnNameResolver,
        QueryModel plan)
    {
        if (criteria.IsDefaultOrEmpty)
        {
            return;
        }

        var exprs = new Expression[criteria.Length];
        for (int i = 0; i < criteria.Length; i++)
        {
            exprs[i] = criteria[i];
        }

        var key = new CacheKey(exprs, tableName, columnNameResolver);
        SetByKey(key, plan);
    }

    private static void SetByKey(in CacheKey key, QueryModel plan)
    {
        lock (_sync)
        {
            if (_map.TryGetValue(key, out var existingNode))
            {
                existingNode.Value = new CacheEntry(key, plan);
                if (existingNode != _lruList.First)
                {
                    _lruList.Remove(existingNode);
                    _lruList.AddFirst(existingNode);
                }

                return;
            }

            if (_map.Count >= _capacity)
            {
                var oldest = _lruList.Last!;
                _lruList.RemoveLast();
                _map.Remove(oldest.Value.Key);
            }

            var entry = new CacheEntry(key, plan);
            var newNode = new LinkedListNode<CacheEntry>(entry);
            _lruList.AddFirst(newNode);
            _map[key] = newNode;
        }
    }

    /// <summary>
    /// Clears all entries from the query plan cache.
    /// </summary>
    public static void Clear()
    {
        lock (_sync)
        {
            _map.Clear();
            _lruList.Clear();
        }
    }

    private sealed record CacheEntry(CacheKey Key, QueryModel Plan);

    internal readonly struct CacheKey : IEquatable<CacheKey>
    {
        private readonly Expression[] _criteria;
        private readonly string _tableName;
        private readonly IColumnNameResolver _resolver;
        private readonly int _hashCode;

        public CacheKey(Expression criteria, string tableName, IColumnNameResolver? resolver = null)
            : this([criteria], tableName, resolver ?? SnakeCaseColumnNameResolver.Default)
        {
        }

        public CacheKey(Expression[] criteria, string tableName, IColumnNameResolver resolver)
        {
            _criteria = criteria;
            _tableName = tableName;
            _resolver = resolver;

            var hash = new HashCode();
            hash.Add(tableName, StringComparer.Ordinal);
            hash.Add(resolver);
            hash.Add(criteria.Length);
            for (int i = 0; i < criteria.Length; i++)
            {
                hash.Add(SqlShapeExpressionComparer.Default.GetHashCode(criteria[i]));
            }

            _hashCode = hash.ToHashCode();
        }

        public bool Equals(CacheKey other)
        {
            if (!string.Equals(_tableName, other._tableName, StringComparison.Ordinal) ||
                !Equals(_resolver, other._resolver) ||
                _criteria.Length != other._criteria.Length)
            {
                return false;
            }

            for (int i = 0; i < _criteria.Length; i++)
            {
                if (!SqlShapeExpressionComparer.Default.Equals(_criteria[i], other._criteria[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public override bool Equals(object? obj) => obj is CacheKey other && Equals(other);

        public override int GetHashCode() => _hashCode;
    }
}
