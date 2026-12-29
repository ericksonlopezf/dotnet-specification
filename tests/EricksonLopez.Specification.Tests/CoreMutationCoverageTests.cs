// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Linq.Expressions;
using AwesomeAssertions;
using Xunit;

namespace EricksonLopez.Specification.Tests;

[Collection("ExpressionCompilationCacheCollection")]
public sealed class CoreMutationCoverageTests
{
    public enum SampleColor
    {
        Red = 1,
        Blue = 2
    }

    public struct DefaultPoint
    {
        public int X { get; set; }
    }

    public sealed class NonComparableBox
    {
        public int Value { get; set; }
    }

    public class TargetBase
    {
        public int BaseVal { get; set; }
    }

    public sealed class TargetSub : TargetBase
    {
        public int SubVal { get; set; }
    }

    public sealed class BadStringComparer : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y) => x == y;
        public int GetHashCode(string obj) => obj.GetHashCode();
    }

    public sealed class EvalEntity
    {
        public int IntVal { get; set; }
        public long LongVal { get; set; }
        public short ShortVal { get; set; }
        public sbyte SByteVal { get; set; }
        public byte ByteVal { get; set; }
        public ushort UShortVal { get; set; }
        public uint UIntVal { get; set; }
        public ulong ULongVal { get; set; }
        public decimal DecimalVal { get; set; }
        public double DoubleVal { get; set; }
        public float FloatVal { get; set; }
        public bool BoolVal { get; set; }
        public bool? NullableBool { get; set; }
        public int? NullableInt { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? NullableName { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? NullableDate { get; set; }
        public SampleColor Color { get; set; }
        public int[] IntArray { get; set; } = [1, 2, 3];
        public int[]? NullArray { get; set; }
        public List<int> Numbers { get; set; } = [1, 2, 3];
        public NonComparableBox? Box { get; set; }
        public string ThrowingProp => throw new InvalidOperationException("prop-boom");
    }

    private sealed class MultiFieldHolder
    {
        public int A = 1;
        public int B = 2;
        public Lazy<int> LazyVal = new(() => 5);
        public Func<int, int> Fn = static x => x;
        public string ThrowingProp => throw new InvalidOperationException("closure-boom");
    }

    private sealed class RawExprSpec<T>(Expression<Func<T, bool>> expr) : IExpressionSpecification<T>
    {
        public bool IsSatisfiedBy(T candidate) => expr.Compile()(candidate);
        public Expression<Func<T, bool>> ToExpression() => expr;
    }

    private sealed class RawPredSpec<T>(Func<T, bool> fn) : ISpecification<T>
    {
        public bool IsSatisfiedBy(T candidate) => fn(candidate);
    }

    private sealed class DepthTrackSpec(int depth) : Specification<EvalEntity>
    {
        internal override int CompositionDepth => depth;
        protected override Expression<Func<EvalEntity, bool>> BuildExpression() => e => e.IntVal > 0;
    }

    private sealed class PositiveIdSpec(int minId) : Specification<EvalEntity>
    {
        protected override Expression<Func<EvalEntity, bool>> BuildExpression() => e => e.IntVal >= minId;
    }

    private static int CustomAdd(int a, int b) => a + b;
    private static int CustomThrow() => throw new FormatException("inner-boom");

    [Fact]
    public void BetweenRangeAndFullTextExtensions_AllOverloadsAndNullGuards_EvaluateAccurately()
    {
        // Between value type
        5.Between(5, 10).Should().BeTrue();
        10.Between(5, 10).Should().BeTrue();
        4.Between(5, 10).Should().BeFalse();
        11.Between(5, 10).Should().BeFalse();

        // Between reference type + nulls
        "b".Between("a", "c").Should().BeTrue();
        "a".Between("a", "c").Should().BeTrue();
        "c".Between("a", "c").Should().BeTrue();
        "d".Between("a", "c").Should().BeFalse();
        ((string?)null)!.Between("a", "c").Should().BeFalse();
        Assert.Throws<ArgumentNullException>(() => "b".Between(null!, "c")).ParamName.Should().Be("lower");
        Assert.Throws<ArgumentNullException>(() => "b".Between("a", null!)).ParamName.Should().Be("upper");

        // InRange & ContainedByRange value + reference types
        7.InRange(5, 10).Should().BeTrue();
        4.InRange(5, 10).Should().BeFalse();
        11.InRange(5, 10).Should().BeFalse();
        "b".InRange("a", "c").Should().BeTrue();
        ((string?)null)!.InRange("a", "c").Should().BeFalse();
        Assert.Throws<ArgumentNullException>(() => "b".InRange(null!, "c")).ParamName.Should().Be("lower");
        Assert.Throws<ArgumentNullException>(() => "b".InRange("a", null!)).ParamName.Should().Be("upper");

        7.ContainedByRange(5, 10).Should().BeTrue();
        4.ContainedByRange(5, 10).Should().BeFalse();
        "b".ContainedByRange("a", "c").Should().BeTrue();
        ((string?)null)!.ContainedByRange("a", "c").Should().BeFalse();
        Assert.Throws<ArgumentNullException>(() => "b".ContainedByRange(null!, "c")).ParamName.Should().Be("lower");
        Assert.Throws<ArgumentNullException>(() => "b".ContainedByRange("a", null!)).ParamName.Should().Be("upper");

        // FullTextExtensions
        ((string?)null).MatchesFullText("a").Should().BeFalse();
        "Hello World".MatchesFullText(null!).Should().BeFalse();
        "Hello World".MatchesFullText("WORLD").Should().BeTrue();
        "Hello World".MatchesFullText("missing").Should().BeFalse();
    }

    [Fact]
    public void QuerySpecExtensions_UnprojectedAndProjected_HandleAllCasesAndNullGuards()
    {
        var spec = new PositiveIdSpec(5);
        IExpressionSpecification<EvalEntity> exprSpec = new RawExprSpec<EvalEntity>(e => e.BoolVal);

        var q1 = QuerySpec<EvalEntity>.Empty.And(spec);
        q1.HasCriteria().Should().BeTrue();
        q1.HasOrdering().Should().BeFalse();
        q1.HasPagination().Should().BeFalse();

        var q2 = q1.Where(exprSpec).OrderBy(e => e.IntVal);
        q2.HasOrdering().Should().BeTrue();
        q2.Skip(1).HasPagination().Should().BeTrue();
        q2.Take(2).HasPagination().Should().BeTrue();

        QuerySpec<EvalEntity>.Empty.BuildCombinedPredicate().Should().BeNull();
        q1.BuildCombinedPredicate().Should().BeSameAs(q1.Criteria[0]);
        q2.BuildCombinedPredicate()!.Compile()(new EvalEntity { IntVal = 6, BoolVal = true }).Should().BeTrue();

        Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.And<EvalEntity>(null!, spec));
        Assert.Throws<ArgumentNullException>(() => QuerySpec<EvalEntity>.Empty.And(null!));
        Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.Where(null!, exprSpec));
        Assert.Throws<ArgumentNullException>(() => QuerySpec<EvalEntity>.Empty.Where((IExpressionSpecification<EvalEntity>)null!));
        Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.BuildCombinedPredicate<EvalEntity>(null!));
        Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.HasOrdering<EvalEntity>(null!));
        Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.HasPagination<EvalEntity>(null!));
        Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.HasCriteria<EvalEntity>(null!));

        // Projected overloads
        var qpEmpty = QuerySpec<EvalEntity, int>.Empty;
        qpEmpty.HasCriteria().Should().BeFalse();
        qpEmpty.HasOrdering().Should().BeFalse();
        qpEmpty.HasPagination().Should().BeFalse();
        qpEmpty.BuildCombinedPredicate().Should().BeNull();

        var qp1 = qpEmpty.And(spec);
        qp1.BuildCombinedPredicate().Should().BeSameAs(qp1.Criteria[0]);
        var qp2 = qp1.Where(exprSpec).OrderBy(e => e.IntVal).Skip(1);
        qp2.HasCriteria().Should().BeTrue();
        qp2.HasOrdering().Should().BeTrue();
        qp2.HasPagination().Should().BeTrue();
        qp2.Take(2).HasPagination().Should().BeTrue();
        qpEmpty.Take(2).HasPagination().Should().BeTrue();
        qp2.BuildCombinedPredicate()!.Compile()(new EvalEntity { IntVal = 6, BoolVal = true }).Should().BeTrue();

        Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.And<EvalEntity, int>(null!, spec));
        Assert.Throws<ArgumentNullException>(() => qpEmpty.And(null!));
        Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.Where(null!, exprSpec));
        Assert.Throws<ArgumentNullException>(() => qpEmpty.Where((IExpressionSpecification<EvalEntity>)null!));
        Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.BuildCombinedPredicate<EvalEntity, int>(null!));
        Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.HasOrdering<EvalEntity, int>(null!));
        Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.HasPagination<EvalEntity, int>(null!));
        Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.HasCriteria<EvalEntity, int>(null!));
    }

    [Fact]
    public void SpecificationSpecAndCompanion_CompositionTelemetryAndErrors_KillAllMutants()
    {
        Diagnostics.SpecificationModuleInitializer.Initialize();

        long metricHits = 0;
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (inst, listener) =>
        {
            if (inst.Meter.Name == Diagnostics.SpecificationDiagnostics.MeterName)
            {
                listener.EnableMeasurementEvents(inst);
            }
        };
        meterListener.SetMeasurementEventCallback<long>((_, _, _, _) => metricHits++);
        meterListener.Start();

        var s1 = new PositiveIdSpec(5);
        var s2 = Spec.For<EvalEntity>(e => e.BoolVal);
        IExpressionSpecification<EvalEntity> rawExpr = new RawExprSpec<EvalEntity>(e => e.IntVal < 10);
        ISpecification<EvalEntity> rawPred = new RawPredSpec<EvalEntity>(e => e.IntVal == 7);

        // ISpecification<T> explicit interface members on Specification<T>
        ISpecification<EvalEntity> iSpec = s1;
        iSpec.And(s2).IsSatisfiedBy(new EvalEntity { IntVal = 6, BoolVal = true }).Should().BeTrue();
        iSpec.And(rawExpr).IsSatisfiedBy(new EvalEntity { IntVal = 6 }).Should().BeTrue();
        iSpec.And(rawPred).IsSatisfiedBy(new EvalEntity { IntVal = 7 }).Should().BeTrue();
        iSpec.Or(s2).IsSatisfiedBy(new EvalEntity { IntVal = 0, BoolVal = true }).Should().BeTrue();
        iSpec.Or(rawExpr).IsSatisfiedBy(new EvalEntity { IntVal = 0 }).Should().BeTrue();
        iSpec.Or(rawPred).IsSatisfiedBy(new EvalEntity { IntVal = 7 }).Should().BeTrue();
        iSpec.Not().IsSatisfiedBy(new EvalEntity { IntVal = 0 }).Should().BeTrue();
        Assert.Throws<ArgumentNullException>(() => iSpec.And(null!));
        Assert.Throws<ArgumentNullException>(() => iSpec.Or(null!));

        s1.ToDebugString().Should().Contain("IntVal");
        Assert.Throws<ArgumentNullException>(() => s1.IsSatisfiedBy(null!)).ParamName.Should().Be("candidate");
        var intSpec = Spec.For<int>(x => x > 0);
        intSpec.IsSatisfiedBy(1).Should().BeTrue();

        // ToQuerySpec & implicit operator
        QuerySpec<EvalEntity> implicitQ = s1;
        implicitQ.Criteria.Length.Should().Be(1);
        s1.ToQuerySpec(QuerySpec<EvalEntity>.Empty.Skip(3)).SkipCount.Should().Be(3);
        Assert.Throws<ArgumentNullException>(() => s1.ToQuerySpec(null!));
        Assert.Throws<ArgumentNullException>(() => { QuerySpec<EvalEntity> _ = (Specification<EvalEntity>)null!; });

        // Operators, BitwiseAnd/Or, LogicalNot, operator true/false
        Specification<EvalEntity>.BitwiseAnd(s1, s2).IsSatisfiedBy(new EvalEntity { IntVal = 6, BoolVal = true }).Should().BeTrue();
        Specification<EvalEntity>.BitwiseOr(s1, s2).IsSatisfiedBy(new EvalEntity { IntVal = 0, BoolVal = true }).Should().BeTrue();
        Specification<EvalEntity>.LogicalNot(s1).IsSatisfiedBy(new EvalEntity { IntVal = 0 }).Should().BeTrue();
        _ = s1 && s2;
        _ = s1 || s2;
        (s1 ? true : false).Should().BeFalse();

        // Non-generic Specification companion
        Specification.BitwiseAnd(s1, s2).IsSatisfiedBy(new EvalEntity { IntVal = 6, BoolVal = true }).Should().BeTrue();
        Specification.BitwiseOr(s1, s2).IsSatisfiedBy(new EvalEntity { IntVal = 0, BoolVal = true }).Should().BeTrue();
        Specification.LogicalNot(s1).IsSatisfiedBy(new EvalEntity { IntVal = 0 }).Should().BeTrue();
        Specification.True<EvalEntity>().IsSatisfiedBy(new EvalEntity()).Should().BeTrue();
        Specification.False<EvalEntity>().IsSatisfiedBy(new EvalEntity()).Should().BeFalse();
        Specification.All(s1, s2).IsSatisfiedBy(new EvalEntity { IntVal = 6, BoolVal = true }).Should().BeTrue();
        Assert.Throws<ArgumentNullException>(() => Specification.All<EvalEntity>(null!));
        Spec.All(new[] { s1, s2 }.Select(x => x)).IsSatisfiedBy(new EvalEntity { IntVal = 6, BoolVal = true }).Should().BeTrue();
        Spec.Any(s1, s2).IsSatisfiedBy(new EvalEntity { IntVal = 0, BoolVal = true }).Should().BeTrue();
        Spec.Any(new[] { s1, s2 }.Select(x => x)).IsSatisfiedBy(new EvalEntity { IntVal = 0, BoolVal = true }).Should().BeTrue();

        Assert.Throws<ArgumentNullException>(() => Specification.BitwiseAnd<EvalEntity>(null!, s2));
        Assert.Throws<ArgumentNullException>(() => Specification.BitwiseAnd(s1, null!));
        Assert.Throws<ArgumentNullException>(() => Specification.BitwiseOr<EvalEntity>(null!, s2));
        Assert.Throws<ArgumentNullException>(() => Specification.BitwiseOr(s1, null!));
        Assert.Throws<ArgumentNullException>(() => Specification.LogicalNot<EvalEntity>(null!));
        Assert.Throws<ArgumentNullException>(() => Specification.For<EvalEntity>(null!));

        // Spec.All / Spec.Any (params & IEnumerable non-IReadOnlyList)
        Spec.All<EvalEntity>().IsSatisfiedBy(new EvalEntity()).Should().BeTrue();
        Spec.All(s1).Should().BeSameAs(s1);
        Spec.Any<EvalEntity>().IsSatisfiedBy(new EvalEntity()).Should().BeFalse();
        Spec.Any(s1).Should().BeSameAs(s1);

        IEnumerable<Specification<EvalEntity>> LazySeq(params Specification<EvalEntity>[] arr)
        {
            foreach (var item in arr) yield return item;
        }

        Spec.All(LazySeq()).IsSatisfiedBy(new EvalEntity()).Should().BeTrue();
        Spec.All(LazySeq(s1)).Should().BeSameAs(s1);
        Spec.All(LazySeq(s1, s2)).IsSatisfiedBy(new EvalEntity { IntVal = 6, BoolVal = true }).Should().BeTrue();
        Spec.All((IEnumerable<Specification<EvalEntity>>)Array.Empty<Specification<EvalEntity>>()).IsSatisfiedBy(new EvalEntity()).Should().BeTrue();
        Spec.All((IEnumerable<Specification<EvalEntity>>)[s1]).Should().BeSameAs(s1);
        Spec.All((IEnumerable<Specification<EvalEntity>>)[s1, s2]).IsSatisfiedBy(new EvalEntity { IntVal = 6, BoolVal = true }).Should().BeTrue();

        Spec.Any(LazySeq()).IsSatisfiedBy(new EvalEntity()).Should().BeFalse();
        Spec.Any(LazySeq(s1)).Should().BeSameAs(s1);
        Spec.Any(LazySeq(s1, s2)).IsSatisfiedBy(new EvalEntity { IntVal = 0, BoolVal = true }).Should().BeTrue();
        Spec.Any((IEnumerable<Specification<EvalEntity>>)Array.Empty<Specification<EvalEntity>>()).IsSatisfiedBy(new EvalEntity()).Should().BeFalse();
        Spec.Any((IEnumerable<Specification<EvalEntity>>)[s1]).Should().BeSameAs(s1);
        Spec.Any((IEnumerable<Specification<EvalEntity>>)[s1, s2]).IsSatisfiedBy(new EvalEntity { IntVal = 0, BoolVal = true }).Should().BeTrue();

        Assert.Throws<ArgumentException>(() => Spec.All(s1, null!));
        Assert.Throws<ArgumentException>(() => Spec.All((IEnumerable<Specification<EvalEntity>>)[s1, null!]));
        Assert.Throws<ArgumentException>(() => Spec.Any(s1, null!));
        Assert.Throws<ArgumentException>(() => Spec.Any((IEnumerable<Specification<EvalEntity>>)[s1, null!]));

        // Spec.Between, InRange, FullText, MatchesFullText, Search
        var decBtw = Spec.Between<EvalEntity, decimal>(e => e.DecimalVal, 5m, 20m);
        decBtw.IsSatisfiedBy(new EvalEntity { DecimalVal = 12.5m }).Should().BeTrue();
        decBtw.IsSatisfiedBy(new EvalEntity { DecimalVal = 1m }).Should().BeFalse();
        Assert.Throws<ArgumentException>(() => Spec.Between<EvalEntity, int>(e => e.IntVal, 10, 5)).ParamName.Should().Be("lower");

        var nullBtw = Spec.Between<EvalEntity, int>(e => e.NullableInt, 5, 10);
        nullBtw.IsSatisfiedBy(new EvalEntity { NullableInt = 7 }).Should().BeTrue();
        nullBtw.IsSatisfiedBy(new EvalEntity { NullableInt = null }).Should().BeFalse();
        Assert.Throws<ArgumentException>(() => Spec.Between<EvalEntity, int>(e => e.NullableInt, 10, 5));

        Spec.InRange<EvalEntity, int>(e => e.IntVal, 1, 3).IsSatisfiedBy(new EvalEntity { IntVal = 2 }).Should().BeTrue();
        Spec.FullText<EvalEntity>(e => e.NullableName, "ok").IsSatisfiedBy(new EvalEntity { NullableName = "OK" }).Should().BeTrue();
        Assert.Throws<ArgumentNullException>(() => Spec.MatchesFullText<EvalEntity>(null!, "ok"));
        Assert.Throws<ArgumentNullException>(() => Spec.MatchesFullText<EvalEntity>(e => e.Name, null!));

        var searchSpec = Spec.Search<EvalEntity>("hi", e => e.Name, e => e.NullableName);
        searchSpec.IsSatisfiedBy(new EvalEntity { Name = "no", NullableName = "hi" }).Should().BeTrue();
        searchSpec.IsSatisfiedBy(new EvalEntity { Name = "no", NullableName = null }).Should().BeFalse();
        Assert.Throws<ArgumentException>(() => Spec.Search<EvalEntity>("hi")).Message.Should().NotBeNullOrWhiteSpace();
        Assert.Throws<ArgumentNullException>(() => Spec.Search<EvalEntity>("hi", e => e.Name, null!));

        // Depth overflow in CompositeSpecification & NegatedSpecification
        var deepSpec = new DepthTrackSpec(ExpressionComposer.MaxDepth);
        Assert.Throws<InvalidOperationException>(() => (deepSpec & s1).ToExpression()).Message.Should().Contain("64");
        Assert.Throws<InvalidOperationException>(() => (!deepSpec).ToExpression()).Message.Should().Contain("64");

        // Constant folding in CompositeSpecification
        var foldedAnd = (Spec.True<EvalEntity>() & s1).ToExpression();
        foldedAnd.Compile()(new EvalEntity { IntVal = 6 }).Should().BeTrue();

        metricHits.Should().BeGreaterThan(0);
    }

    [Fact]
    public void ExpressionEngineHelpers_SimplifierComposerFormatterCacheExtractorComparerHasher_KillMutants()
    {
        // ExpressionDebugFormatter
        Assert.Throws<ArgumentNullException>(() => ExpressionDebugFormatter.Format(null!));
        var p = Expression.Parameter(typeof(EvalEntity), "e");
        Expression deepFmt = Expression.Property(p, nameof(EvalEntity.IntVal));
        for (int i = 0; i < 513; i++)
        {
            deepFmt = Expression.UnaryPlus(deepFmt);
        }

        Assert.Throws<InvalidOperationException>(() => ExpressionDebugFormatter.Format(deepFmt)).Message.Should().Contain("512");

        // ExpressionSimplifier: null, depth, memoization threshold, AndAlso/OrElse/Not/IsPureAndExceptionFree
        Assert.Throws<ArgumentNullException>(() => ExpressionSimplifier.Simplify<EvalEntity>(null!));
        Expression deepBool = Expression.Constant(true);
        for (int i = 0; i < 513; i++)
        {
            deepBool = Expression.Not(deepBool);
        }

        Assert.Throws<InvalidOperationException>(() => ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(deepBool, p))).Message.Should().Contain("512");

        // Pure & impure folding rules
        var trueC = Expression.Constant(true);
        var falseC = Expression.Constant(false);
        var propExpr = Expression.Property(p, nameof(EvalEntity.BoolVal));
        var impureCall = Expression.Equal(Expression.Call(typeof(string).GetMethod(nameof(string.Concat), [typeof(string), typeof(string)])!, Expression.Property(p, nameof(EvalEntity.Name)), Expression.Constant("x")), Expression.Constant("ax"));

        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.AndAlso(trueC, propExpr), p)).Body.Should().BeSameAs(propExpr);
        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.AndAlso(propExpr, trueC), p)).Body.Should().BeSameAs(propExpr);
        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.AndAlso(falseC, propExpr), p)).Body.Should().BeOfType<ConstantExpression>().Which.Value.Should().Be(false);
        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.AndAlso(propExpr, falseC), p)).Body.Should().BeOfType<ConstantExpression>().Which.Value.Should().Be(false);
        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.AndAlso(impureCall, falseC), p)).Body.NodeType.Should().Be(ExpressionType.AndAlso);

        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.OrElse(trueC, propExpr), p)).Body.Should().BeOfType<ConstantExpression>().Which.Value.Should().Be(true);
        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.OrElse(propExpr, trueC), p)).Body.Should().BeOfType<ConstantExpression>().Which.Value.Should().Be(true);
        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.OrElse(impureCall, trueC), p)).Body.NodeType.Should().Be(ExpressionType.OrElse);
        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.OrElse(falseC, propExpr), p)).Body.Should().BeSameAs(propExpr);
        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.OrElse(propExpr, falseC), p)).Body.Should().BeSameAs(propExpr);

        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.Not(trueC), p)).Body.Should().BeOfType<ConstantExpression>().Which.Value.Should().Be(false);
        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.Not(falseC), p)).Body.Should().BeOfType<ConstantExpression>().Which.Value.Should().Be(true);
        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.Not(Expression.Not(propExpr)), p)).Body.Should().BeSameAs(propExpr);
        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.Not(Expression.AndAlso(trueC, propExpr)), p)).Body.NodeType.Should().Be(ExpressionType.Not);

        // Purity depth > 32 stops folding
        Expression deepPure = Expression.Equal(Expression.Property(p, nameof(EvalEntity.IntVal)), Expression.Constant(1));
        for (int i = 0; i < 34; i++)
        {
            deepPure = Expression.AndAlso(deepPure, Expression.Equal(Expression.Property(p, nameof(EvalEntity.IntVal)), Expression.Constant(1)));
        }

        ExpressionSimplifier.Simplify(Expression.Lambda<Func<EvalEntity, bool>>(Expression.AndAlso(deepPure, falseC), p)).Body.NodeType.Should().Be(ExpressionType.AndAlso);

        // ExpressionComposer depth, identity, AndAll/OrAny errors
        var baseL = Expression.Lambda<Func<EvalEntity, bool>>(Expression.Equal(Expression.Property(p, nameof(EvalEntity.IntVal)), Expression.Constant(1)), p);
        ExpressionComposer.And(baseL, baseL).Should().BeSameAs(baseL);
        ExpressionComposer.Or(baseL, baseL).Should().BeSameAs(baseL);
        Assert.Throws<ArgumentException>(() => ExpressionComposer.AndAll<EvalEntity>([]));
        Assert.Throws<ArgumentException>(() => ExpressionComposer.OrAny<EvalEntity>([]));
        Assert.Throws<ArgumentException>(() => ExpressionComposer.AndAll<EvalEntity>([baseL, null!]));
        Assert.Throws<ArgumentException>(() => ExpressionComposer.OrAny<EvalEntity>([baseL, null!]));

        Expression deep64 = Expression.Equal(Expression.Property(p, nameof(EvalEntity.IntVal)), Expression.Constant(1));
        for (int i = 0; i < 64; i++)
        {
            deep64 = Expression.Not(deep64);
        }

        var deep64L = Expression.Lambda<Func<EvalEntity, bool>>(deep64, p);
        Assert.Throws<InvalidOperationException>(() => ExpressionComposer.And(deep64L, baseL));
        Assert.Throws<InvalidOperationException>(() => ExpressionComposer.Or(deep64L, baseL));
        Assert.Throws<InvalidOperationException>(() => ExpressionComposer.Not(deep64L));

        // ExpressionCompilationCache: Capacity & TrimExcess & ValueType
        int origCap = ExpressionCompilationCache.Capacity;
        try
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => ExpressionCompilationCache.Capacity = 0);
            Assert.Throws<ArgumentNullException>(() => ExpressionCompilationCache.GetOrCompile<EvalEntity>(null!));

            var valFn = ExpressionCompilationCache.GetOrCompile<int>(n => n > 5);
            valFn(6).Should().BeTrue();
            valFn(5).Should().BeFalse();

            ExpressionCompilationCache.Capacity = 10;
            for (int i = 0; i < 12; i++)
            {
                int k = i;
                ExpressionCompilationCache.GetOrCompile<EvalEntity>(e => e.IntVal == k);
            }

            ExpressionCompilationCache.CachedCount.Should().BeLessThanOrEqualTo(10);
            ExpressionCompilationCache.Capacity = 1;
            ExpressionCompilationCache.CachedCount.Should().BeLessThanOrEqualTo(1);
        }
        finally
        {
            ExpressionCompilationCache.Capacity = origCap;
        }

        // ClosureConstantExtractor: null, depth, coercion, error fallback
        ClosureConstantExtractor.Extract(null).Should().BeNull();
        Assert.Throws<InvalidOperationException>(() => ClosureConstantExtractor.Extract(deepFmt));
        var holder = new MultiFieldHolder { A = 1, B = 2 };
        var holderDiff = new MultiFieldHolder { A = 1, B = 3 };
        object boxedEnum = 2;
        Expression<Func<EvalEntity, bool>> enumConvExpr = e => e.Color == (SampleColor)boxedEnum;
        ClosureConstantExtractor.Extract(enumConvExpr).ToString().Should().Contain("2").And.NotContain("boxedEnum");

        Expression<Func<EvalEntity, bool>> badThrowClosure = e => e.Name == holder.ThrowingProp;
        ClosureConstantExtractor.Extract(badThrowClosure).Should().NotBeNull();

        // ExpressionEqualityComparer & ExpressionHasher: shared parameter alignment, multi-field closures, Lazy/Delegate skip, IsByRef
        Expression<Func<EvalEntity, int>> f1 = e => holder.A;
        Expression<Func<EvalEntity, int>> f2 = e => holderDiff.A;
        ExpressionEqualityComparer.Default.Equals(f1, f2).Should().BeFalse();
        ExpressionHasher.ComputeHash(f1).Should().NotBe(ExpressionHasher.ComputeHash(f2));
        Assert.Throws<ArgumentNullException>(() => ExpressionHasher.ComputeHash(null!));
        Assert.Throws<InvalidOperationException>(() => ExpressionHasher.ComputeHash(deepFmt));

        var pShared = Expression.Parameter(typeof(int), "s");
        Expression<Func<int, int>> lSameParam = Expression.Lambda<Func<int, int>>(pShared, pShared);
        Expression<Func<int, int>> lDiffParam = Expression.Lambda<Func<int, int>>(pShared, Expression.Parameter(typeof(int), "other"));
        ExpressionEqualityComparer.Default.Equals(lSameParam, lDiffParam).Should().BeFalse();
        ExpressionHasher.ComputeHash(lSameParam).Should().NotBe(ExpressionHasher.ComputeHash(lDiffParam));
    }

    [Fact]
    public void ExpressionInterpreter_AllNodesOperatorsLinqAndSecurity_KillMutants()
    {
        var entity = new EvalEntity
        {
            IntVal = 10,
            LongVal = 20L,
            ShortVal = 5,
            SByteVal = 3,
            ByteVal = 4,
            UShortVal = 6,
            UIntVal = 7U,
            ULongVal = 8UL,
            DecimalVal = 12.5m,
            DoubleVal = 4.0,
            FloatVal = 2.0f,
            BoolVal = true,
            NullableBool = null,
            NullableInt = null,
            Name = "alpha",
            NullableName = null,
            CreatedAt = new DateTime(2025, 1, 10),
            NullableDate = null,
            Color = SampleColor.Red,
            Box = new NonComparableBox { Value = 1 }
        };

        // Evaluate null guards & value-type support
        Assert.Throws<ArgumentNullException>(() => ExpressionInterpreter.Evaluate<EvalEntity>(null!, entity));
        Assert.Throws<ArgumentNullException>(() => ExpressionInterpreter.Evaluate<EvalEntity>(e => e.BoolVal, null!)).ParamName.Should().Be("candidate");
        ExpressionInterpreter.Evaluate<int>(n => n > 5, 6).Should().BeTrue();

        // Depth > 512 & unsupported node
        var p = Expression.Parameter(typeof(EvalEntity), "e");
        Expression deepNode = Expression.Constant(true);
        for (int i = 0; i < 513; i++)
        {
            deepNode = Expression.Not(deepNode);
        }

        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<EvalEntity, bool>>(deepNode, p), entity)).Message.Should().Contain("512");
        var blockUnsupported = Expression.Lambda<Func<EvalEntity, bool>>(Expression.Block(Expression.Constant(true)), p);
        Assert.Throws<NotSupportedException>(() => ExpressionInterpreter.Evaluate(blockUnsupported, entity));

        // Nullable HasValue / Value / GetValueOrDefault / ToString / Equals / GetHashCode / Default
        int? hasVal = 9;
        ExpressionInterpreter.Evaluate(e => !e.NullableInt.HasValue && hasVal.HasValue && hasVal.Value == 9, entity).Should().BeTrue();
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => e.NullableInt!.Value == 0, entity));
        Assert.Throws<NullReferenceException>(() => ExpressionInterpreter.Evaluate(e => e.NullableName!.Length == 0, entity));
        ExpressionInterpreter.Evaluate(e => e.NullableInt.GetValueOrDefault() == 0 && e.NullableInt.GetValueOrDefault(7) == 7 && e.NullableInt.ToString() == "" && e.NullableInt.Equals(null) && !e.NullableInt.Equals(5) && e.NullableInt.GetHashCode() == 0, entity).Should().BeTrue();
        ExpressionInterpreter.Evaluate(e => default(int) == 0 && default(string) == null && new DefaultPoint().X == 0, entity).Should().BeTrue();

        // Double / Float IEEE 754 + arithmetic
        double dZeroNeg = -0.0;
        double dZeroPos = +0.0;
        double dNan = double.NaN;
        double dNan2 = double.NaN;
        float fNan = float.NaN;
        float fNan2 = float.NaN;
        ExpressionInterpreter.Evaluate(e =>
            dZeroNeg == dZeroPos && dNan != dNan2 && !(dNan == dNan2) &&
            e.DoubleVal > 1.0 && e.DoubleVal >= 4.0 && e.DoubleVal < 5.0 && e.DoubleVal <= 4.0 &&
            (e.DoubleVal + 2.0 - 1.0) * 2.0 / 2.0 % 3.0 >= 0.0 &&
            fNan != fNan2 && e.FloatVal == 2.0f && e.FloatVal > 1.0f && e.FloatVal >= 2.0f && e.FloatVal < 3.0f && e.FloatVal <= 2.0f &&
            (e.FloatVal + 1.0f - 0.5f) * 2.0f / 2.0f % 2.0f >= 0.0f, entity).Should().BeTrue();

        // Int / Long / Decimal arithmetic, checked, bitwise, shifts
        ExpressionInterpreter.Evaluate(e =>
            checked(e.IntVal + 1) == 11 && checked(e.IntVal - 1) == 9 && checked(e.IntVal * 2) == 20 &&
            e.IntVal / 2 == 5 && e.IntVal % 3 == 1 && (e.IntVal & 6) == 2 && (e.IntVal | 1) == 11 && (e.IntVal ^ 3) == 9 &&
            (e.IntVal << 1) == 20 && (e.IntVal >> 1) == 5 &&
            checked(e.LongVal + 1L) == 21L && checked(e.LongVal - 1L) == 19L && checked(e.LongVal * 2L) == 40L &&
            e.LongVal / 2L == 10L && e.LongVal % 3L == 2L && (e.LongVal & 4L) == 4L && (e.LongVal | 1L) == 21L && (e.LongVal ^ 1L) == 21L &&
            (e.LongVal << 1) == 40L && (e.LongVal >> 1) == 10L &&
            (e.DecimalVal + 1m - 0.5m) * 2m / 2m % 5m >= 0m, entity).Should().BeTrue();

        int maxInt = int.MaxValue;
        Assert.Throws<OverflowException>(() => ExpressionInterpreter.Evaluate(e => checked(e.IntVal + maxInt) > 0, entity));

        // 3-valued boolean &, |, ^, &&, ||, Coalesce (with conversion), Conditional, TypeIs, TypeAs, ArrayIndex, ArrayLength
        bool? tBool = true;
        bool? fBool = false;
        object helloObj = "hello";
        ExpressionInterpreter.Evaluate(e =>
            (fBool & e.NullableBool) == false && (tBool & e.NullableBool) == null &&
            (tBool | e.NullableBool) == true && (fBool | e.NullableBool) == null &&
            (tBool ^ e.NullableBool) == null && (true ^ false) &&
            (e.NullableName ?? "fallback") == "fallback" &&
            (e.Name ?? "fallback") == "alpha" &&
            (e.IntVal > 5 ? 1 : 2) == 1 &&
            (helloObj is string) && !((object)e.Box! is string) &&
            ((helloObj as string) != null) && (((object)e.Box! as string) == null) &&
            e.IntArray[1] == 2 && e.IntArray.Length == 3, entity).Should().BeTrue();

        var ep = Expression.Parameter(typeof(EvalEntity), "e");
        var nullBoolMember = Expression.Property(ep, nameof(EvalEntity.NullableBool));
        ExpressionInterpreter.Evaluate(
            Expression.Lambda<Func<EvalEntity, bool>>(
                Expression.Equal(
                    Expression.AndAlso(Expression.Constant(fBool, typeof(bool?)), nullBoolMember),
                    Expression.Constant((bool?)false, typeof(bool?))),
                ep),
            entity).Should().BeTrue();
        ExpressionInterpreter.Evaluate(
            Expression.Lambda<Func<EvalEntity, bool>>(
                Expression.Equal(
                    Expression.OrElse(Expression.Constant(tBool, typeof(bool?)), nullBoolMember),
                    Expression.Constant((bool?)true, typeof(bool?))),
                ep),
            entity).Should().BeTrue();

        Assert.Throws<NullReferenceException>(() => ExpressionInterpreter.Evaluate(e => e.NullArray![0] == 1, entity));
        Assert.Throws<NullReferenceException>(() => ExpressionInterpreter.Evaluate(e => e.NullArray!.Length == 0, entity));

        // Custom operator + lifted DateTime?
        DateTime dt = new(2025, 1, 1);
        DateTime? dtNull = null;
        ExpressionInterpreter.Evaluate(e => (e.CreatedAt - dt).TotalDays == 9 && !(e.NullableDate > dtNull) && e.NullableDate != dt && e.NullableDate == dtNull, entity).Should().BeTrue();

        // Unary OnesComplement, Negate, NegateChecked, Convert, ConvertChecked
        ExpressionInterpreter.Evaluate(e =>
            ~e.IntVal == ~10 && ~e.LongVal == ~20L && ~e.UIntVal == ~7U && ~e.ULongVal == ~8UL &&
            (short)~e.ShortVal == (short)~5 && ~e.UShortVal == ~6 && ~e.ByteVal == ~4 && (sbyte)~e.SByteVal == (sbyte)~3 &&
            -e.IntVal == -10 && -e.LongVal == -20L && -e.DecimalVal == -12.5m && -e.DoubleVal == -4.0 && -e.FloatVal == -2.0f &&
            (short)-e.ShortVal == -5 && (sbyte)-e.SByteVal == -3 &&
            (byte)e.IntVal == 10 && (ushort)e.IntVal == 10 &&
            e.Color == (SampleColor)1, entity).Should().BeTrue();

        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => (int)e.NullableInt! == 0, entity));

        // NewArrayInit for various types + NewArrayBounds rejected
        var g = Guid.NewGuid();
        var dto = DateTimeOffset.UtcNow;
        ExpressionInterpreter.Evaluate(e =>
            new[] { 1, 2 }.Contains(e.IntArray[0]) &&
            new[] { 20L }.Contains(e.LongVal) &&
            new[] { "alpha" }.Contains(e.Name) &&
            new[] { g }.Contains(g) &&
            new[] { 12.5m }.Contains(e.DecimalVal) &&
            new[] { 4.0 }.Contains(e.DoubleVal) &&
            new[] { true }.Contains(e.BoolVal) &&
            new[] { (byte)4 }.Contains(e.ByteVal) &&
            new[] { 'a' }.Contains('a') &&
            new[] { dt }.Contains(dt) &&
            new[] { dto }.Contains(dto) &&
            new object[] { "x" }.Length == 1 &&
            new short[] { 5 }.Contains(e.ShortVal), entity).Should().BeTrue();

        var newArrBounds = Expression.Lambda<Func<EvalEntity, bool>>(Expression.Equal(Expression.ArrayLength(Expression.NewArrayBounds(typeof(int), Expression.Constant(2))), Expression.Constant(2)), p);
        Assert.Throws<NotSupportedException>(() => ExpressionInterpreter.Evaluate(newArrBounds, entity));

        // InvocationExpression (inline lambda + delegate + null delegate)
        Func<int, int> mult = x => x * 3;
        Func<int, int>? nullDel = null;
        Expression<Func<int, int>> subLambda = x => x + 1;
        var invokeExpr = Expression.Lambda<Func<EvalEntity, bool>>(Expression.Equal(Expression.Invoke(subLambda, Expression.Property(p, nameof(EvalEntity.IntVal))), Expression.Constant(11)), p);
        ExpressionInterpreter.Evaluate(invokeExpr, entity).Should().BeTrue();
        ExpressionInterpreter.Evaluate(e => mult(e.IntVal) == 30, entity).Should().BeTrue();
        Assert.Throws<NullReferenceException>(() => ExpressionInterpreter.Evaluate(e => nullDel!(1) == 0, entity));

        // MemoryExtensions.Contains + comparer + null source + bad comparer
        string[] tags = ["alpha", "beta"];
        string[]? nullTags = null;
        ExpressionInterpreter.Evaluate(e => MemoryExtensions.Contains((ReadOnlySpan<string>)tags, e.Name), entity).Should().BeTrue();
        ExpressionInterpreter.Evaluate(e => MemoryExtensions.Contains((ReadOnlySpan<string>)nullTags!, e.Name), entity).Should().BeFalse();
        var strCmp = StringComparer.OrdinalIgnoreCase;
        ExpressionInterpreter.Evaluate(e => MemoryExtensions.Contains((ReadOnlySpan<string>)tags, "ALPHA", strCmp), entity).Should().BeTrue();
        ExpressionInterpreter.Evaluate(e => MemoryExtensions.Contains((ReadOnlySpan<string>)tags, "MISSING", strCmp), entity).Should().BeFalse();
        var badCmp = new BadStringComparer();
        Assert.Throws<NotSupportedException>(() => ExpressionInterpreter.Evaluate(e => MemoryExtensions.Contains((ReadOnlySpan<string>)tags, "alpha", badCmp), entity));

        // LINQ Sequence operators (Where -> Select -> Any/All/Count/LongCount/First/FirstOrDefault/Single/SingleOrDefault/Contains)
        ExpressionInterpreter.Evaluate(e =>
            e.Numbers.Where(n => n > 1).Select(n => n * 10).Any() &&
            e.Numbers.Where(n => n > 1).All(n => n >= 2) &&
            e.Numbers.Count(n => n > 1) == 2 &&
            e.Numbers.LongCount(n => n > 1) == 2L &&
            e.Numbers.First(n => n > 1) == 2 &&
            e.Numbers.FirstOrDefault(n => n > 99) == 0 &&
            e.Numbers.Single(n => n == 2) == 2 &&
            e.Numbers.SingleOrDefault(n => n == 99) == 0 &&
            e.Numbers.Contains(2), entity).Should().BeTrue();

        List<int>? nullList = null;
        Assert.Throws<ArgumentNullException>(() => ExpressionInterpreter.Evaluate(e => nullList!.Any(x => x > 0), entity)).ParamName.Should().Be("source");
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => e.Numbers.First(n => n > 99) == 0, entity));
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => e.Numbers.Single(n => n > 99) == 0, entity));
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => e.Numbers.Single(n => n > 0) == 0, entity));

        // Security guard: blocked System method & custom exception unwrap
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => string.IsNullOrEmpty(System.IO.Path.GetFileName(e.Name)), entity)).Message.Should().Contain("security");
        Assert.Throws<FormatException>(() => ExpressionInterpreter.Evaluate(e => CustomThrow() == 0, entity));
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => CustomAdd(e.IntVal, 1) == 11 && e.ThrowingProp == "x", entity));
    }
}
