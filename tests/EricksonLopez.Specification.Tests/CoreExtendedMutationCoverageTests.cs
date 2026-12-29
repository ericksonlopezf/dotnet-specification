// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using AwesomeAssertions;
using EricksonLopez.Specification.Diagnostics;
using Xunit;

namespace EricksonLopez.Specification.Tests;

[Collection("DebugFormatterRegistryTests")]
public sealed class CoreExtendedMutationCoverageTests
{
    public enum ExtColor
    {
        None = 0,
        Green = 2
    }

    public struct ExtPoint
    {
        public int A { get; set; }
    }

    public sealed class PlainConfig
    {
        public int Val { get; set; }
    }

    public sealed class ExtEntity
    {
        public int IntVal { get; set; }
        public long LongVal { get; set; }
        public short ShortVal { get; set; }
        public ushort UShortVal { get; set; }
        public byte ByteVal { get; set; }
        public sbyte SByteVal { get; set; }
        public uint UIntVal { get; set; }
        public ulong ULongVal { get; set; }
        public decimal DecVal { get; set; }
        public double DoubleVal { get; set; }
        public float FloatVal { get; set; }
        public string Name { get; set; } = string.Empty;
        public int? NullableInt { get; set; }
        public ExtColor? NullableEnum { get; set; }
        public ExtPoint? NullablePoint { get; set; }
        public DateTime CreatedAt { get; set; }
        public TimeSpan Span { get; set; }
        public Version? Ver { get; set; }
        public int[] IntArr { get; set; } = [1, 2, 3];
        public List<int> Numbers { get; set; } = [1, 2, 3];
        public List<string> Words { get; set; } = ["a", "b"];
        public int PublicField;
    }

    private sealed class HolderSpec : Specification<ExtEntity>
    {
        public int A;
        public object? Obj;
        public Lazy<int> LazyField = new(() => 1);
        public Func<int> DelField = () => 1;
        public HolderSpec? Cycle;

        public HolderSpec(int a, object? obj = null, int lazyVal = 1, Func<int>? del = null)
        {
            A = a;
            Obj = obj;
            LazyField = new Lazy<int>(() => lazyVal);
            DelField = del ?? (() => lazyVal);
        }

        protected override Expression<Func<ExtEntity, bool>> BuildExpression()
            => e => e.IntVal == A && Obj != null && LazyField.Value > 0 && DelField() > 0 && Cycle != null;
    }

    public static int LocalCustomThrow() => throw new FormatException("boom");

    private static string FirstCoreFrame(Exception ex)
        => ex.StackTrace!.Split('\n').First(static l => l.Contains("EricksonLopez.Specification.", StringComparison.Ordinal));

