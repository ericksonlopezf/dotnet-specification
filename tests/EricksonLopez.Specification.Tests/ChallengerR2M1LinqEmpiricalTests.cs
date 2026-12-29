// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Specification.Linq;
using Xunit;

namespace EricksonLopez.Specification.Tests;

/// <summary>
/// Empirical Challenger R2-M1-2 verification suite for <see cref="QuerySpecLinqExtensions"/>:
/// - 100,000 item in-memory filtering allocation (&lt;= 136 B).
/// - Exact delegate instance reuse across repeated calls and operators (ReferenceEquals).
/// - Memory safety: WeakReference collection of captured closures and specifications.
/// </summary>
public sealed class ChallengerR2M1LinqEmpiricalTests
{
    public sealed class Item
    {
        public int Id { get; set; }
        public bool IsActive { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    [Fact]
    [RequiresDynamicCode("Requires dynamic compilation for expression evaluation.")]
    public void Challenge_100kItemFiltering_Allocates136BytesOrLess()
    {
        // Setup 100,000 items
        const int totalItems = 100_000;
        var items = new List<Item>(totalItems);
        for (int i = 0; i < totalItems; i++)
        {
            items.Add(new Item { Id = i, IsActive = i % 2 == 0, Name = $"Item_{i}" });
        }

        var spec = Spec.For<Item>(x => x.IsActive);

        // 1. Warm-up to ensure JIT, static constructors, and caches are primed
        var warmupQuery = items.Where(spec);
        int warmupCount = 0;
        foreach (var item in warmupQuery)
        {
            warmupCount++;
        }
        warmupCount.Should().Be(50_000);

        // Force GC to isolate thread allocation measurement
        GC.Collect(2, GCCollectionMode.Forced, blocking: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true);

        // 2. Measure live allocations for 100k item filtering
        long startAlloc = GC.GetAllocatedBytesForCurrentThread();

        var query = items.Where(spec);
        int matchCount = 0;
        foreach (var item in query)
        {
            matchCount++;
        }

        long endAlloc = GC.GetAllocatedBytesForCurrentThread();
        long allocatedBytes = endAlloc - startAlloc;

        matchCount.Should().Be(50_000);

        // Empirical assertion: 100,000 item iteration MUST NOT exceed 136 bytes
        // (Only the single WhereListIterator object is allocated; zero allocations during iteration).
        allocatedBytes.Should().BeLessThanOrEqualTo(136,
            $"100k item in-memory filtering must allocate <= 136 B (actual: {allocatedBytes} B).");
    }

    [Fact]
    [RequiresDynamicCode("Requires dynamic compilation for expression evaluation.")]
    public void Challenge_DelegateReuse_AllQueryOperators_ReuseExactSameDelegateInstance()
    {
        var items = new List<Item>
        {
            new() { Id = 1, IsActive = true, Name = "Item1" },
            new() { Id = 2, IsActive = false, Name = "Item2" },
            new() { Id = 3, IsActive = true, Name = "Item3" }
        };

        var spec = Spec.For<Item>(x => x.IsActive);

        // Extract compiled delegate via reflection from QuerySpecLinqExtensions.GetPredicate
        var getPredicateMethod = typeof(QuerySpecLinqExtensions)
            .GetMethod("GetPredicate", BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(typeof(Item));

        var delegate1 = (Func<Item, bool>)getPredicateMethod.Invoke(null, [spec])!;
        var delegate2 = (Func<Item, bool>)getPredicateMethod.Invoke(null, [spec])!;

        // 1. Assert identical delegate reference across direct calls
        object.ReferenceEquals(delegate1, delegate2).Should().BeTrue(
            "GetPredicate must return the exact same cached delegate instance.");

        // 2. Assert identical delegate reference to Specification<T>.ToCompiledPredicate()
        var specDelegate = spec.ToCompiledPredicate();
        object.ReferenceEquals(delegate1, specDelegate).Should().BeTrue(
            "QuerySpecLinqExtensions must share the cached delegate from Specification<T>.");

        // 3. Assert operations (Where, Any, Count, All, FirstOrDefault) execute successfully
        items.Where(spec).Count().Should().Be(2);
        items.Any(spec).Should().BeTrue();
        items.Count(spec).Should().Be(2);
        items.All(spec).Should().BeFalse();
        items.FirstOrDefault(spec)!.Id.Should().Be(1);

        // 4. Verify delegate stored in _compiledPredicateCache is the exact same instance
        var cacheField = typeof(QuerySpecLinqExtensions)
            .GetField("_compiledPredicateCache", BindingFlags.NonPublic | BindingFlags.Static)!;
        var cache = (ConditionalWeakTable<object, Delegate>)cacheField.GetValue(null)!;

        bool found = cache.TryGetValue(spec, out var cachedInTable);
        found.Should().BeTrue();
        object.ReferenceEquals(cachedInTable, delegate1).Should().BeTrue(
            "ConditionalWeakTable must store and serve the exact same delegate instance.");
    }

    [Fact]
    [RequiresDynamicCode("Requires dynamic compilation for expression evaluation.")]
    public void Challenge_CapturedClosureSpecification_IsCollectedByGC_WithoutStaticPinning()
    {
        var items = new List<Item>
        {
            new() { Id = 10, IsActive = true, Name = "Target" },
            new() { Id = 20, IsActive = false, Name = "Other" }
        };

        WeakReference specRef;
        WeakReference closureTargetRef;

        RunQueryWithClosureScope(items, out specRef, out closureTargetRef);

        // Force full GC compaction cycles
        for (int i = 0; i < 4; i++)
        {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        }

        // Empirical assertion: Neither the Specification nor the captured closure target
        // may remain alive in memory due to _compiledPredicateCache
        specRef.IsAlive.Should().BeFalse(
            "Specification instance must be collected when out of scope.");
        closureTargetRef.IsAlive.Should().BeFalse(
            "Captured closure object must not be pinned in static memory by _compiledPredicateCache.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunQueryWithClosureScope(
        List<Item> items,
        out WeakReference specRef,
        out WeakReference closureTargetRef)
    {
        var targetItem = new Item { Id = 10, IsActive = true, Name = "Target" };
        closureTargetRef = new WeakReference(targetItem);

        // Specification captures targetItem.Id from outer lexical scope
        var spec = Spec.For<Item>(x => x.Id == targetItem.Id);
        specRef = new WeakReference(spec);

        // Execute LINQ extensions
        var filtered = items.Where(spec).ToList();
        filtered.Should().ContainSingle();
        filtered[0].Id.Should().Be(10);

        _ = items.Any(spec);
        _ = items.Count(spec);
    }

    [Fact]
    public async Task Challenge_ConcurrentAccess_ThreadSafetyAndDelegateConsistency()
    {
        var items = new List<Item>
        {
            new() { Id = 1, IsActive = true },
            new() { Id = 2, IsActive = false }
        };

        var spec = Spec.For<Item>(x => x.IsActive);

        // 50 concurrent tasks querying the exact same specification
        var tasks = Enumerable.Range(0, 50).Select(_ => Task.Run(() =>
        {
            for (int i = 0; i < 200; i++)
            {
                var count = items.Where(spec).Count();
                count.Should().Be(1);
                items.Any(spec).Should().BeTrue();
                items.Count(spec).Should().Be(1);
            }
        }));

        await Task.WhenAll(tasks);
    }

    [Fact]
    [RequiresDynamicCode("Compiles expressions.")]
    public async Task Challenge_ConcurrentDistinctSpecifications_MustNotThrowDepthExceededException()
    {
        var items = new List<Item>
        {
            new() { Id = 1, IsActive = true },
            new() { Id = 2, IsActive = false }
        };

        var exceptions = new System.Collections.Concurrent.ConcurrentBag<Exception>();

        // 30 concurrent tasks compiling distinct specifications simultaneously
        var tasks = Enumerable.Range(0, 30).Select(taskId => Task.Run(() =>
        {
            for (int i = 0; i < 50; i++)
            {
                try
                {
                    int targetId = taskId * 1000 + i;
                    var spec = Spec.For<Item>(x => x.Id == targetId && x.IsActive);
                    _ = items.Where(spec).Count();
                }
                catch (Exception ex)
                {
                    exceptions.Add(ex);
                }
            }
        }));

        await Task.WhenAll(tasks);

        exceptions.Should().BeEmpty(
            $"Concurrent distinct specifications must not fail or corrupt extraction depth. Encountered {exceptions.Count} exceptions. First: {exceptions.FirstOrDefault()?.Message}");
    }

    private sealed class CustomExpressionSpec<T> : IExpressionSpecification<T>
    {
        private readonly Expression<Func<T, bool>> _expression;

        public CustomExpressionSpec(Expression<Func<T, bool>> expression)
        {
            _expression = expression;
        }

        public Expression<Func<T, bool>> ToExpression() => _expression;
        public bool IsSatisfiedBy(T entity) => ToExpression().Compile()(entity);
    }

    [Fact]
    [RequiresDynamicCode("Requires dynamic compilation for expression evaluation.")]
    public void Challenge_CustomExpressionSpecification_CachesCompiledDelegateAcrossCalls()
    {
        var items = new List<Item>
        {
            new() { Id = 100, IsActive = true },
            new() { Id = 200, IsActive = false }
        };

        var customSpec = new CustomExpressionSpec<Item>(x => x.Id > 150);

        var getPredicateMethod = typeof(QuerySpecLinqExtensions)
            .GetMethod("GetPredicate", BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(typeof(Item));

        var d1 = (Func<Item, bool>)getPredicateMethod.Invoke(null, [customSpec])!;
        var d2 = (Func<Item, bool>)getPredicateMethod.Invoke(null, [customSpec])!;

        object.ReferenceEquals(d1, d2).Should().BeTrue(
            "Custom IExpressionSpecification must also have its compiled delegate cached in ConditionalWeakTable.");

        items.Where(customSpec).Count().Should().Be(1);
    }
}
