// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;

namespace EricksonLopez.Specification;

/// <summary>
/// Provides a thread-safe bounded LRU (Least Recently Used) cache for compiled expression delegates,
/// keyed by expression structural AST equality.
/// </summary>
public static class ExpressionCompilationCache
{
    private const int DefaultCapacity = 512;
    private static int _capacity = DefaultCapacity;
    private static long s_accessSequence;

    private static readonly ConstructorInfo ArgumentNullExceptionCtor =
        typeof(ArgumentNullException).GetConstructor([typeof(string)])!;

    private static readonly Lock _evictionSync = new();
    private static readonly ConcurrentDictionary<Expression, CacheEntry> _cache =
        new(Environment.ProcessorCount * 2, DefaultCapacity, ExpressionEqualityComparer.Default);

    /// <summary>
    /// Gets or sets the maximum number of compiled delegates retained in the cache.
    /// </summary>
    /// <value>
    /// A positive integer specifying the cache capacity. The default value is <c>512</c>.
    /// </value>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than 1.</exception>
    public static int Capacity
    {
        get => Volatile.Read(ref _capacity);
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            Volatile.Write(ref _capacity, value);
            TrimExcess(value, batched: false);
        }
    }

    /// <summary>
    /// Retrieves a compiled delegate for the given predicate expression, compiling it only if not already cached.
    /// </summary>
    /// <typeparam name="T">The predicate input type.</typeparam>
    /// <param name="expression">The expression to compile.</param>
    /// <returns>A compiled delegate equivalent to the expression.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>.</exception>
    [RequiresDynamicCode("Compiles expression trees to IL delegates at runtime. Not compatible with Native AOT.")]
    [RequiresUnreferencedCode("Expression compilation may require types that are trimmed.")]
    public static Func<T, bool> GetOrCompile<T>(Expression<Func<T, bool>> expression)
    {
        ArgumentNullException.ThrowIfNull(expression);

        var extractedExpression = (Expression<Func<T, bool>>)ClosureConstantExtractor.Extract(expression);

        if (_cache.TryGetValue(extractedExpression, out var item))
        {
            item.RecordAccess();
            if (Diagnostics.SpecificationDiagnostics.ExpressionCacheHits.Enabled)
            {
                Diagnostics.SpecificationDiagnostics.ExpressionCacheHits.Add(1);
            }

            return (Func<T, bool>)item.Compiled;
        }

        if (Diagnostics.SpecificationDiagnostics.ExpressionCacheMisses.Enabled)
        {
            Diagnostics.SpecificationDiagnostics.ExpressionCacheMisses.Add(1);
        }

        var compiled = CompileWithNullGuard(extractedExpression);
        if (Diagnostics.SpecificationDiagnostics.SpecificationsCompiled.Enabled)
        {
            Diagnostics.SpecificationDiagnostics.SpecificationsCompiled.Add(1);
        }

        int cap = Volatile.Read(ref _capacity);
        if (_cache.Count >= cap)
        {
            TrimExcess(cap - 1, batched: true);
        }

        var newItem = new CacheEntry(compiled);
        var entry = _cache.GetOrAdd(extractedExpression, newItem);
        if (!ReferenceEquals(entry, newItem))
        {
            entry.RecordAccess();
        }

        return (Func<T, bool>)entry.Compiled;
    }

    [RequiresDynamicCode("Compiles expression trees to IL delegates at runtime. Not compatible with Native AOT.")]
    [RequiresUnreferencedCode("Expression compilation may require types that are trimmed.")]
    private static Func<T, bool> CompileWithNullGuard<T>(Expression<Func<T, bool>> expression)
    {
        if (typeof(T).IsValueType)
        {
            return expression.Compile();
        }

        var param = expression.Parameters[0];
        var nullCheck = Expression.IfThen(
            Expression.ReferenceEqual(param, Expression.Constant(null, typeof(T))),
            Expression.Throw(Expression.New(ArgumentNullExceptionCtor, Expression.Constant("candidate"))));
        var guardedBody = Expression.Block(typeof(bool), nullCheck, expression.Body);
        return Expression.Lambda<Func<T, bool>>(guardedBody, param).Compile();
    }

    private static void TrimExcess(int targetCapacity, bool batched = false)
    {
        if (_cache.Count <= targetCapacity)
        {
            return;
        }

        lock (_evictionSync)
        {
            if (_cache.Count <= targetCapacity)
            {
                return;
            }

            int excess = _cache.Count - targetCapacity;
            int batch = batched && targetCapacity >= 10 ? targetCapacity / 10 : 0;
            int toRemoveCount = Math.Min(_cache.Count, excess + batch);

            var oldestKeys = _cache.ToArray()
                .OrderBy(kvp => kvp.Value.LastAccessSequence)
                .Take(toRemoveCount)
                .Select(kvp => kvp.Key)
                .ToList();

            foreach (var key in oldestKeys)
            {
                _cache.TryRemove(key, out _);
            }
        }
    }

    /// <summary>
    /// Gets the number of compiled delegates currently in the cache.
    /// </summary>
    public static int CachedCount => _cache.Count;

    /// <summary>
    /// Clears the compilation cache and resets capacity to default. Use only in testing scenarios.
    /// </summary>
    internal static void Clear()
    {
        lock (_evictionSync)
        {
            _cache.Clear();
            _capacity = DefaultCapacity;
        }
    }

    private sealed class CacheEntry
    {
        public Delegate Compiled { get; }
        private long _lastAccessSequence;

        public long LastAccessSequence => Volatile.Read(ref _lastAccessSequence);

        public CacheEntry(Delegate compiled)
        {
            Compiled = compiled;
            _lastAccessSequence = Interlocked.Increment(ref s_accessSequence);
        }

        public void RecordAccess()
        {
            Volatile.Write(ref _lastAccessSequence, Interlocked.Increment(ref s_accessSequence));
        }
    }
}
