// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Xunit;

namespace EricksonLopez.Specification.Tests;

[Collection("ExpressionCompilationCacheCollection")]
public sealed class ClosureConstantExtractorTests : IDisposable
{
    public sealed class TestItem
    {
        public int Id { get; set; }
        public int Price { get; set; }
        public string? Category { get; set; }
    }

    public sealed class FilterConfig
    {
        public int MinPrice { get; set; }
    }

    public ClosureConstantExtractorTests()
    {
        ExpressionCompilationCache.Clear();
    }

    public void Dispose()
    {
        ExpressionCompilationCache.Clear();
    }

    [Fact]
    public void Extract_WithNullExpression_ReturnsNull()
    {
        ClosureConstantExtractor.Extract(null).Should().BeNull();
    }

    [Fact]
    public void Extract_WithoutClosures_ReturnsSameInstance()
    {
        Expression<Func<TestItem, bool>> expr = x => x.Price > 50;
        var rewritten = ClosureConstantExtractor.Extract(expr);
        ReferenceEquals(rewritten, expr).Should().BeTrue("Expressions without closures should not be re-allocated");
    }

    [Fact]
    public void Extract_WithSimpleClosure_ReplacesWithConstantExpression()
    {
        int threshold = 42;
        Expression<Func<TestItem, bool>> expr = x => x.Price > threshold;

        var rewritten = (Expression<Func<TestItem, bool>>)ClosureConstantExtractor.Extract(expr)!;
        var body = (BinaryExpression)rewritten.Body;

        body.Right.Should().BeAssignableTo<ConstantExpression>();
        ((ConstantExpression)body.Right).Value.Should().Be(42);
        ((ConstantExpression)body.Right).Type.Should().Be(typeof(int));
    }

    [Fact]
    public void Extract_WithNestedNavigation_ExtractsLeafValue()
    {
        var config = new FilterConfig { MinPrice = 99 };
        Expression<Func<TestItem, bool>> expr = x => x.Price >= config.MinPrice;

        var rewritten = (Expression<Func<TestItem, bool>>)ClosureConstantExtractor.Extract(expr)!;
        var body = (BinaryExpression)rewritten.Body;

        body.Right.Should().BeAssignableTo<ConstantExpression>();
        ((ConstantExpression)body.Right).Value.Should().Be(99);
    }

    [Fact]
    public void Extract_WithNullCapturedValue_ReplacesWithNullConstant()
    {
        string? category = null;
        Expression<Func<TestItem, bool>> expr = x => x.Category == category;

        var rewritten = (Expression<Func<TestItem, bool>>)ClosureConstantExtractor.Extract(expr)!;
        var body = (BinaryExpression)rewritten.Body;

        body.Right.Should().BeAssignableTo<ConstantExpression>();
        ((ConstantExpression)body.Right).Value.Should().BeNull();
        ((ConstantExpression)body.Right).Type.Should().Be(typeof(string));
    }

    [Fact]
    public void Extract_ExceedingMaxDepth_ThrowsInvalidOperationException()
    {
        Expression current = Expression.Constant(1);
        for (int i = 0; i < 515; i++)
        {
            current = Expression.Negate(current);
        }

        Action act = () => ClosureConstantExtractor.Extract(current);
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*maximum supported extraction depth*");
    }

    [Fact]
    [RequiresDynamicCode("ToCompiledPredicate compiles expressions.")]
    public void GetOrCompile_WithClosure_DetachesDisplayClassFromMemory()
    {
        WeakReference closureRef;
        WeakReference bufferRef;

        RunScope(out closureRef, out bufferRef);

        for (int i = 0; i < 3; i++)
        {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, blocking: true);
        }

        closureRef.IsAlive.Should().BeFalse("DisplayClass instance must be garbage collected.");
        bufferRef.IsAlive.Should().BeFalse("Captured buffer must be garbage collected.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunScope(out WeakReference closureRef, out WeakReference bufferRef)
    {
        byte[] buffer = new byte[64 * 1024];
        int threshold = 15;

        Action dummy = () => { _ = buffer.Length; };
        var spec = Spec.For<TestItem>(x => x.Price > threshold);

        var memberExpr = (MemberExpression)((BinaryExpression)spec.ToExpression().Body).Right;
        closureRef = new WeakReference(((ConstantExpression)memberExpr.Expression!).Value!);
        bufferRef = new WeakReference(buffer);

        var predicate = spec.ToCompiledPredicate();
        predicate(new TestItem { Price = 20 }).Should().BeTrue();
    }
}