    [Fact]
    public void SpecificationsCompanionComposerNegatedAndQuerySpecExtensions_StackFramesAndTelemetry_KillMutants()
    {
        long evalCount = 0;
        long compCount = 0;
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (inst, listener) =>
        {
            if (inst.Meter.Name == SpecificationDiagnostics.MeterName)
            {
                listener.EnableMeasurementEvents(inst);
            }
        };
        meterListener.SetMeasurementEventCallback<long>((inst, val, _, _) =>
        {
            if (inst.Name == "specification.evaluated") Interlocked.Add(ref evalCount, val);
            else if (inst.Name == "specification.composed") Interlocked.Add(ref compCount, val);
        });
        meterListener.Start();

        var s1 = Spec.For<ExtEntity>(e => e.IntVal > 0);
        var s2 = Spec.For<ExtEntity>(e => e.LongVal > 0);

        // Specification<T> null guards with stack frame verification
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => _ = (Specification<ExtEntity>)null! & s2)).Should().Contain("op_BitwiseAnd");
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => _ = s1 & null!)).Should().Contain("op_BitwiseAnd");
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => _ = (Specification<ExtEntity>)null! | s2)).Should().Contain("op_BitwiseOr");
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => _ = s1 | null!)).Should().Contain("op_BitwiseOr");
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => _ = !(Specification<ExtEntity>)null!)).Should().Contain("op_LogicalNot");

        // Specification companion stack frame verification (kills Statement mutations in SpecificationCompanion.cs)
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => Specification.BitwiseAnd<ExtEntity>(null!, s2))).Should().Contain("Specification.BitwiseAnd");
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => Specification.BitwiseAnd(s1, null!))).Should().Contain("Specification.BitwiseAnd");
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => Specification.BitwiseOr<ExtEntity>(null!, s2))).Should().Contain("Specification.BitwiseOr");
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => Specification.BitwiseOr(s1, null!))).Should().Contain("Specification.BitwiseOr");
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => Specification.LogicalNot<ExtEntity>(null!))).Should().Contain("Specification.LogicalNot");
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => Specification.For<ExtEntity>(null!))).Should().Contain("Specification.For");
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => Specification.All<ExtEntity>(null!))).Should().Contain("Specification.All");

        // Telemetry assertions for SpecificationsEvaluated & SpecificationsComposed & SpecificationsCreated
        long evalBefore = Volatile.Read(ref evalCount);
        s1.IsSatisfiedBy(new ExtEntity { IntVal = 1 }).Should().BeTrue();
        Volatile.Read(ref evalCount).Should().BeGreaterThan(evalBefore);

        long compBefore = Volatile.Read(ref compCount);
        var notS1 = !s1;
        var andS = s1 & s2;
        Volatile.Read(ref compCount).Should().BeGreaterThanOrEqualTo(compBefore + 2);
        notS1.IsSatisfiedBy(new ExtEntity { IntVal = 0 }).Should().BeTrue();
        andS.IsSatisfiedBy(new ExtEntity { IntVal = 1, LongVal = 1 }).Should().BeTrue();

        // NegatedSpecification composition depth chain
        Specification<ExtEntity> deepNeg = s1;
        for (int i = 0; i < 64; i++)
        {
            deepNeg = !s1;
        }
        _ = deepNeg;

        // Spec.All / Spec.Any null element exception messages
        Assert.Throws<ArgumentException>(() => Spec.All(s1, null!)).Message.Should().Contain("null");
        Assert.Throws<ArgumentException>(() => Spec.All((IEnumerable<Specification<ExtEntity>>)new[] { s1, null! })).Message.Should().Contain("null");
        Assert.Throws<ArgumentException>(() => Spec.Any(s1, null!)).Message.Should().Contain("null");
        Assert.Throws<ArgumentException>(() => Spec.Any((IEnumerable<Specification<ExtEntity>>)new[] { s1, null! })).Message.Should().Contain("null");

        // Spec.Between with reference type (Version has >= and <= operators and is reference type!)
        var verSpec = Spec.Between<ExtEntity, Version>(e => e.Ver!, new Version(1, 0), new Version(2, 0));
        verSpec.IsSatisfiedBy(new ExtEntity { Ver = new Version(1, 5) }).Should().BeTrue();
        verSpec.IsSatisfiedBy(new ExtEntity { Ver = null }).Should().BeFalse();
        Assert.Throws<ArgumentNullException>(() => Spec.Between<ExtEntity, Version>(e => e.Ver!, null!, new Version(2, 0))).ParamName.Should().Be("lower");
        Assert.Throws<ArgumentNullException>(() => Spec.Between<ExtEntity, Version>(e => e.Ver!, new Version(1, 0), null!)).ParamName.Should().Be("upper");

        // QuerySpecExtensions<T, TResult>: null guard in Where<T, TResult> + BuildCombinedPredicate for 0, 1, 2 criteria
        FirstCoreFrame(Assert.Throws<ArgumentNullException>(() => QuerySpecExtensions.Where<ExtEntity, int>(null!, s1))).Should().Contain(".Where[");
        QuerySpec<ExtEntity, int>.Empty.BuildCombinedPredicate().Should().BeNull();
        var singleProj = QuerySpec<ExtEntity, int>.Empty.Where(e => e.IntVal > 0);
        singleProj.BuildCombinedPredicate().Should().BeSameAs(singleProj.Criteria[0]);
        var multiProj = singleProj.Where(e => e.LongVal > 0);
        multiProj.BuildCombinedPredicate().Should().NotBeNull();
    }

    [Fact]
    public void SimplifierComposerExtractorComparerHasherFormatter_DepthMemoClosures_KillMutants()
    {
        var p = Expression.Parameter(typeof(ExtEntity), "e");

        // ExpressionSimplifier: sibling depth restoration (_depth-- vs _depth++), memo threshold (> 4), purity depth 32 vs 33
        Expression branch = Expression.Equal(Expression.Property(p, nameof(ExtEntity.IntVal)), Expression.Constant(1));
        for (int i = 0; i < 200; i++)
        {
            branch = Expression.Not(Expression.Not(branch));
        }

        // Combined tree has max depth 403 (< 512), but total visited nodes > 800 if _depth++ mutated!
        var dualBranch = Expression.Lambda<Func<ExtEntity, bool>>(Expression.AndAlso(branch, branch), p);
        ExpressionSimplifier.Simplify(dualBranch).Should().NotBeNull();

        // Depth 512 boundary in Simplifier & DebugFormatter & Composer
        Expression d510 = Expression.Constant(true);
        for (int i = 0; i < 510; i++)
        {
            d510 = Expression.Not(d510);
        }

        ExpressionSimplifier.Simplify(Expression.Lambda<Func<ExtEntity, bool>>(d510, p)).Should().NotBeNull();
        ExpressionDebugFormatter.Format(d510).Should().NotBeNullOrWhiteSpace();

        // Purity depth 32 vs 33 with impure static call
        Expression impureDeep = Expression.Call(typeof(CoreExtendedMutationCoverageTests).GetMethod(nameof(LocalCustomThrow))!);
        impureDeep = Expression.Equal(impureDeep, Expression.Constant(0));
        for (int i = 0; i < 35; i++)
        {
            impureDeep = Expression.Not(impureDeep);
        }

        var neverFold = ExpressionSimplifier.Simplify(Expression.Lambda<Func<ExtEntity, bool>>(Expression.AndAlso(impureDeep, Expression.Constant(false)), p));
        neverFold.ToString().Should().Contain("LocalCustomThrow");

        // ExpressionComposer: unequal depth Max vs Min at boundary 64 vs 65 + duplicate structural AndAll/OrAny
        Expression shallow = Expression.Equal(Expression.Property(p, nameof(ExtEntity.IntVal)), Expression.Constant(1));
        Expression right62 = Expression.Equal(Expression.Property(p, nameof(ExtEntity.IntVal)), Expression.Constant(2));
        for (int i = 0; i < 61; i++)
        {
            right62 = Expression.Not(right62);
        }

        var lShallow = Expression.Lambda<Func<ExtEntity, bool>>(shallow, p);
        var l62 = Expression.Lambda<Func<ExtEntity, bool>>(right62, p);
        var l63 = Expression.Lambda<Func<ExtEntity, bool>>(Expression.Not(right62), p);
        ExpressionComposer.And(lShallow, l62).Should().NotBeNull();
        Assert.Throws<InvalidOperationException>(() => ExpressionComposer.And(lShallow, l63));
        Assert.Throws<InvalidOperationException>(() => ExpressionComposer.AndAll<ExtEntity>([lShallow, l63]));

        Expression<Func<ExtEntity, bool>> dupA = e => e.IntVal > 0;
        Expression<Func<ExtEntity, bool>> dupACopy = e => e.IntVal > 0;
        Expression<Func<ExtEntity, bool>> dupB = e => e.LongVal > 0;
        ExpressionComposer.And(dupA, dupACopy).Should().BeSameAs(dupA);
        ExpressionComposer.Or(dupA, dupACopy).Should().BeSameAs(dupA);
        ExpressionComposer.AndAll<ExtEntity>([dupA, dupACopy]).Should().BeSameAs(dupA);
        ExpressionComposer.AndAll<ExtEntity>([dupA, dupACopy, dupB]).ToString().Should().Contain("LongVal");
        ExpressionComposer.OrAny<ExtEntity>([dupA, dupACopy, dupB]).ToString().Should().Contain("LongVal");

        // ClosureConstantExtractor: depth boundary 512, non-extractable root type, null intermediate member, nullable closure
        var plainCfg = new PlainConfig { Val = 5 };
        var nonExtExpr = Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(
                Expression.Property(p, nameof(ExtEntity.IntVal)),
                Expression.Property(Expression.Constant(plainCfg), nameof(PlainConfig.Val))),
            p);
        ClosureConstantExtractor.Extract(nonExtExpr)!.ToString().Should().Contain("PlainConfig");

        PlainConfig? nullCfg = null;
        Expression<Func<ExtEntity, bool>> nullIntermediateExpr = e => e.IntVal == nullCfg!.Val;
        ClosureConstantExtractor.Extract(nullIntermediateExpr)!.ToString().Should().Contain("null.Val");

        int? nullClosureInt = null;
        Expression<Func<ExtEntity, bool>> nullClosureExpr = e => e.NullableInt == nullClosureInt;
        ClosureConstantExtractor.Extract(nullClosureExpr)!.ToString().Should().NotContain("nullClosureInt").And.Contain("null");

        // ExpressionEqualityComparer & ExpressionHasher: Lazy/Delegate skip, null field diff, type diff, nested cycle, IsByRef, bound vs unbound
        var hs1 = new HolderSpec(10, "x", lazyVal: 1, del: () => 1);
        var hs2 = new HolderSpec(10, "x", lazyVal: 99, del: () => 99);
        var hsDiffNull = new HolderSpec(10, null);
        var hsDiffObjType = new HolderSpec(10, 42);
        hs1.Cycle = hs1;
        hs2.Cycle = hs2;

        var eq1 = hs1.ToExpression();
        var eq2 = hs2.ToExpression();
        var eqDiffNull = hsDiffNull.ToExpression();
        var eqDiffType = hsDiffObjType.ToExpression();

        ExpressionEqualityComparer.Default.Equals(eq1, eq2).Should().BeTrue();
        ExpressionHasher.ComputeHash(eq1).Should().Be(ExpressionHasher.ComputeHash(eq2));
        ExpressionEqualityComparer.Default.Equals(eq1, eqDiffNull).Should().BeFalse();
        ExpressionEqualityComparer.Default.Equals(eq1, eqDiffType).Should().BeFalse();
        ExpressionHasher.ComputeHash(eq1).Should().NotBe(ExpressionHasher.ComputeHash(eqDiffNull));

        // IsByRef & bound vs unbound ParameterExpression & Unary/Binary/Member/MethodCall hash differences
        var byRefP = Expression.Parameter(typeof(int).MakeByRefType(), "r");
        var byValP = Expression.Parameter(typeof(int), "r");
        ExpressionEqualityComparer.Default.Equals(byRefP, byValP).Should().BeFalse();
        ExpressionHasher.ComputeHash(byRefP).Should().NotBe(ExpressionHasher.ComputeHash(byValP));

        var lambdaA = Expression.Lambda<Func<int, int>>(Expression.Add(byValP, Expression.Constant(1)), byValP);
        ExpressionEqualityComparer.Default.Equals(lambdaA.Body, byValP).Should().BeFalse();
        ExpressionEqualityComparer.Default.Equals(lambdaA, Expression.Lambda<Func<int, int>>(Expression.Constant(1), byValP)).Should().BeFalse();
        ExpressionHasher.ComputeHash(lambdaA).Should().NotBe(ExpressionHasher.ComputeHash(Expression.Lambda<Func<int, int>>(Expression.Subtract(byValP, Expression.Constant(1)), byValP)));

        var mId = Expression.Property(p, nameof(ExtEntity.IntVal));
        var mLong = Expression.Property(p, nameof(ExtEntity.LongVal));
        ExpressionHasher.ComputeHash(mId).Should().NotBe(ExpressionHasher.ComputeHash(mLong));
        ExpressionHasher.ComputeHash(Expression.Negate(mId)).Should().NotBe(ExpressionHasher.ComputeHash(Expression.OnesComplement(mId)));
    }

    [Fact]
    public void ExpressionInterpreter_ArithmeticLiftedDefaultsUnaryLinqSecurity_KillRemainingMutants()
    {
        var entity = new ExtEntity
        {
            IntVal = 10,
            LongVal = 20L,
            ShortVal = 5,
            UShortVal = 6,
            ByteVal = 4,
            SByteVal = 3,
            UIntVal = 7U,
            ULongVal = 8UL,
            DecVal = 12.5m,
            DoubleVal = 4.0,
            FloatVal = 2.0f,
            Name = "alpha",
            NullableInt = 5,
            NullablePoint = new ExtPoint { A = 7 },
            CreatedAt = new DateTime(2025, 1, 10),
            Span = TimeSpan.FromMinutes(30),
            Numbers = [1, 2, 3],
            Words = ["alpha", "beta"]
        };

        var p = Expression.Parameter(typeof(ExtEntity), "e");

        // 1. DefaultExpression on value type, Nullable<int>.Value non-null, EvalScope >= 5 nested lambdas
        var defStructExpr = Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.Property(Expression.Default(typeof(ExtPoint)), nameof(ExtPoint.A)), Expression.Constant(0)),
            p);
        ExpressionInterpreter.Evaluate(defStructExpr, entity).Should().BeTrue();

        ExpressionInterpreter.Evaluate(e =>
            e.NullableInt!.Value == 5 &&
            e.NullablePoint!.Value.A == 7 &&
            e.Numbers.Any(a => e.Numbers.Any(b => e.Numbers.Any(c => e.Numbers.Any(d => e.Numbers.Any(f => e.Numbers.Any(g => a + b + c + d + f + g > 0)))))),
            entity).Should().BeTrue();

        // 2. Exact arithmetic & comparison values for uint, ulong, long, decimal, double, float, NaN
        uint ui = 3U;
        ulong ul = 4UL;
        decimal dm = 2.5m;
        double nanD = double.NaN;
        float nanF = float.NaN;

        ExpressionInterpreter.Evaluate(e =>
            (e.UIntVal > ui) && (e.UIntVal >= 7U) && (e.UIntVal < 9U) && (e.UIntVal <= 7U) &&
            (e.ULongVal > ul) && (e.ULongVal >= 8UL) && (e.ULongVal < 9UL) && (e.ULongVal <= 8UL),
            entity).Should().BeTrue();
        ExpressionInterpreter.Evaluate(e =>
            (e.DecVal + dm) == 15.0m && (e.DecVal - dm) == 10.0m && (e.DecVal * 2m) == 25.0m && (e.DecVal / 5m) == 2.5m && (e.DecVal % 5m) == 2.5m &&
            (e.DecVal == 12.5m) && (e.DecVal != 1m) && (e.DecVal > 10m) && (e.DecVal >= 12.5m) && (e.DecVal < 20m) && (e.DecVal <= 12.5m),
            entity).Should().BeTrue();
        ExpressionInterpreter.Evaluate(e =>
            (e.LongVal + 5L) == 25L && (e.LongVal - 5L) == 15L && (e.LongVal * 2L) == 40L && (e.LongVal / 4L) == 5L && (e.LongVal % 6L) == 2L &&
            (e.LongVal >> 1) == 10L && (e.LongVal << 1) == 40L,
            entity).Should().BeTrue();
        ExpressionInterpreter.Evaluate(e =>
            !(e.DoubleVal < nanD) && !(e.DoubleVal > nanD) && !(e.FloatVal < nanF) && !(e.FloatVal > nanF) &&
            e.CreatedAt > new DateTime(2025, 1, 1) && e.CreatedAt <= new DateTime(2025, 1, 10) &&
            string.Compare(e.Name, "beta", StringComparison.Ordinal) < 0,
            entity).Should().BeTrue();

        // 3. Checked overflow on long, short, sbyte + unchecked Convert long->int & int->byte
        long longMax = long.MaxValue;
        long longMin = long.MinValue;
        Assert.Throws<OverflowException>(() => ExpressionInterpreter.Evaluate(e => checked(e.LongVal + longMax) > 0, entity));
        Assert.Throws<OverflowException>(() => ExpressionInterpreter.Evaluate(e => checked(-longMin) > 0, entity));

        var bigEntity = new ExtEntity { IntVal = 300, LongVal = (long)int.MaxValue + 5L };
        ExpressionInterpreter.Evaluate(e => unchecked((int)e.LongVal) == int.MinValue + 4 && unchecked((byte)e.IntVal) == 44, bigEntity).Should().BeTrue();

        // Direct Expression.OnesComplement on short/ushort/byte/sbyte + NegateChecked on short/sbyte
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.AndAlso(
                Expression.Equal(Expression.OnesComplement(Expression.Property(p, nameof(ExtEntity.ShortVal))), Expression.Constant((short)~5)),
                Expression.AndAlso(
                    Expression.Equal(Expression.OnesComplement(Expression.Property(p, nameof(ExtEntity.UShortVal))), Expression.Constant(unchecked((ushort)~6))),
                    Expression.AndAlso(
                        Expression.Equal(Expression.OnesComplement(Expression.Property(p, nameof(ExtEntity.ByteVal))), Expression.Constant(unchecked((byte)~4))),
                        Expression.Equal(Expression.OnesComplement(Expression.Property(p, nameof(ExtEntity.SByteVal))), Expression.Constant((sbyte)~3))))),
            p), entity).Should().BeTrue();

        // 4. Lifted 3-valued AndAlso / OrElse / Relational (<, <=, >, >=, ==, !=) & Negate(null)
        bool? t = true;
        bool? f = false;
        bool? n = null;
        int? nInt = null;
        int? nInt2 = null;
        Expression<Func<ExtEntity, bool>> liftedRelExpr = e =>
            !(nInt < 5) && !(5 < nInt) && !(nInt <= nInt2) && !(nInt > 5) && !(nInt >= 5) &&
            (nInt == null) && !(nInt == 5) && !(5 == nInt) && !(nInt != null) && (nInt != 5) && (5 != nInt) &&
            (-e.NullableInt == -5) && (e.NullableInt == 5);
        ExpressionInterpreter.Evaluate(liftedRelExpr, entity).Should().BeTrue();

        var entWithNullInt = new ExtEntity { NullableInt = null };
        ExpressionInterpreter.Evaluate(e => (-e.NullableInt) == null, entWithNullInt).Should().BeTrue();

        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.AndAlso(Expression.Constant(n, typeof(bool?)), Expression.Constant(f, typeof(bool?))), Expression.Constant((bool?)false, typeof(bool?))), p), entity).Should().BeTrue();
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.AndAlso(Expression.Constant(n, typeof(bool?)), Expression.Constant(t, typeof(bool?))), Expression.Constant((bool?)null, typeof(bool?))), p), entity).Should().BeTrue();
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.OrElse(Expression.Constant(n, typeof(bool?)), Expression.Constant(t, typeof(bool?))), Expression.Constant((bool?)true, typeof(bool?))), p), entity).Should().BeTrue();
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.OrElse(Expression.Constant(n, typeof(bool?)), Expression.Constant(f, typeof(bool?))), Expression.Constant((bool?)null, typeof(bool?))), p), entity).Should().BeTrue();

        // 5. Span<int> + Queryable sequence operators + ref-type FirstOrDefault returning null + EqualsValues type mismatch
        var qNumbers = entity.Numbers.AsQueryable();
        var qWords = entity.Words.AsQueryable();
        object boxOneInt = 1;
        object boxOneLong = 1L;
        ExpressionInterpreter.Evaluate(e =>
            MemoryExtensions.Contains((Span<int>)e.IntArr, 2) &&
            qNumbers.Where(x => x > 1).Any() &&
            qNumbers.All(x => x > 0) &&
            qNumbers.Count() == 3 &&
            qNumbers.LongCount() == 3L &&
            qNumbers.First(x => x > 1) == 2 &&
            qWords.FirstOrDefault(w => w == "missing") == null &&
            qWords.SingleOrDefault(w => w == "missing") == null &&
            qNumbers.Contains(2) &&
            !Equals(boxOneInt, boxOneLong),
            entity).Should().BeTrue();

        // Blocked System.* / CoreLib assembly security guards
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => System.Environment.GetEnvironmentVariable("X") == "y", entity)).Message.Should().Contain("security");
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => System.Diagnostics.Process.GetCurrentProcess().Id > 0, entity)).Message.Should().Contain("security");
    }

    public readonly struct ExtCustomNum(int value)
    {
        public int Value { get; } = value;

        public static ExtCustomNum operator +(ExtCustomNum a, ExtCustomNum b) => new(a.Value + b.Value);
        public static ExtCustomNum operator -(ExtCustomNum a) => new(-a.Value);
        public static bool operator ==(ExtCustomNum a, ExtCustomNum b) => a.Value == b.Value;
        public static bool operator !=(ExtCustomNum a, ExtCustomNum b) => a.Value != b.Value;
        public static bool operator <(ExtCustomNum a, ExtCustomNum b) => a.Value < b.Value;
        public static bool operator >(ExtCustomNum a, ExtCustomNum b) => a.Value > b.Value;
        public static bool operator <=(ExtCustomNum a, ExtCustomNum b) => a.Value <= b.Value;
        public static bool operator >=(ExtCustomNum a, ExtCustomNum b) => a.Value >= b.Value;

        public override bool Equals(object? obj) => obj is ExtCustomNum other && Value == other.Value;
        public override int GetHashCode() => Value;
    }

    public readonly struct TwoFieldStruct(int a, int b)
    {
        public int A { get; } = a;
        public int B { get; } = b;
    }

    private sealed class ExprOnlySpec : IExpressionSpecification<ExtEntity>
    {
        private readonly Expression<Func<ExtEntity, bool>> _expr;
        public ExprOnlySpec(Expression<Func<ExtEntity, bool>> expr) => _expr = expr;
        public bool IsSatisfiedBy(ExtEntity candidate) => _expr.Compile()(candidate);
        public Expression<Func<ExtEntity, bool>> ToExpression() => _expr;
    }

    private static int HelperMethodOne(int x) => x + 1;
    private static int HelperMethodTwo(int x) => x + 2;

    [Fact]
    public void ExpressionInterpreter_AllRemainingOperatorsDepthAndSecurity_KillAllMutants()
    {
        var p = Expression.Parameter(typeof(ExtEntity), "e");
        var entity = new ExtEntity
        {
            IntVal = 10,
            LongVal = 20L,
            ShortVal = 5,
            UShortVal = 6,
            ByteVal = 4,
            SByteVal = 3,
            UIntVal = 10u,
            ULongVal = 20ul,
            DecVal = 15m,
            DoubleVal = 10.0,
            FloatVal = 10.0f,
            Name = "alpha",
            NullableInt = 5,
            NullableEnum = ExtColor.Green,
            Numbers = [1, 2, 3],
            IntArr = [1, 2, 3],
            Words = ["a", "b"],
            CreatedAt = new DateTime(2025, 1, 5)
        };

        // Null candidate guard
        Assert.Throws<ArgumentNullException>(() => ExpressionInterpreter.Evaluate<ExtEntity>(e => true, null!));

        // Depth boundary 511 vs 513 on Binary, New, NewArray, Invocation, Conditional, Select
        Expression WrapUnaryNot(Expression inner, int levels)
        {
            var cur = inner;
            for (int i = 0; i < levels; i++)
            {
                cur = Expression.Not(cur);
            }

            return cur;
        }

        // Default(struct) vs Default(int?) vs Default(string)
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.AndAlso(
                Expression.Equal(Expression.Property(Expression.Default(typeof(ExtPoint)), nameof(ExtPoint.A)), Expression.Constant(0)),
                Expression.AndAlso(
                    Expression.Equal(Expression.Default(typeof(int?)), Expression.Constant(null, typeof(int?))),
                    Expression.Equal(Expression.Default(typeof(string)), Expression.Constant(null, typeof(string))))),
            p), entity).Should().BeTrue();

        // Unary Not depth 504..513 inside 8MB stack thread so instrumented Debug Stryker runs never StackOverflow
        static void RunOnLargeStack(Action action)
        {
            ExceptionDispatchInfo? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
            }, 8 * 1024 * 1024);
            thread.Start();
            thread.Join();
            failure?.Throw();
        }

        RunOnLargeStack(() =>
        {
            var binAt511 = Expression.Lambda<Func<ExtEntity, bool>>(
                WrapUnaryNot(Expression.Equal(Expression.Property(p, nameof(ExtEntity.IntVal)), Expression.Constant(10)), 506), p);
            ExpressionInterpreter.Evaluate(binAt511, entity).Should().BeTrue();

            var newAt511 = Expression.Lambda<Func<ExtEntity, bool>>(
                WrapUnaryNot(Expression.Equal(Expression.Property(Expression.New(typeof(ExtPoint)), nameof(ExtPoint.A)), Expression.Constant(0)), 504), p);
            ExpressionInterpreter.Evaluate(newAt511, entity).Should().BeTrue();

            var arrAt511 = Expression.Lambda<Func<ExtEntity, bool>>(
                WrapUnaryNot(Expression.Equal(Expression.ArrayLength(Expression.NewArrayInit(typeof(object), Expression.Constant("x"), Expression.Constant("y"))), Expression.Constant(2)), 504), p);
            ExpressionInterpreter.Evaluate(arrAt511, entity).Should().BeTrue();

            var innerLambda = Expression.Lambda<Func<int, bool>>(Expression.Equal(Expression.Parameter(typeof(int), "z"), Expression.Constant(1)), Expression.Parameter(typeof(int), "z"));
            var invParam = innerLambda.Parameters[0];
            var invLambda = Expression.Lambda<Func<int, bool>>(Expression.Equal(invParam, Expression.Constant(1)), invParam);
            var invAt511 = Expression.Lambda<Func<ExtEntity, bool>>(
                WrapUnaryNot(Expression.Invoke(invLambda, Expression.Constant(1)), 504), p);
            ExpressionInterpreter.Evaluate(invAt511, entity).Should().BeTrue();

            var binOver = Expression.Lambda<Func<ExtEntity, bool>>(
                WrapUnaryNot(Expression.Equal(Expression.Property(p, nameof(ExtEntity.IntVal)), Expression.Constant(10)), 513), p);
            Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(binOver, entity));
        });

        // Member: Nullable.Value null throws, Nullable.HasValue/Value non-null, null target MemberAccess throws NRE
        var entNull = new ExtEntity { NullableInt = null, Name = null! };
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => e.NullableInt!.Value == 0, entNull))
            .Message.Should().Contain("Nullable object must have a value");
        Assert.Throws<NullReferenceException>(() => ExpressionInterpreter.Evaluate(e => ((ExtEntity)null!).Name == "x", entity))
            .Message.Should().Contain("Name");
        Assert.Throws<NullReferenceException>(() => ExpressionInterpreter.Evaluate(e => e.Name.Trim() == "x", entNull))
            .Message.Should().Contain("Trim");
        ExpressionInterpreter.Evaluate(e => e.NullableInt.HasValue && e.NullableInt!.Value == 5, entity).Should().BeTrue();

        // 3-valued And / Or / ExclusiveOr on bool?
        bool? tB = true, fB = false, nB = null;
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.AndAlso(
                Expression.Equal(Expression.And(Expression.Constant(nB, typeof(bool?)), Expression.Constant(tB, typeof(bool?))), Expression.Constant(null, typeof(bool?))),
                Expression.AndAlso(
                    Expression.Equal(Expression.And(Expression.Constant(tB, typeof(bool?)), Expression.Constant(nB, typeof(bool?))), Expression.Constant(null, typeof(bool?))),
                    Expression.AndAlso(
                        Expression.Equal(Expression.And(Expression.Constant(tB, typeof(bool?)), Expression.Constant(tB, typeof(bool?))), Expression.Constant((bool?)true, typeof(bool?))),
                        Expression.AndAlso(
                            Expression.Equal(Expression.Or(Expression.Constant(nB, typeof(bool?)), Expression.Constant(fB, typeof(bool?))), Expression.Constant(null, typeof(bool?))),
                            Expression.AndAlso(
                                Expression.Equal(Expression.Or(Expression.Constant(fB, typeof(bool?)), Expression.Constant(nB, typeof(bool?))), Expression.Constant(null, typeof(bool?))),
                                Expression.AndAlso(
                                    Expression.Equal(Expression.Or(Expression.Constant(fB, typeof(bool?)), Expression.Constant(fB, typeof(bool?))), Expression.Constant((bool?)false, typeof(bool?))),
                                    Expression.AndAlso(
                                        Expression.Equal(Expression.ExclusiveOr(Expression.Constant(tB, typeof(bool?)), Expression.Constant(nB, typeof(bool?))), Expression.Constant(null, typeof(bool?))),
                                        Expression.AndAlso(
                                            Expression.Equal(Expression.ExclusiveOr(Expression.Constant(nB, typeof(bool?)), Expression.Constant(fB, typeof(bool?))), Expression.Constant(null, typeof(bool?))),
                                            Expression.AndAlso(
                                                Expression.Equal(Expression.ExclusiveOr(Expression.Constant(tB, typeof(bool?)), Expression.Constant(tB, typeof(bool?))), Expression.Constant((bool?)false, typeof(bool?))),
                                                Expression.Equal(Expression.ExclusiveOr(Expression.Constant(tB, typeof(bool?)), Expression.Constant(fB, typeof(bool?))), Expression.Constant((bool?)true, typeof(bool?)))))))))))),
            p), entity).Should().BeTrue();

        // Lifted custom operators (+, -, ==, !=, <, <=, >, >=) on Nullable<ExtCustomNum>
        ExtCustomNum? cNull = null;
        ExtCustomNum? cNull2 = null;
        ExtCustomNum? cVal = new ExtCustomNum(7);
        ExpressionInterpreter.Evaluate(e =>
            (cNull + cVal) == null && (cVal + cNull) == null && (cVal + cVal) == new ExtCustomNum(14) &&
            (-cNull) == null && (-cVal) == new ExtCustomNum(-7) &&
            (cNull == cNull2) && !(cNull == cVal) && !(cVal == cNull) &&
            !(cNull != cNull2) && (cNull != cVal) && (cVal != cNull) &&
            !(cNull < cVal) && !(cVal < cNull) && !(cNull <= cVal) && !(cNull > cVal) && !(cNull >= cVal),
            entity).Should().BeTrue();

        // Lifted non-custom null binary: (int?)null + (int?)5 == null, (int?)null < 5 == false, (int?)null == (int?)null
        int? nI = null;
        ExpressionInterpreter.Evaluate(e =>
            (nI + 5) == null && (5 + nI) == null && (nI == null) && !(nI < 5) && !(nI <= 5) && !(nI > 5) && !(nI >= 5),
            entity).Should().BeTrue();

        // Double / Float comparisons (-0.0 == +0.0, exact boundary >/< vs >=/<=, + - * / %)
        double negZeroD = -0.0;
        double posZeroD = +0.0;
        float negZeroF = -0.0f;
        float posZeroF = +0.0f;
        ExpressionInterpreter.Evaluate(e =>
            Equals(negZeroD, posZeroD) && (negZeroD == posZeroD) && (negZeroF == posZeroF) &&
            !(e.DoubleVal > 10.0) && (e.DoubleVal > 5.0) && !(e.DoubleVal < 10.0) && (e.DoubleVal < 15.0) &&
            (e.DoubleVal + 2.0 == 12.0) && (e.DoubleVal - 2.0 == 8.0) && (e.DoubleVal * 2.0 == 20.0) && (e.DoubleVal / 2.0 == 5.0) && (e.DoubleVal % 3.0 == 1.0) &&
            !(e.FloatVal > 10.0f) && (e.FloatVal > 5.0f) && !(e.FloatVal < 10.0f) && (e.FloatVal < 15.0f) &&
            (e.FloatVal + 2.0f == 12.0f) && (e.FloatVal - 2.0f == 8.0f) && (e.FloatVal * 2.0f == 20.0f) && (e.FloatVal / 2.0f == 5.0f) && (e.FloatVal % 3.0f == 1.0f),
            entity).Should().BeTrue();

        // Int / Long arithmetic, shifts, checked subtract/multiply overflow, unsupported byte + byte
        int intMin = int.MinValue;
        int intMax = int.MaxValue;
        long longMin = long.MinValue;
        long longMax = long.MaxValue;
        ExpressionInterpreter.Evaluate(e =>
            (e.IntVal + 3 == 13) && (e.IntVal - 3 == 7) && (e.IntVal * 3 == 30) && (e.IntVal / 2 == 5) && (e.IntVal >> 1 == 5) &&
            (e.LongVal - 5L == 15L) && (e.LongVal * 2L == 40L) && (e.LongVal >> 2 == 5L),
            entity).Should().BeTrue();

        Assert.Throws<OverflowException>(() => ExpressionInterpreter.Evaluate(e => checked(intMin - e.IntVal) == 0, entity));
        Assert.Throws<OverflowException>(() => ExpressionInterpreter.Evaluate(e => checked(intMax * e.IntVal) == 0, entity));
        Assert.Throws<OverflowException>(() => ExpressionInterpreter.Evaluate(e => checked(longMin - e.LongVal) == 0, entity));
        Assert.Throws<OverflowException>(() => ExpressionInterpreter.Evaluate(e => checked(longMax * e.LongVal) == 0, entity));
        Assert.Throws<NotSupportedException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.Add(Expression.Constant((short)1), Expression.Constant((short)2)), Expression.Constant((short)3)), p), entity));

        // Unary: UnaryPlus, lifted/unlifted Not, OnesComplement null throws, Negate null throws, NegateChecked short/sbyte/decimal, Convert enum & ConvertChecked overflow
        short sMin = short.MinValue;
        sbyte sbMin = sbyte.MinValue;
        Assert.Throws<OverflowException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.NegateChecked(Expression.Constant(sMin)), Expression.Constant((short)0)), p), entity));
        _ = sbMin;
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.Not(Expression.Constant(5)), Expression.Constant(~5)), p), entity).Should().BeTrue();

        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.AndAlso(
                Expression.Equal(Expression.Not(Expression.Constant((bool?)null, typeof(bool?))), Expression.Constant((bool?)null, typeof(bool?))),
                Expression.AndAlso(
                    Expression.Equal(Expression.Negate(Expression.Constant((int?)null, typeof(int?))), Expression.Constant((int?)null, typeof(int?))),
                    Expression.AndAlso(
                        Expression.Equal(Expression.OnesComplement(Expression.Constant((int?)null, typeof(int?))), Expression.Constant((int?)null, typeof(int?))),
                        Expression.AndAlso(
                            Expression.Equal(Expression.Negate(Expression.Constant(5m)), Expression.Constant(-5m)),
                            Expression.AndAlso(
                                Expression.Equal(Expression.UnaryPlus(Expression.Constant(7)), Expression.Constant(7)),
                                Expression.Equal(Expression.Convert(Expression.Constant(2), typeof(ExtColor)), Expression.Constant(ExtColor.Green))))))),
            p), entity).Should().BeTrue();
        Assert.Throws<OverflowException>(() => ExpressionInterpreter.Evaluate(e => checked((int)longMax) == 0, entity));

        // Null delegate invoke throws NRE; Nullable<int> null instance methods (.GetValueOrDefault, .ToString, .Equals, .GetHashCode)
        Func<int>? nullDel = null;
        Assert.Throws<NullReferenceException>(() => ExpressionInterpreter.Evaluate(e => nullDel!() == 0, entity));
        ExpressionInterpreter.Evaluate(e =>
            nI.GetValueOrDefault() == 0 && nI.GetValueOrDefault(99) == 99 &&
            nI.ToString() == string.Empty && nI.Equals(null) && !nI.Equals(5) && nI.GetHashCode() == 0,
            entity).Should().BeTrue();

        // LINQ: InterpretedSequence Contains(true/false), First(empty), Single(empty/multiple), SingleOrDefault(empty ref/value)
        ExpressionInterpreter.Evaluate(e =>
            e.Numbers.Where(x => x > 0).Contains(2) &&
            !e.Numbers.Where(x => x > 0).Contains(99) &&
            e.Numbers.Where(x => x > 99).SingleOrDefault() == 0 &&
            e.Words.Where(w => w == "z").SingleOrDefault() == null &&
            MemoryExtensions.Contains((ReadOnlySpan<int>)e.IntArr, 3) &&
            !MemoryExtensions.Contains((ReadOnlySpan<int>)e.IntArr, 99),
            entity).Should().BeTrue();
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => e.Numbers.Where(x => x > 99).First() == 0, entity))
            .Message.Should().Contain("no matching");
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => e.Numbers.Where(x => x > 0).Single() == 0, entity))
            .Message.Should().Contain("more than one");
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(e => e.Numbers.Where(x => x > 99).Single() == 0, entity))
            .Message.Should().Contain("no matching");
        Assert.Throws<ArgumentNullException>(() => ExpressionInterpreter.Evaluate(e => ((IEnumerable<int>)null!).Any(x => x > 0), entity));

        // Security: CoreLib blocked method
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.Call(typeof(GC).GetMethod(nameof(GC.GetTotalMemory), [typeof(bool)])!, Expression.Constant(false)), Expression.Constant(0L)), p), entity))
            .Message.Should().Contain("security");
    }

    [Fact]
    public void ExpressionPipeline_HasherComparerCacheSimplifierComposerAndSpecs_KillAllMutants()
    {
        // 1. ExpressionHasher inequality checks (kills all Statement mutation:; in ExpressionHasher)
        var pe = Expression.Parameter(typeof(ExtEntity), "e");
        var ubA = Expression.Parameter(typeof(int), "ua");
        var ubB = Expression.Parameter(typeof(int), "ub");
        Expression<Func<int, int, int>> hBoundFirst = (a, b) => a;
        Expression<Func<int, int, int>> hBoundSecond = (a, b) => b;
        Expression<Func<int, int>> hIntLam = a => a;
        Expression<Func<long, long>> hLongLam = a => a;
        var addExpr = Expression.Add(Expression.Property(pe, nameof(ExtEntity.IntVal)), Expression.Constant(1));
        var subExpr = Expression.Subtract(Expression.Property(pe, nameof(ExtEntity.IntVal)), Expression.Constant(1));
        var call1 = Expression.Call(typeof(CoreExtendedMutationCoverageTests).GetMethod(nameof(HelperMethodOne), BindingFlags.NonPublic | BindingFlags.Static)!, Expression.Constant(1));
        var call2 = Expression.Call(typeof(CoreExtendedMutationCoverageTests).GetMethod(nameof(HelperMethodTwo), BindingFlags.NonPublic | BindingFlags.Static)!, Expression.Constant(1));

        ExpressionHasher.ComputeHash(Expression.Constant(1)).Should().NotBe(ExpressionHasher.ComputeHash(Expression.Constant(1L)));
        ExpressionHasher.ComputeHash(addExpr).Should().NotBe(ExpressionHasher.ComputeHash(subExpr));
        ExpressionHasher.ComputeHash(hIntLam).Should().NotBe(ExpressionHasher.ComputeHash(hLongLam));
        ExpressionHasher.ComputeHash(hIntLam).Should().NotBe(ExpressionHasher.ComputeHash(hBoundFirst));
        ExpressionHasher.ComputeHash(hBoundFirst).Should().NotBe(ExpressionHasher.ComputeHash(hBoundSecond));
        ExpressionHasher.ComputeHash(ubA).Should().NotBe(ExpressionHasher.ComputeHash(ubB));
        ExpressionHasher.ComputeHash(Expression.Property(pe, nameof(ExtEntity.IntVal)))
            .Should().NotBe(ExpressionHasher.ComputeHash(Expression.Property(pe, nameof(ExtEntity.LongVal))));
        ExpressionHasher.ComputeHash(call1).Should().NotBe(ExpressionHasher.ComputeHash(call2));
        ExpressionHasher.ComputeHash(Expression.Constant(new TwoFieldStruct(1, 2)))
            .Should().NotBe(ExpressionHasher.ComputeHash(Expression.Constant(new TwoFieldStruct(1, 3))));

        // ExpressionEqualityComparer mismatches (null vs value, bound vs unbound, field structs)
        var eq = ExpressionEqualityComparer.Default;
        eq.Equals(Expression.Constant(null, typeof(string)), Expression.Constant("a")).Should().BeFalse();
        eq.Equals(Expression.Constant("a"), Expression.Constant(null, typeof(string))).Should().BeFalse();
        eq.Equals(Expression.Constant(new TwoFieldStruct(1, 2)), Expression.Constant(new TwoFieldStruct(1, 2))).Should().BeTrue();
        eq.Equals(Expression.Constant(new TwoFieldStruct(1, 2)), Expression.Constant(new TwoFieldStruct(1, 3))).Should().BeFalse();
        eq.Equals(Expression.Lambda(ubA, pe), Expression.Lambda(Expression.Property(pe, nameof(ExtEntity.IntVal)), pe)).Should().BeFalse();
        eq.Equals(Expression.Lambda(ubA, pe), Expression.Lambda(pe, pe)).Should().BeFalse();

        // 2. ExpressionSimplifier: memoized shared DAG at depth > 4, depth 508 vs 512 limit, IsPure depth 32 vs 33 (large stack for Stryker instrumentation)
        Expression sharedLeaf = Expression.Equal(Expression.Property(pe, nameof(ExtEntity.IntVal)), Expression.Constant(5));
        Expression dag = sharedLeaf;
        for (int i = 0; i < 36; i++)
        {
            dag = Expression.AndAlso(dag, dag);
        }

        var dagLambda = Expression.Lambda<Func<ExtEntity, bool>>(dag, pe);
        var simplifiedDag = ExpressionSimplifier.Simplify(dagLambda);
        simplifiedDag.Should().NotBeNull();

        Expression BuildNotChain(int count)
        {
            Expression n = Expression.Property(pe, nameof(ExtEntity.IntVal));
            Expression cmp = Expression.Equal(n, Expression.Constant(1));
            for (int i = 0; i < count; i++)
            {
                cmp = Expression.Not(cmp);
            }

            return cmp;
        }

        ExceptionDispatchInfo? simpErr = null;
        var simpThread = new Thread(() =>
        {
            try
            {
                ExpressionSimplifier.Simplify(Expression.Lambda<Func<ExtEntity, bool>>(BuildNotChain(505), pe)).Should().NotBeNull();
                Assert.Throws<InvalidOperationException>(() => ExpressionSimplifier.Simplify(Expression.Lambda<Func<ExtEntity, bool>>(BuildNotChain(513), pe)));
            }
            catch (Exception ex)
            {
                simpErr = ExceptionDispatchInfo.Capture(ex);
            }
        }, 8 * 1024 * 1024);
        simpThread.Start();
        simpThread.Join();
        simpErr?.Throw();

        // IsPureAndExceptionFree depth == 32 vs > 32 + parameter/constant FieldInfo nodes
        var fieldHolder = new PlainConfig { Val = 1 };
        Expression pureFieldLeft = Expression.Equal(
            Expression.Field(pe, nameof(ExtEntity.PublicField)),
            Expression.Field(Expression.Constant(new HolderSpec(1)), nameof(HolderSpec.A)));
        Expression pure31 = pureFieldLeft;
        for (int i = 0; i < 30; i++) pure31 = Expression.AndAlso(pure31, pureFieldLeft);
        var folded31 = ExpressionSimplifier.Simplify(Expression.Lambda<Func<ExtEntity, bool>>(Expression.AndAlso(pure31, Expression.Constant(false)), pe));
        folded31.Body.Should().BeOfType<ConstantExpression>().Which.Value.Should().Be(false);

        Expression pure33 = pureFieldLeft;
        for (int i = 0; i < 32; i++) pure33 = Expression.AndAlso(pure33, pureFieldLeft);
        var kept33 = ExpressionSimplifier.Simplify(Expression.Lambda<Func<ExtEntity, bool>>(Expression.AndAlso(pure33, Expression.Constant(false)), pe));
        kept33.Body.NodeType.Should().Be(ExpressionType.AndAlso);

        // 4. ExpressionComposer & NegatedSpecification exact depth 64 boundary
        Expression<Func<ExtEntity, bool>> BuildComposerDepth(int count)
        {
            Expression node = Expression.Equal(Expression.Property(pe, nameof(ExtEntity.IntVal)), Expression.Constant(1));
            for (int i = 0; i < count; i++) node = Expression.Not(node);
            return Expression.Lambda<Func<ExtEntity, bool>>(node, pe);
        }

        // IntVal (Property(Parameter) -> 2) + Equal -> 3; +60 Nots -> body depth 63 (1+63=64 ok), +61 Nots -> body depth 64 (1+64=65 throws)
        var d63 = BuildComposerDepth(61);
        var d64 = BuildComposerDepth(62);
        var d1 = BuildComposerDepth(0);
        ExpressionComposer.And(d63, d1).Should().NotBeNull();
        ExpressionComposer.Or(d63, d1).Should().NotBeNull();
        ExpressionComposer.Not(d63).Should().NotBeNull();
        Assert.Throws<InvalidOperationException>(() => ExpressionComposer.And(d64, d1)).Message.Should().Contain("64");
        Assert.Throws<InvalidOperationException>(() => ExpressionComposer.Or(d64, d1)).Message.Should().Contain("64");
        Assert.Throws<InvalidOperationException>(() => ExpressionComposer.Not(d64)).Message.Should().Contain("64");

        Specification<ExtEntity> deepComp = Spec.For(d1);
        for (int i = 0; i < 60; i++) deepComp = deepComp & Spec.For<ExtEntity>(e => e.IntVal == i + 2);
        var negOk = !deepComp;
        negOk.ToExpression().Should().NotBeNull();
        Specification<ExtEntity> deepComp64 = deepComp & Spec.For<ExtEntity>(e => e.IntVal == 997) & Spec.For<ExtEntity>(e => e.IntVal == 998) & Spec.For<ExtEntity>(e => e.IntVal == 999);
        var neg65 = !deepComp64;
        Assert.Throws<InvalidOperationException>(() => neg65.ToExpression());

        // 5. Specification<T> ISpecification<T>.And / Or & CompositeSpecification null guard & QuerySpecExtensions 2+ criteria
        var baseSpec = Spec.For<ExtEntity>(e => e.IntVal > 0);
        var otherSpec = Spec.For<ExtEntity>(e => e.IntVal < 100);
        var exprOnly = new ExprOnlySpec(e => e.LongVal > 0);
        ISpecification<ExtEntity> iBase = baseSpec;
        iBase.And(otherSpec).Should().BeOfType<CompositeSpecification<ExtEntity>>();
        iBase.And(exprOnly).Should().BeOfType<CompositeSpecification<ExtEntity>>();
        iBase.Or(otherSpec).Should().BeOfType<CompositeSpecification<ExtEntity>>();
        iBase.Or(exprOnly).Should().BeOfType<CompositeSpecification<ExtEntity>>();
        var comp = baseSpec.And(otherSpec);
        Assert.Throws<ArgumentNullException>(() => comp.IsSatisfiedBy(null!));

        var qsp1 = QuerySpec<ExtEntity, int>.Empty.Where(e => e.IntVal == 10);
        var qsp2 = QuerySpec<ExtEntity, int>.Empty.Where(e => e.IntVal == 10).Where(e => e.LongVal == 20L);
        qsp1.BuildCombinedPredicate().Should().BeSameAs(qsp1.Criteria[0]);
        qsp2.BuildCombinedPredicate().Should().NotBeNull();

        // 6. ClosureConstantExtractor enum conversion & PlainConfig non-extraction
        int enumNum = 2;
        var entMatch = new ExtEntity { IntVal = 10, LongVal = 20L, NullableEnum = ExtColor.Green };
        Expression<Func<ExtEntity, bool>> capEnumExpr = e => e.NullableEnum == (ExtColor)enumNum;
        var extractedEnum = (Expression<Func<ExtEntity, bool>>)ClosureConstantExtractor.Extract(capEnumExpr);
        extractedEnum.Compile()(entMatch).Should().BeTrue();
        var plainCfg = new PlainConfig { Val = 42 };
        Expression<Func<PlainConfig, bool>> plainExpr = c => c.Val == 42;
        ClosureConstantExtractor.Extract(plainExpr).Should().BeSameAs(plainExpr);
    }

    private static class CustomLinqHelper
    {
        public static bool Any(IEnumerable<int> items, Func<int, bool> predicate) => false;
    }

    private static int FakeAbs(int v) => v < 0 ? -v : v;

    [Fact]
    public void Core_RemainingPrecisionKills_AllEngines()
    {
        var p = Expression.Parameter(typeof(ExtEntity), "e");
        var entity = new ExtEntity
        {
            IntVal = -16,
            LongVal = -16L,
            ShortVal = 5,
            Numbers = [1, 2, 3],
            IntArr = [1, 2, 3],
            Words = ["a", "b"]
        };

        // 1. ExpressionInterpreter.Evaluate increments specification.evaluated metric
        long evalCount = 0;
        using (var ml = new MeterListener())
        {
            ml.InstrumentPublished = (inst, l) =>
            {
                if (inst.Meter.Name == SpecificationDiagnostics.MeterName) l.EnableMeasurementEvents(inst);
            };
            ml.SetMeasurementEventCallback<long>((inst, val, _, _) =>
            {
                if (inst.Name == "specification.evaluated") Interlocked.Add(ref evalCount, val);
            });
            ml.Start();
            long before = Volatile.Read(ref evalCount);
            ExpressionInterpreter.Evaluate(e => e.IntVal < 0, entity).Should().BeTrue();
            Volatile.Read(ref evalCount).Should().BeGreaterThan(before);
        }

        // 2. Exact depth 512 -> 513 per AST node (Binary, New, NewArray, Invocation, Conditional, Select, MemoryExtensions.Contains)
        static Expression WrapNot(Expression inner, int n)
        {
            var cur = inner;
            for (int i = 0; i < n; i++) cur = Expression.Not(cur);
            return cur;
        }

        static void RunBigStack(Action action)
        {
            ExceptionDispatchInfo? err = null;
            var t = new Thread(() =>
            {
                try { action(); }
                catch (Exception ex) { err = ExceptionDispatchInfo.Capture(ex); }
            }, 8 * 1024 * 1024);
            t.Start();
            t.Join();
            err?.Throw();
        }

        RunBigStack(() =>
        {
            // Binary at depth 511 -> child at 512 (Constant ok); Binary at depth 512 -> child Equal? No, wrap Equal so Binary is at depth 512 -> operand is at 513!
            // WrapNot(511) puts inner node at depth 511 -> child at 512 -> grandchild at 513!
            // Wait: if inner node ITSELF has depth 512, inner node passes <= 512 check, and its CHILD (at 512 + 1 = 513) throws!
            var binAt512 = Expression.Lambda<Func<ExtEntity, bool>>(
                WrapNot(Expression.Equal(Expression.Constant(1), Expression.Constant(1)), 512), p);
            Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(binAt512, entity));

            var condAt512 = Expression.Lambda<Func<ExtEntity, bool>>(
                WrapNot(Expression.Condition(Expression.Constant(true), Expression.Constant(true), Expression.Constant(false)), 512), p);
            Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(condAt512, entity));

            var simpleLam = Expression.Lambda<Func<bool>>(Expression.Constant(true));
            var invAt512 = Expression.Lambda<Func<ExtEntity, bool>>(
                WrapNot(Expression.Invoke(simpleLam), 512), p);
            Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(invAt512, entity));

            var newAt511 = Expression.Lambda<Func<ExtEntity, bool>>(
                WrapNot(Expression.Equal(Expression.Property(Expression.New(typeof(ExtCustomNum).GetConstructor([typeof(int)])!, Expression.Constant(1)), nameof(ExtCustomNum.Value)), Expression.Constant(1)), 510), p);
            Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(newAt511, entity));

            var arrAt510 = Expression.Lambda<Func<ExtEntity, bool>>(
                WrapNot(Expression.Equal(Expression.ArrayLength(Expression.NewArrayInit(typeof(int), Expression.Constant(1))), Expression.Constant(1)), 510), p);
            Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(arrAt510, entity));

            var memContains2 = typeof(MemoryExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .First(m => m.IsGenericMethodDefinition && m.Name == nameof(MemoryExtensions.Contains) && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>))
                .MakeGenericMethod(typeof(int));
            var roImplicit = typeof(ReadOnlySpan<int>).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .First(m => m.Name == "op_Implicit" && m.GetParameters()[0].ParameterType == typeof(int[]));
            var spanAt512 = Expression.Lambda<Func<ExtEntity, bool>>(
                WrapNot(Expression.Call(memContains2, Expression.Call(roImplicit, Expression.Property(p, nameof(ExtEntity.IntArr))), Expression.Constant(1)), 512), p);
            Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(spanAt512, entity));

            // Select at depth 511 -> inner lambda body (x + 1) reaches depth 513!
            var selectCall = typeof(Enumerable).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .First(m => m.Name == nameof(Enumerable.Select) && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType.GetGenericArguments().Length == 2)
                .MakeGenericMethod(typeof(int), typeof(int));
            var xSel = Expression.Parameter(typeof(int), "xs");
            var anyNoPred = typeof(Enumerable).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .First(m => m.Name == nameof(Enumerable.Any) && m.GetParameters().Length == 1)
                .MakeGenericMethod(typeof(int));
            var selDeep = Expression.Lambda<Func<ExtEntity, bool>>(
                WrapNot(
                    Expression.Call(anyNoPred, Expression.Call(selectCall, Expression.Property(p, nameof(ExtEntity.Numbers)), Expression.Lambda<Func<int, int>>(Expression.Add(xSel, Expression.Constant(1)), xSel))),
                    510),
                p);
            Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(selDeep, entity));

            // ExpressionSimplifier exact _depth == 512 throws vs 511 ok
            Expression sChain = Expression.Equal(Expression.Property(p, nameof(ExtEntity.IntVal)), Expression.Constant(1));
            for (int i = 0; i < 509; i++) sChain = Expression.Not(sChain);
            Assert.Throws<InvalidOperationException>(() => ExpressionSimplifier.Simplify(Expression.Lambda<Func<ExtEntity, bool>>(sChain, p)));
        });

        // 3. Signed negative shifts (>> vs >>>) and unchecked min-value unary Negate (int, long, short)
        int minI = int.MinValue;
        long minL = long.MinValue;
        short minS = short.MinValue;
        ExpressionInterpreter.Evaluate(e =>
            (e.IntVal >> 1) == -8 && (e.LongVal >> 1) == -8L,
            entity).Should().BeTrue();
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.AndAlso(
                Expression.Equal(Expression.Negate(Expression.Constant(minI)), Expression.Constant(minI)),
                Expression.AndAlso(
                    Expression.Equal(Expression.Negate(Expression.Constant(minL)), Expression.Constant(minL)),
                    Expression.Equal(Expression.Negate(Expression.Constant(minS)), Expression.Constant(minS)))),
            p), entity).Should().BeTrue();

        // 4. Security blocks: unsafe Binary Method, unsafe Unary Method, unsafe Constructor (MemoryStream), Console / System.Uri / Microsoft
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(
                Expression.MakeBinary(ExpressionType.Add, Expression.Constant("a"), Expression.Constant("b"), false, typeof(System.IO.Path).GetMethod(nameof(System.IO.Path.Combine), [typeof(string), typeof(string)])),
                Expression.Constant("ab")),
            p), entity)).Message.Should().Contain("security");

        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(
                Expression.MakeUnary(ExpressionType.Negate, Expression.Constant("a.txt"), typeof(string), typeof(System.IO.Path).GetMethod(nameof(System.IO.Path.GetFileName), [typeof(string)])),
                Expression.Constant("a.txt")),
            p), entity)).Message.Should().Contain("security");

        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.NotEqual(Expression.New(typeof(System.IO.MemoryStream).GetConstructor(Type.EmptyTypes)!), Expression.Constant(null, typeof(System.IO.MemoryStream))),
            p), entity)).Message.Should().Contain("security");

        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.NotEqual(Expression.Call(typeof(Uri).GetMethod(nameof(Uri.IsWellFormedUriString), [typeof(string), typeof(UriKind)])!, Expression.Constant("https://a"), Expression.Constant(UriKind.Absolute)), Expression.Constant(false)),
            p), entity)).Message.Should().Contain("security");

        // 5. LINQ operators: All returning false, Take fallback, 2-param Where/Select, CustomLinqHelper.Any, InterpretedSequence Count/LongCount
        var qNums = entity.Numbers.AsQueryable();
        var anyNonLinq = typeof(CustomLinqHelper).GetMethod(nameof(CustomLinqHelper.Any), BindingFlags.Public | BindingFlags.Static)!;
        ExpressionInterpreter.Evaluate(e =>
            !qNums.All(x => x < 2) &&
            qNums.Take(2).Count() == 2 &&
            e.Numbers.Where(x => x > 0).Count() == 3 &&
            e.Numbers.Where(x => x > 0).LongCount() == 3L,
            entity).Should().BeTrue();
        Assert.Throws<NotSupportedException>(() => ExpressionInterpreter.Evaluate(e => e.Numbers.Where((x, idx) => x > idx).Count() == 3, entity));
        Assert.Throws<NotSupportedException>(() => ExpressionInterpreter.Evaluate(e => e.Numbers.Select((x, idx) => x + idx).First() == 1, entity));
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Not(Expression.Call(anyNonLinq, Expression.Property(p, nameof(ExtEntity.Numbers)), Expression.Constant((Func<int, bool>)(x => x > 0)))),
            p), entity).Should().BeTrue();

        // 6. ExpressionComposer: null guards, empty/single AndAll/OrAny, dedup, deep Binary/Conditional/MethodCall at depth 64
        Assert.Throws<ArgumentNullException>(() => ExpressionComposer.Or<ExtEntity>(null!, e => true));
        Assert.Throws<ArgumentNullException>(() => ExpressionComposer.Or<ExtEntity>(e => true, null!));
        Assert.Throws<ArgumentNullException>(() => ExpressionComposer.Not<ExtEntity>(null!));
        Assert.Throws<ArgumentException>(() => ExpressionComposer.AndAll<ExtEntity>([])).Message.Should().Contain("At least one");
        Assert.Throws<ArgumentException>(() => ExpressionComposer.OrAny<ExtEntity>([])).Message.Should().Contain("At least one");
        Assert.Throws<ArgumentException>(() => ExpressionComposer.AndAll<ExtEntity>([e => true, null!])).Message.Should().Contain("null");
        Expression<Func<ExtEntity, bool>> singlePred = e => e.IntVal == 1;
        Expression<Func<ExtEntity, bool>> secondPred = e => e.IntVal == 2;
        Expression<Func<ExtEntity, bool>> thirdPred = e => e.IntVal == 3;
        ExpressionComposer.AndAll([singlePred]).Should().BeSameAs(singlePred);
        var deduped = ExpressionComposer.AndAll([singlePred, secondPred, singlePred, thirdPred]);
        deduped.Compile()(new ExtEntity { IntVal = 1 }).Should().BeFalse();

        // Deep MethodCall/Conditional/Binary in ExpressionComposer.GetDepth (64 boundary)
        var absM = typeof(CoreExtendedMutationCoverageTests).GetMethod(nameof(FakeAbs), BindingFlags.NonPublic | BindingFlags.Static)!;
        Expression callDepth = Expression.Property(p, nameof(ExtEntity.IntVal)); // depth 2
        for (int i = 0; i < 61; i++) callDepth = Expression.Call(absM, callDepth); // depth 62
        var callAt63 = Expression.Lambda<Func<ExtEntity, bool>>(Expression.Equal(callDepth, Expression.Constant(1)), p); // body 63, 1+63=64 ok
        var callAt64 = Expression.Lambda<Func<ExtEntity, bool>>(Expression.Not(callAt63.Body), p); // body 64, 1+64=65 throws
        ExpressionComposer.And(callAt63, singlePred).Should().NotBeNull();
        Assert.Throws<InvalidOperationException>(() => ExpressionComposer.And(callAt64, singlePred)).Message.Should().Contain("64");

        // 7. ExpressionDebugFormatter sibling _depth-- restoration (branch1 260 + branch2 260 < 512 total depth!)
        Expression sub1 = Expression.Property(p, nameof(ExtEntity.IntVal));
        Expression sub2 = Expression.Property(p, nameof(ExtEntity.LongVal));
        for (int i = 0; i < 260; i++) sub1 = Expression.Negate(sub1);
        for (int i = 0; i < 260; i++) sub2 = Expression.Negate(sub2);
        var sibExpr = Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.Convert(sub1, typeof(long)), sub2), p);
        ExpressionDebugFormatter.Format(sibExpr).Should().NotBeNullOrEmpty();

        // 8. ClosureConstantExtractor Convert.ChangeType path (captured int -> long property/const)
        object boxedInt = 77;
        Expression<Func<ExtEntity, bool>> changeTypeExpr = Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.Property(p, nameof(ExtEntity.LongVal)), Expression.Convert(Expression.Constant(boxedInt), typeof(long))),
            p);
        var extractedCt = (Expression<Func<ExtEntity, bool>>)ClosureConstantExtractor.Extract(changeTypeExpr);
        extractedCt.Compile()(new ExtEntity { LongVal = 77L }).Should().BeTrue();
    }

    [System.Runtime.CompilerServices.CompilerGenerated]
    private sealed class HashClosureA
    {
        public int Num;
        public string? Text;
        public Func<int>? Del;
        public HashNestedClosure? Inner;
    }

    [System.Runtime.CompilerServices.CompilerGenerated]
    private sealed class HashClosureB
    {
        public int Num;
        public string? Text;
        public Func<int>? Del;
        public HashNestedClosure? Inner;
    }

    [System.Runtime.CompilerServices.CompilerGenerated]
    private sealed class HashNestedClosure
    {
        public int Sub;
    }

    [System.Runtime.CompilerServices.CompilerGenerated]
    private sealed class ObjFieldClosure
    {
        public object? Box;
        public ObjFieldClosure? Nested;
    }

    private sealed class CompBox : IComparable
    {
        public int V;
        public CompBox(int v) => V = v;
        public int CompareTo(object? obj) => obj is CompBox b ? V.CompareTo(b.V) : 1;
        public override bool Equals(object? obj) => obj is CompBox b && V == b.V;
        public override int GetHashCode() => V;
    }

    [Fact]
    public void Core_HasherEqualityComposerAndInterpreterPrecision_KillAllMutants()
    {
        var p = Expression.Parameter(typeof(ExtEntity), "e");

        // 1. ExpressionHasher (kills all 16 surviving/uncovered hash differentiators)
        ExpressionHasher.ComputeHash(Expression.Constant(null, typeof(string)))
            .Should().NotBe(ExpressionHasher.ComputeHash(Expression.Constant("x", typeof(string))));

        var ca1 = new HashClosureA { Num = 1, Text = null, Del = () => 1, Inner = new HashNestedClosure { Sub = 10 } };
        var ca1SameExceptDel = new HashClosureA { Num = 1, Text = null, Del = () => 99, Inner = new HashNestedClosure { Sub = 10 } };
        var ca1WithText = new HashClosureA { Num = 1, Text = "hi", Del = () => 1, Inner = new HashNestedClosure { Sub = 10 } };
        var ca1DiffInner = new HashClosureA { Num = 1, Text = null, Del = () => 1, Inner = new HashNestedClosure { Sub = 20 } };
        var cb1 = new HashClosureB { Num = 1, Text = null, Del = () => 1, Inner = new HashNestedClosure { Sub = 10 } };
        ExpressionHasher.ComputeHash(Expression.Constant(ca1)).Should().Be(ExpressionHasher.ComputeHash(Expression.Constant(ca1SameExceptDel)));
        ExpressionHasher.ComputeHash(Expression.Constant(ca1)).Should().NotBe(ExpressionHasher.ComputeHash(Expression.Constant(ca1WithText)));
        ExpressionHasher.ComputeHash(Expression.Constant(ca1)).Should().NotBe(ExpressionHasher.ComputeHash(Expression.Constant(ca1DiffInner)));
        ExpressionHasher.ComputeHash(Expression.Constant(ca1)).Should().NotBe(ExpressionHasher.ComputeHash(Expression.Constant(cb1)));

        var hp0 = Expression.Parameter(typeof(int));
        var hp1 = Expression.Parameter(typeof(int));
        var hUb = Expression.Parameter(typeof(int));
        ExpressionHasher.ComputeHash(Expression.Lambda(Expression.Lambda(hUb, hp1), hp0))
            .Should().NotBe(ExpressionHasher.ComputeHash(Expression.Lambda(Expression.Lambda(hp1, hp1), hp0)));

        var pNullInt = Expression.Parameter(typeof(int?), "ni");
        var customBinMethod = typeof(CoreExtendedMutationCoverageTests).GetMethod(nameof(CustomBinAdd), BindingFlags.NonPublic | BindingFlags.Static)!;
        var customBin2Method = typeof(CoreExtendedMutationCoverageTests).GetMethod(nameof(CustomBinSub), BindingFlags.NonPublic | BindingFlags.Static)!;
        ExpressionHasher.ComputeHash(Expression.MakeBinary(ExpressionType.Equal, pNullInt, pNullInt, true, null))
            .Should().NotBe(ExpressionHasher.ComputeHash(Expression.MakeBinary(ExpressionType.Equal, pNullInt, pNullInt, false, null)));
        ExpressionHasher.ComputeHash(Expression.MakeBinary(ExpressionType.Add, pNullInt, pNullInt, false, customBinMethod))
            .Should().NotBe(ExpressionHasher.ComputeHash(Expression.MakeBinary(ExpressionType.Add, pNullInt, pNullInt, false, customBin2Method)));

        var uMethod1 = typeof(CoreExtendedMutationCoverageTests).GetMethod(nameof(FakeAbs), BindingFlags.NonPublic | BindingFlags.Static)!;
        var uMethod2 = typeof(CoreExtendedMutationCoverageTests).GetMethod(nameof(FakeNeg), BindingFlags.NonPublic | BindingFlags.Static)!;
        ExpressionHasher.ComputeHash(Expression.MakeUnary(ExpressionType.Negate, pNullInt, typeof(int?), uMethod1))
            .Should().NotBe(ExpressionHasher.ComputeHash(Expression.MakeUnary(ExpressionType.Negate, pNullInt, typeof(int?), uMethod2)));
        ExpressionHasher.ComputeHash(Expression.MakeUnary(ExpressionType.Negate, Expression.Constant(null, typeof(int?)), typeof(int?), uMethod1))
            .Should().NotBe(ExpressionHasher.ComputeHash(Expression.MakeUnary(ExpressionType.Negate, pNullInt, typeof(int?), uMethod1)));

        RunOnBigStack(() =>
        {
            Expression deepHash = Expression.Constant(1);
            for (int i = 0; i < 513; i++) deepHash = Expression.Negate(deepHash);
            Assert.Throws<InvalidOperationException>(() => ExpressionHasher.ComputeHash(deepHash));
        });

        // 2. ExpressionEqualityComparer (shadowed bindings, bound vs unbound, byref lambda, closure Box/Nested null equality)
        var eqCmp = ExpressionEqualityComparer.Default;
        var bx = Expression.Parameter(typeof(int), "x");
        var by = Expression.Parameter(typeof(int), "y");
        var ba = Expression.Parameter(typeof(int), "a");
        var bb = Expression.Parameter(typeof(int), "b");
        eqCmp.Equals(Expression.Lambda(Expression.Lambda(bx, by), bx), Expression.Lambda(Expression.Lambda(bb, ba), ba)).Should().BeFalse();
        eqCmp.Equals(Expression.Lambda(hUb, hp0), Expression.Lambda(ba, ba)).Should().BeFalse();
        eqCmp.Equals(Expression.Lambda(ba, ba), Expression.Lambda(hUb, hp0)).Should().BeFalse();
        eqCmp.Equals(
            Expression.Lambda(Expression.Constant(true), Expression.Parameter(typeof(int).MakeByRefType(), "r")),
            Expression.Lambda(Expression.Constant(true), Expression.Parameter(typeof(int), "r"))).Should().BeFalse();

        var oc1 = new ObjFieldClosure { Box = 1, Nested = new ObjFieldClosure { Box = 10 } };
        var oc1SameNull = new ObjFieldClosure { Box = null, Nested = null };
        var oc2SameNull = new ObjFieldClosure { Box = null, Nested = null };
        var ocDiffType = new ObjFieldClosure { Box = "1", Nested = new ObjFieldClosure { Box = 10 } };
        var ocDiffNested = new ObjFieldClosure { Box = 1, Nested = new ObjFieldClosure { Box = 20 } };
        eqCmp.Equals(Expression.Constant(oc1SameNull), Expression.Constant(oc2SameNull)).Should().BeTrue();
        eqCmp.Equals(Expression.Constant(oc1), Expression.Constant(ocDiffType)).Should().BeFalse();
        eqCmp.Equals(Expression.Constant(oc1), Expression.Constant(ocDiffNested)).Should().BeFalse();

        // 3. ExpressionComposer CombineMany (AndAll / OrAny) at depth 64 vs 65 + shared DAG memo + Binary/Unary/Lambda depth 64
        var singleP = Spec.For<ExtEntity>(e => e.IntVal == 1).ToExpression();
        var otherP = Spec.For<ExtEntity>(e => e.IntVal == 2).ToExpression();
        ExpressionComposer.OrAny([singleP]).Should().BeSameAs(singleP);

        var absM = typeof(CoreExtendedMutationCoverageTests).GetMethod(nameof(FakeAbs), BindingFlags.NonPublic | BindingFlags.Static)!;
        Expression d62 = Expression.Property(p, nameof(ExtEntity.IntVal)); // depth 1
        for (int i = 0; i < 61; i++) d62 = Expression.Call(absM, d62); // depth 62
        var pred63 = Expression.Lambda<Func<ExtEntity, bool>>(Expression.Equal(d62, Expression.Constant(1)), p); // body depth 63
        var pred64 = Expression.Lambda<Func<ExtEntity, bool>>(Expression.Not(pred63.Body), p); // body depth 64
        ExpressionComposer.AndAll([pred63, otherP]).Should().NotBeNull(); // body depth = 1 + 63 = 64 OK!
        Assert.Throws<InvalidOperationException>(() => ExpressionComposer.AndAll([pred64, otherP])).Message.Should().Contain("64");

        // Shared DAG expression in CombineMany triggers memoization in GetDepthCore
        Expression dag = Expression.Property(p, nameof(ExtEntity.IntVal));
        for (int i = 0; i < 62; i++) dag = Expression.Add(dag, dag);
        var dagPred = Expression.Lambda<Func<ExtEntity, bool>>(Expression.Equal(dag, Expression.Constant(1)), p);
        Assert.Throws<InvalidOperationException>(() => ExpressionComposer.AndAll([dagPred, otherP])).Message.Should().Contain("64");

        // 4. SpecificationCompanion & QuerySpecExtensions & ExpressionSimplifier & NegatedSpecification
        Specification.BitwiseAnd(Spec.For<ExtEntity>(e => e.IntVal == 1), Spec.For<ExtEntity>(e => e.IntVal == 2))
            .IsSatisfiedBy(new ExtEntity { IntVal = 1 }).Should().BeFalse();
        Specification.All(Spec.For<ExtEntity>(e => e.IntVal == 1), Spec.For<ExtEntity>(e => e.IntVal == 2))
            .IsSatisfiedBy(new ExtEntity { IntVal = 1 }).Should().BeFalse();

        var qProj = QuerySpec<ExtEntity, int>.Empty
            .Where(e => e.IntVal == 1)
            .Where(e => e.IntVal == 2);
        qProj.BuildCombinedPredicate()!.Compile()(new ExtEntity { IntVal = 1 }).Should().BeFalse();

        Assert.Throws<ArgumentNullException>(() => Spec.For<ExtEntity>(e => e.IntVal == 1).IsSatisfiedBy(null!));
        ISpecification<ExtEntity> sIf1 = Spec.For<ExtEntity>(e => e.IntVal == 1);
        ISpecification<ExtEntity> sIf2 = Spec.For<ExtEntity>(e => e.IntVal == 2);
        sIf1.And(sIf2).IsSatisfiedBy(new ExtEntity { IntVal = 1 }).Should().BeFalse();
        sIf1.Or(sIf2).IsSatisfiedBy(new ExtEntity { IntVal = 2 }).Should().BeTrue();

        var boolParam = Expression.Parameter(typeof(bool), "flag");
        var simpDirectParam = (LambdaExpression)ExpressionSimplifier.Simplify(
            Expression.Lambda<Func<bool, bool>>(Expression.AndAlso(Expression.Constant(false), boolParam), boolParam));
        ((ConstantExpression)simpDirectParam.Body).Value.Should().Be(false);

        Expression pure31 = Expression.Equal(Expression.Property(p, nameof(ExtEntity.IntVal)), Expression.Constant(1));
        for (int i = 0; i < 31; i++) pure31 = Expression.Not(pure31); // total nested Unary+Binary depth = 32 (allowed!)
        var simpAt32 = (LambdaExpression)ExpressionSimplifier.Simplify(
            Expression.Lambda<Func<ExtEntity, bool>>(Expression.AndAlso(Expression.Constant(false), pure31), p));
        simpAt32.Body.NodeType.Should().Be(ExpressionType.Constant);

        var sharedPure = Expression.Equal(Expression.Property(p, nameof(ExtEntity.IntVal)), Expression.Constant(1));
        Expression dagPure = sharedPure;
        for (int i = 0; i < 6; i++) dagPure = Expression.AndAlso(dagPure, dagPure);
        ExpressionSimplifier.Simplify(Expression.Lambda<Func<ExtEntity, bool>>(dagPure, p)).Should().NotBeNull();

        // 5. ExpressionInterpreter: decimal arithmetic, Condition(false), lifted null arithmetic, Nullable.HasValue/Value, checked Negate overflow, short/sbyte/decimal negate, ArrayLength(null), CompareValues & security messages
        var ent = new ExtEntity { IntVal = 10, DecVal = 10m, DoubleVal = 1.5, FloatVal = 1.5f, NullableInt = 5, Name = "ok" };
        ExpressionInterpreter.Evaluate(e =>
            e.DecVal + 3m == 13m &&
            e.DecVal - 3m == 7m &&
            e.DecVal * 3m == 30m &&
            e.DecVal / 2m == 5m &&
            e.DecVal % 3m == 1m &&
            e.DoubleVal != 2.5 &&
            e.FloatVal != 2.5f &&
            e.NullableInt.HasValue &&
            e.NullableInt.Value == 5,
            ent).Should().BeTrue();

        ExpressionInterpreter.Evaluate(e => !((int?)null).HasValue, ent).Should().BeTrue();
        Assert.Throws<InvalidOperationException>(() =>
            ExpressionInterpreter.Evaluate(e => ((int?)null)!.Value == 1, ent));

        // Condition(false) evaluates IfFalse
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(
                Expression.Condition(Expression.Constant(false), Expression.Constant(10), Expression.Constant(20)),
                Expression.Constant(20)),
            p), ent).Should().BeTrue();

        // Lifted null binary arithmetic returns null
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(
                Expression.MakeBinary(
                    ExpressionType.Add,
                    Expression.Constant(null, typeof(int?)),
                    Expression.Constant((int?)5, typeof(int?)),
                    liftToNull: true,
                    method: null),
                Expression.Constant(null, typeof(int?))),
            p), ent).Should().BeTrue();

        // CompareValues: equal operands on < (kills <= 0 at L460), != on primitives (kills L457), lifted null DateTime? comparisons (kills L407)
        DateTime? dtNull = null;
        DateTime? dtNow = DateTime.UtcNow;
        ExpressionInterpreter.Evaluate(e =>
            e.IntVal != 5 &&
            !(e.IntVal != 10) &&
            !(e.IntVal < 10) &&
            !(dtNull > dtNow) &&
            !(dtNull >= dtNow) &&
            !(dtNull < dtNow) &&
            !(dtNull <= dtNow),
            ent).Should().BeTrue();

        // Negate checked/unchecked variants + ArrayLength(null) + unbox null + disallowed System type
        Assert.Throws<OverflowException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.NegateChecked(Expression.Constant(int.MinValue)), Expression.Constant(0)), p), ent));
        Assert.Throws<OverflowException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.NegateChecked(Expression.Constant(short.MinValue)), Expression.Constant((short)0)), p), ent));

        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.AndAlso(
                Expression.Equal(Expression.Negate(Expression.Constant(1.5m)), Expression.Constant(-1.5m)),
                Expression.Equal(Expression.Negate(Expression.Constant((short)5)), Expression.Constant((short)-5))),
            p), ent).Should().BeTrue();

        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.AndAlso(
                Expression.Equal(Expression.Negate(Expression.Constant(null, typeof(int?))), Expression.Constant(null, typeof(int?))),
                Expression.Equal(Expression.OnesComplement(Expression.Constant(null, typeof(int?))), Expression.Constant(null, typeof(int?)))),
            p), ent).Should().BeTrue();

        Assert.Throws<NullReferenceException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.ArrayLength(Expression.Constant(null, typeof(int[]))), Expression.Constant(0)), p), ent))
            .Message.Should().Contain("null array");

        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.Convert(Expression.Constant(null, typeof(object)), typeof(int)), Expression.Constant(0)), p), ent))
            .Message.Should().Contain("Nullable object");

        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.NotEqual(
                Expression.Call(typeof(Environment).GetMethod(nameof(Environment.GetEnvironmentVariable), [typeof(string)])!, Expression.Constant("PATH")),
                Expression.Constant(null, typeof(string))),
            p), ent)).Message.Should().Contain("security");

        // 6. Final precision: Nullable<T> instance methods on null (Equals/GetHashCode/ToString/GetValueOrDefault), NewArrayBounds(object),
        //    3-arg Enumerable.Contains fallback, exact 512/513 depth guards in Hasher/ClosureConstantExtractor/DebugFormatter
        int? nullIntVal = null;
        ExpressionInterpreter.Evaluate(e =>
            nullIntVal.Equals(null) &&
            !nullIntVal.Equals(5) &&
            nullIntVal.GetHashCode() == 0 &&
            nullIntVal.ToString() == string.Empty &&
            nullIntVal.GetValueOrDefault() == 0 &&
            nullIntVal.GetValueOrDefault(42) == 42,
            ent).Should().BeTrue();

        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(
                Expression.ArrayLength(Expression.NewArrayInit(typeof(object), Expression.Constant((object)"a", typeof(object)), Expression.Constant((object)1, typeof(object)), Expression.Constant((object)true, typeof(object)))),
                Expression.Constant(3)),
            p), ent).Should().BeTrue();
        Assert.Throws<NotSupportedException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(
                Expression.ArrayLength(Expression.NewArrayBounds(typeof(object), Expression.Constant(3))),
                Expression.Constant(3)),
            p), ent)).Message.Should().Contain("NewArrayBounds");

        var eqCompContains = typeof(Enumerable).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 3)
            .MakeGenericMethod(typeof(int));
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Call(eqCompContains, Expression.Property(p, nameof(ExtEntity.Numbers)), Expression.Constant(2), Expression.Constant(EqualityComparer<int>.Default, typeof(IEqualityComparer<int>))),
            p), ent).Should().BeTrue();

        RunOnBigStack(() =>
        {
            Expression BuildDepth(int n)
            {
                Expression c = Expression.Constant(1);
                for (int i = 0; i < n; i++) c = Expression.Negate(c);
                return c;
            }

            ExpressionHasher.ComputeHash(BuildDepth(511)).Should().NotBe(0);
            Assert.Throws<InvalidOperationException>(() => ExpressionHasher.ComputeHash(BuildDepth(512))).Message.Should().Contain("512");

            ClosureConstantExtractor.Extract(BuildDepth(511)).Should().NotBeNull();
            Assert.Throws<InvalidOperationException>(() => ClosureConstantExtractor.Extract(BuildDepth(512)));

            ExpressionDebugFormatter.Format(BuildDepth(511)).Should().NotBeNullOrEmpty();
            Assert.Throws<InvalidOperationException>(() => ExpressionDebugFormatter.Format(BuildDepth(512)));
        });

        // Remaining ExpressionInterpreter kills: short+short (L586), TypeEqual (L617), Quote (L629), Increment (L657),
        // Invoke(null delegate) (L856), Enumerable.Empty (L1015), EnsureSafeType "System." assembly (L1342)
        Assert.Throws<NotSupportedException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.Add(Expression.Constant((short)1), Expression.Constant((short)2)), Expression.Constant((short)3)), p), ent))
            .Message.Should().Contain("Binary operator");
        Assert.Throws<NotSupportedException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.TypeEqual(Expression.Constant("a"), typeof(string)), p), ent))
            .Message.Should().Contain("TypeBinary");
        Assert.Throws<NotSupportedException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Equal(Expression.Increment(Expression.Constant(1)), Expression.Constant(2)), p), ent))
            .Message.Should().Contain("Unary operator");

        var quotedLam = Expression.Lambda<Func<int, bool>>(Expression.Constant(true), Expression.Parameter(typeof(int), "q"));
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.NotEqual(Expression.Quote(quotedLam), Expression.Constant(null, typeof(object))), p), ent).Should().BeTrue();

        Func<int, bool>? nullDel = null;
        Assert.Throws<NullReferenceException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.Invoke(Expression.Constant(nullDel, typeof(Func<int, bool>)), Expression.Constant(1)), p), ent))
            .Message.Should().Contain("null delegate");

        var emptyInts = typeof(Enumerable).GetMethod(nameof(Enumerable.Empty), BindingFlags.Public | BindingFlags.Static)!
            .MakeGenericMethod(typeof(int));
        ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.NotEqual(Expression.Call(emptyInts), Expression.Constant(null, typeof(IEnumerable<int>))), p), ent).Should().BeTrue();

        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(Expression.Lambda<Func<ExtEntity, bool>>(
            Expression.NotEqual(
                Expression.Call(typeof(System.Net.WebUtility).GetMethod(nameof(System.Net.WebUtility.HtmlEncode), [typeof(string)])!, Expression.Constant("a")),
                Expression.Constant(null, typeof(string))), p), ent))
            .Message.Should().Contain("not permitted").And.Contain("Method");
    }

    private static int? CustomBinAdd(int? a, int? b) => (a ?? 0) + (b ?? 0);
    private static int? CustomBinSub(int? a, int? b) => (a ?? 0) - (b ?? 0);
    private static int? FakeNeg(int? a) => a.HasValue ? -a.Value : null;

    private static void RunOnBigStack(Action action)
    {
        Exception? captured = null;
        var t = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { captured = ex; }
        }, 8 * 1024 * 1024);
        t.Start();
        t.Join();
        if (captured is not null) ExceptionDispatchInfo.Capture(captured).Throw();
    }
}
