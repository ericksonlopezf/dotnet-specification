// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using AwesomeAssertions;
using Xunit;

namespace EricksonLopez.Specification.Tests;

[Collection("ExpressionCompilationCacheCollection")]
public sealed class ChallengerR2M1EmpiricalStressTests : IDisposable
{
    public sealed class Item
    {
        public int Id { get; set; }
        public int Price { get; set; }
        public string? Name { get; set; }
    }

    public ChallengerR2M1EmpiricalStressTests()
    {
        ExpressionCompilationCache.Clear();
    }

    public void Dispose()
    {
        ExpressionCompilationCache.Clear();
    }

    /// <summary>
    /// EMPIRICAL TEST 1: Verifies that exceeding MaxDepth never leaks depth state across invocations
    /// because ClosureConstantExtractor uses isolated per-call state.
    /// </summary>
    [Fact]
    public void DepthLeak_WhenExceedingMaxDepthMultipleTimes_NeverPoisonsExtractor()
    {
        // Construct an expression tree of depth 515
        Expression deepExpr = Expression.Constant(1);
        for (int i = 0; i < 515; i++)
        {
            deepExpr = Expression.Negate(deepExpr);
        }

        // Call 1: Throws InvalidOperationException as expected
        Action firstCall = () => ClosureConstantExtractor.Extract(deepExpr);
        firstCall.Should().Throw<InvalidOperationException>()
            .WithMessage("*maximum supported extraction depth*");

        // Trigger depth overflow 520 times
        for (int i = 0; i < 520; i++)
        {
            try
            {
                ClosureConstantExtractor.Extract(deepExpr);
            }
            catch (InvalidOperationException)
            {
                // Expected per-call overflow exception
            }
        }

        // Now attempt to extract a completely trivial, shallow expression (depth 2)
        Expression<Func<Item, bool>> trivialExpr = x => x.Price > 10;

        Action act = () => ClosureConstantExtractor.Extract(trivialExpr);
        act.Should().NotThrow<InvalidOperationException>(
            "A shallow expression must never throw extraction depth exceeded after prior deep expressions!");
    }

    /// <summary>
    /// EMPIRICAL TEST 2: Demonstrates that ClosureConstantExtractor.Instance is not thread-safe.
    /// Concurrent execution of Extract by multiple threads shares the mutable instance field `_depth`,
    /// leading to false "exceeds maximum supported extraction depth" exceptions on shallow expressions.
    /// </summary>
    [Fact]
    [RequiresDynamicCode("Compiles expressions.")]
    public void Concurrency_ParallelExtract_SharesDepthField_ThrowsFalseMaxDepthExceeded()
    {
        ExpressionCompilationCache.Clear();

        const int threadCount = 60;
        const int iterationsPerThread = 200;

        // Pre-create expression trees of depth ~20 so threads spend 100% of their time inside Extract
        var param = Expression.Parameter(typeof(Item), "x");
        var priceProp = Expression.Property(param, nameof(Item.Price));
        Expression body = Expression.GreaterThan(priceProp, Expression.Constant(0));
        for (int d = 1; d <= 20; d++)
        {
            body = Expression.AndAlso(body, Expression.GreaterThan(priceProp, Expression.Constant(d)));
        }
        var precreatedLambda = Expression.Lambda<Func<Item, bool>>(body, param);

        var exceptions = new ConcurrentBag<Exception>();
        using var barrier = new Barrier(threadCount);

        var threads = new Thread[threadCount];
        for (int t = 0; t < threadCount; t++)
        {
            threads[t] = new Thread(() =>
            {
                barrier.SignalAndWait();
                for (int i = 0; i < iterationsPerThread; i++)
                {
                    try
                    {
                        ClosureConstantExtractor.Extract(precreatedLambda);
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                }
            });
            threads[t].Start();
        }

        for (int t = 0; t < threadCount; t++)
        {
            threads[t].Join();
        }

        exceptions.Should().BeEmpty(
            $"Concurrent calls to Extract must be thread-safe. Encountered {exceptions.Count} exceptions. First: {exceptions.FirstOrDefault()?.Message}");
    }

    /// <summary>
    /// EMPIRICAL TEST 3: Empirical verification of closure non-retention with unreferenced sibling
    /// and scoped large buffers.
    /// </summary>
    [Fact]
    [RequiresDynamicCode("Compiles expressions.")]
    public void ClosureNonRetention_WithLargeSibling_DetachesBothDisplayClassAndSibling()
    {
        ExpressionCompilationCache.Clear();

        WeakReference closureRef;
        WeakReference siblingBufferRef;

        RunDetachmentScope(out closureRef, out siblingBufferRef);

        for (int i = 0; i < 3; i++)
        {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, blocking: true);
        }

        closureRef.IsAlive.Should().BeFalse("Closure display class must be collected.");
        siblingBufferRef.IsAlive.Should().BeFalse("Captured sibling buffer must be collected.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunDetachmentScope(out WeakReference closureRef, out WeakReference siblingBufferRef)
    {
        byte[] largeBuffer = new byte[2 * 1024 * 1024]; // 2 MB
        int filterPrice = 250;

        Action dummy = () => { _ = largeBuffer.Length; };
        var spec = Spec.For<Item>(x => x.Price > filterPrice);

        var memberExpr = (MemberExpression)((BinaryExpression)spec.ToExpression().Body).Right;
        closureRef = new WeakReference(((ConstantExpression)memberExpr.Expression!).Value!);
        siblingBufferRef = new WeakReference(largeBuffer);

        var predicate = spec.ToCompiledPredicate();
        predicate(new Item { Price = 300 }).Should().BeTrue();
    }

    /// <summary>
    /// EMPIRICAL TEST 4: Stress test cache capacity and LRU eviction under concurrent load.
    /// </summary>
    [Fact]
    [RequiresDynamicCode("Compiles expressions.")]
    public void CacheCapacity_UnderHighConcurrentLoad_EvictsAndBoundsCorrectly()
    {
        ExpressionCompilationCache.Clear();
        ExpressionCompilationCache.Capacity = 50;

        var exceptions = new ConcurrentBag<Exception>();

        var threads = new Thread[10];
        for (int t = 0; t < 10; t++)
        {
            int threadId = t;
            threads[t] = new Thread(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    try
                    {
                        int threshold = threadId * 100 + i;
                        Expression<Func<Item, bool>> expr = x => x.Price > threshold;
                        var fn = ExpressionCompilationCache.GetOrCompile(expr);
                        if (!fn(new Item { Price = threshold + 1 }))
                        {
                            exceptions.Add(new InvalidOperationException("Predicate failed"));
                        }
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                }
            });
            threads[t].Start();
        }

        for (int t = 0; t < 10; t++)
        {
            threads[t].Join();
        }

        exceptions.Should().BeEmpty();
        ExpressionCompilationCache.CachedCount.Should().BeLessThanOrEqualTo(100,
            "Cache must trim excess entries close to capacity.");
    }
}
