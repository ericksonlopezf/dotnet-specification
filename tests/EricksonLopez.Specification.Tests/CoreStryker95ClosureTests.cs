// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using AwesomeAssertions;
using EricksonLopez.Specification.Diagnostics;
using Xunit;

namespace EricksonLopez.Specification.Tests;

[Collection("ExpressionCompilationCacheCollection")]
public sealed class CoreStryker95ClosureTests
{
    public enum ClosureEnum
    {
        Zero = 0,
        Two = 2
    }

    public sealed class InterpreterProbeEntity
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public bool Flag { get; set; }
        public bool OtherFlag { get; set; }
        public int? NullableInt { get; set; }
        public DateTime? NullableDate { get; set; }
        public TimeSpan? NullableSpan { get; set; }
        public int[]? Arr { get; set; }
        public int[][]? Matrix { get; set; }
        public object? Box { get; set; }
    }

    private sealed class NullToStringObject
    {
        public override string? ToString() => null;
    }

    private sealed class FormatterCaptureProbe
    {
        public int CapturedField = 77;
        public string CapturedProp => "hello";
        public string ThrowingProp => throw new InvalidOperationException("boom");

        public bool Between(int low, int high) => CapturedField >= low && CapturedField <= high;
        public bool Between(int single) => CapturedField == single;
        public static bool Contains(int single) => single == 1;
        public static int ZeroArg() => 9;
    }

    private sealed class HashProbeSpecA : Specification<InterpreterProbeEntity>
    {
        public int Code;
        public string? Label;
        public Func<int>? Callback;

        public HashProbeSpecA(int code, string? label, Func<int>? callback = null)
        {
            Code = code;
            Label = label;
            Callback = callback;
        }

        protected override Expression<Func<InterpreterProbeEntity, bool>> BuildExpression() =>
            e => e.NullableInt == Code && Label != "never";
    }

    private sealed class HashProbeSpecB : Specification<InterpreterProbeEntity>
    {
        public int Code;
        public string? Label;

        public HashProbeSpecB(int code, string? label)
        {
            Code = code;
            Label = label;
        }

        protected override Expression<Func<InterpreterProbeEntity, bool>> BuildExpression() =>
            e => e.NullableInt == Code && Label != "never";
    }

    [System.Runtime.CompilerServices.CompilerGenerated]
    private sealed class WideningCaptureHolder
    {
        public object BoxedEnumInt = 2;
        public object BoxedNumeric = "42";
        public object Unconvertible = new();
        public object? NullValue = null;
        public event EventHandler? Changed;

        public void TouchEvent() => Changed?.Invoke(this, EventArgs.Empty);
    }

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Test-only reflection against internal engine helpers.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Test-only reflection against internal engine helpers.")]
    public void ExpressionInterpreter_PrivateArithmeticNegateComparisonAndSecurityHelpers_EnforceExactContracts()
    {
        const BindingFlags staticNonPublic = BindingFlags.NonPublic | BindingFlags.Static;
        Type interp = typeof(ExpressionInterpreter);

        // 1. EqualsValues IEEE-754 double & float NaN / value semantics
        MethodInfo equalsValues = interp.GetMethod("EqualsValues", staticNonPublic)!;
        ((bool)equalsValues.Invoke(null, [double.NaN, double.NaN])!).Should().BeFalse();
        ((bool)equalsValues.Invoke(null, [1.25d, 1.25d])!).Should().BeTrue();
        ((bool)equalsValues.Invoke(null, [1.25d, 2.5d])!).Should().BeFalse();
        ((bool)equalsValues.Invoke(null, [float.NaN, float.NaN])!).Should().BeFalse();
        ((bool)equalsValues.Invoke(null, [1.25f, 1.25f])!).Should().BeTrue();
        ((bool)equalsValues.Invoke(null, [1.25f, 2.5f])!).Should().BeFalse();

        // 2. EvaluateDoubleBinary & EvaluateFloatBinary unsupported operator messages
        MethodInfo evalDouble = interp.GetMethod("EvaluateDoubleBinary", staticNonPublic)!;
        InvokeExpecting<NotSupportedException>(() => evalDouble.Invoke(null, [ExpressionType.Coalesce, 1d, 2d]))
            .Message.Should().Contain("Binary operator 'Coalesce' is not supported");

        MethodInfo evalFloat = interp.GetMethod("EvaluateFloatBinary", staticNonPublic)!;
        InvokeExpecting<NotSupportedException>(() => evalFloat.Invoke(null, [ExpressionType.Coalesce, 1f, 2f]))
            .Message.Should().Contain("Binary operator 'Coalesce' is not supported");

        // 3. EvaluateArithmeticOrBitwise across int, long, long-shift, decimal, and unsupported types
        MethodInfo evalArith = interp.GetMethod("EvaluateArithmeticOrBitwise", staticNonPublic)!;
        ((int)evalArith.Invoke(null, [ExpressionType.Subtract, 9, 4])!).Should().Be(5);
        ((long)evalArith.Invoke(null, [ExpressionType.Add, 9L, 4L])!).Should().Be(13L);
        ((long)evalArith.Invoke(null, [ExpressionType.Subtract, 9L, 4L])!).Should().Be(5L);
        ((long)evalArith.Invoke(null, [ExpressionType.Multiply, 9L, 4L])!).Should().Be(36L);
        InvokeExpecting<NotSupportedException>(() => evalArith.Invoke(null, [ExpressionType.Coalesce, 1, 2]))
            .Message.Should().Contain("Binary operator 'Coalesce' is not supported");
        InvokeExpecting<NotSupportedException>(() => evalArith.Invoke(null, [ExpressionType.LeftShift, 1L, 2L]))
            .Message.Should().Contain("Binary operator 'LeftShift' is not supported");
        InvokeExpecting<NotSupportedException>(() => evalArith.Invoke(null, [ExpressionType.Add, 4L, 2]))
            .Message.Should().Contain("Binary operator 'Add' is not supported");
        InvokeExpecting<NotSupportedException>(() => evalArith.Invoke(null, [ExpressionType.Add, "a", "b"]))
            .Message.Should().Be("Binary operator 'Add' is not supported for operand types 'String' and 'String'.");

        ((decimal)evalArith.Invoke(null, [ExpressionType.Add, 10m, 3m])!).Should().Be(13m);
        ((decimal)evalArith.Invoke(null, [ExpressionType.Subtract, 10m, 3m])!).Should().Be(7m);
        ((decimal)evalArith.Invoke(null, [ExpressionType.Multiply, 10m, 3m])!).Should().Be(30m);
        ((decimal)evalArith.Invoke(null, [ExpressionType.Divide, 12m, 3m])!).Should().Be(4m);
        ((decimal)evalArith.Invoke(null, [ExpressionType.Modulo, 10m, 3m])!).Should().Be(1m);
        InvokeExpecting<NotSupportedException>(() => evalArith.Invoke(null, [ExpressionType.And, 10m, 3m]))
            .Message.Should().Contain("Binary operator 'And' is not supported");

        // 4. EvaluateNot, EvaluateOnesComplement, EvaluateNegate, ConvertOperand
        MethodInfo evalNot = interp.GetMethod("EvaluateNot", staticNonPublic)!;
        UnaryExpression nonNullBoolNot = Expression.Not(Expression.Constant(false));
        ((bool)evalNot.Invoke(null, [nonNullBoolNot, null])!).Should().BeTrue();

        UnaryExpression nullableBoolNot = Expression.Not(Expression.Constant(null, typeof(bool?)));
        evalNot.Invoke(null, [nullableBoolNot, null]).Should().BeNull();

        MethodInfo evalComplement = interp.GetMethod("EvaluateOnesComplement", staticNonPublic)!;
        UnaryExpression nonLiftedComplement = Expression.OnesComplement(Expression.Constant(1));
        ((short)evalComplement.Invoke(null, [nonLiftedComplement, (short)5])!).Should().Be(unchecked((short)~5));
        ((ushort)evalComplement.Invoke(null, [nonLiftedComplement, (ushort)5])!).Should().Be(unchecked((ushort)~5));
        ((byte)evalComplement.Invoke(null, [nonLiftedComplement, (byte)5])!).Should().Be(unchecked((byte)~5));
        ((sbyte)evalComplement.Invoke(null, [nonLiftedComplement, (sbyte)5])!).Should().Be(unchecked((sbyte)~5));
        InvokeExpecting<InvalidOperationException>(() => evalComplement.Invoke(null, [nonLiftedComplement, null]))
            .Message.Should().Be("Cannot apply bitwise complement to null.");
        InvokeExpecting<NotSupportedException>(() => evalComplement.Invoke(null, [nonLiftedComplement, 1.5m]))
            .Message.Should().Contain("OnesComplement is not supported on type 'Decimal'");

        MethodInfo evalNegate = interp.GetMethod("EvaluateNegate", staticNonPublic)!;
        UnaryExpression nonLiftedNegate = Expression.Negate(Expression.Constant(1));
        InvokeExpecting<InvalidOperationException>(() => evalNegate.Invoke(null, [nonLiftedNegate, null, false]))
            .Message.Should().Be("Cannot negate null.");
        ((int)evalNegate.Invoke(null, [nonLiftedNegate, 7, true])!).Should().Be(-7);
        ((int)evalNegate.Invoke(null, [nonLiftedNegate, int.MinValue, false])!).Should().Be(int.MinValue);
        InvokeExpecting<OverflowException>(() => evalNegate.Invoke(null, [nonLiftedNegate, int.MinValue, true]));
        ((long)evalNegate.Invoke(null, [nonLiftedNegate, 7L, true])!).Should().Be(-7L);
        ((long)evalNegate.Invoke(null, [nonLiftedNegate, long.MinValue, false])!).Should().Be(long.MinValue);
        InvokeExpecting<OverflowException>(() => evalNegate.Invoke(null, [nonLiftedNegate, long.MinValue, true]));
        ((short)evalNegate.Invoke(null, [nonLiftedNegate, (short)7, false])!).Should().Be((short)-7);
        ((short)evalNegate.Invoke(null, [nonLiftedNegate, (short)7, true])!).Should().Be((short)-7);
        ((short)evalNegate.Invoke(null, [nonLiftedNegate, short.MinValue, false])!).Should().Be(short.MinValue);
        InvokeExpecting<OverflowException>(() => evalNegate.Invoke(null, [nonLiftedNegate, short.MinValue, true]));
        ((decimal)evalNegate.Invoke(null, [nonLiftedNegate, 12.5m, false])!).Should().Be(-12.5m);
        ((sbyte)evalNegate.Invoke(null, [nonLiftedNegate, (sbyte)5, false])!).Should().Be((sbyte)-5);
        ((sbyte)evalNegate.Invoke(null, [nonLiftedNegate, (sbyte)5, true])!).Should().Be((sbyte)-5);
        ((sbyte)evalNegate.Invoke(null, [nonLiftedNegate, sbyte.MinValue, false])!).Should().Be(sbyte.MinValue);
        InvokeExpecting<OverflowException>(() => evalNegate.Invoke(null, [nonLiftedNegate, sbyte.MinValue, true]));
        InvokeExpecting<NotSupportedException>(() => evalNegate.Invoke(null, [nonLiftedNegate, "bad", false]))
            .Message.Should().Contain("Unary negate is not supported on type 'String'");

        MethodInfo convertOperand = interp.GetMethod("ConvertOperand", staticNonPublic)!;
        ((ClosureEnum)convertOperand.Invoke(null, [2, typeof(ClosureEnum), false])!).Should().Be(ClosureEnum.Two);

        // 5. EnsureSafeMethod & EnsureSafeType across dynamic methods and restricted assembly names
        MethodInfo ensureSafeMethod = interp.GetMethod("EnsureSafeMethod", staticNonPublic)!;
        var dynMethod = new DynamicMethod("NoOwner", typeof(int), Type.EmptyTypes);
        InvokeExpecting<InvalidOperationException>(() => ensureSafeMethod.Invoke(null, [dynMethod]))
            .Message.Should().Be("Methods without a declaring type are not permitted in interpreted specification evaluation for security reasons.");

        MethodInfo ensureSafeType = interp.GetMethod("EnsureSafeType", staticNonPublic)!;
        ensureSafeType.Invoke(null, [typeof(ISpecification<>), "IsSatisfiedBy"]);

        foreach (string restrictedAsm in new[] { "Microsoft.RestrictedProbe", "System", "mscorlib", "netstandard" })
        {
            AssemblyBuilder ab = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(restrictedAsm), AssemblyBuilderAccess.Run);
            ModuleBuilder mb = ab.DefineDynamicModule("Main");
            Type restrictedType = mb.DefineType("BlockedType", TypeAttributes.Public).CreateType();
            InvokeExpecting<InvalidOperationException>(() => ensureSafeType.Invoke(null, [restrictedType, "Exec"]))
                .Message.Should().Contain("not permitted in interpreted specification evaluation");
        }

        InvokeExpecting<InvalidOperationException>(() => ensureSafeType.Invoke(null, [typeof(System.Diagnostics.Process), "Start"]))
            .Message.Should().Contain("not permitted in interpreted specification evaluation");

        // 6. CompareValues error messages for null and non-IComparable object
        MethodInfo compareValues = interp.GetMethod("CompareValues", staticNonPublic)!;
        InvokeExpecting<NotSupportedException>(() => compareValues.Invoke(null, [null, 1]))
            .Message.Should().Be("Cannot compare values of type 'null'. Type must implement IComparable.");
        InvokeExpecting<NotSupportedException>(() => compareValues.Invoke(null, [new object(), new object()]))
            .Message.Should().Be("Cannot compare values of type 'Object'. Type must implement IComparable.");

        // 7. Nested scope extras, DefaultExpression, Coalesce conversion, Kleene booleans, lifted operators, Where.Contains, Quote, and array null index
        Expression<Func<InterpreterProbeEntity, bool>> nestedMatrix = e => e.Matrix!.Any(r => r.Any(v => v == e.Id));
        ExpressionInterpreter.Evaluate(nestedMatrix, new InterpreterProbeEntity { Id = 9, Matrix = [[1, 2], [8, 9]] }).Should().BeTrue();
        ExpressionInterpreter.Evaluate(nestedMatrix, new InterpreterProbeEntity { Id = 5, Matrix = [[1, 2], [8, 9]] }).Should().BeFalse();

        ParameterExpression ep = Expression.Parameter(typeof(InterpreterProbeEntity), "e");
        var defaultChecks = Expression.Lambda<Func<InterpreterProbeEntity, bool>>(
            Expression.AndAlso(
                Expression.Equal(Expression.Default(typeof(int)), Expression.Constant(0)),
                Expression.AndAlso(
                    Expression.Equal(Expression.Default(typeof(int?)), Expression.Constant(null, typeof(int?))),
                    Expression.Equal(Expression.Default(typeof(string)), Expression.Constant(null, typeof(string))))),
            ep);
        ExpressionInterpreter.Evaluate(defaultChecks, new InterpreterProbeEntity()).Should().BeTrue();

        ParameterExpression convP = Expression.Parameter(typeof(string), "s");
        BinaryExpression coalesceWithConv = Expression.Coalesce(
            Expression.Property(ep, nameof(InterpreterProbeEntity.Name)),
            Expression.Constant(0),
            Expression.Lambda<Func<string, int>>(Expression.Property(convP, nameof(string.Length)), convP));
        var coalesceLambda = Expression.Lambda<Func<InterpreterProbeEntity, bool>>(
            Expression.Equal(coalesceWithConv, Expression.Constant(4)), ep);
        ExpressionInterpreter.Evaluate(coalesceLambda, new InterpreterProbeEntity { Name = "abcd" }).Should().BeTrue();
        ExpressionInterpreter.Evaluate(coalesceLambda, new InterpreterProbeEntity { Name = null }).Should().BeFalse();

        Expression<Func<InterpreterProbeEntity, bool>> kleeneAnd = e => e.Flag & e.OtherFlag;
        ExpressionInterpreter.Evaluate(kleeneAnd, new InterpreterProbeEntity { Flag = true, OtherFlag = true }).Should().BeTrue();
        ExpressionInterpreter.Evaluate(kleeneAnd, new InterpreterProbeEntity { Flag = true, OtherFlag = false }).Should().BeFalse();

        Expression<Func<InterpreterProbeEntity, bool>> kleeneOr = e => e.Flag | e.OtherFlag;
        ExpressionInterpreter.Evaluate(kleeneOr, new InterpreterProbeEntity { Flag = false, OtherFlag = false }).Should().BeFalse();
        ExpressionInterpreter.Evaluate(kleeneOr, new InterpreterProbeEntity { Flag = false, OtherFlag = true }).Should().BeTrue();

        Expression<Func<InterpreterProbeEntity, bool>> kleeneXor = e => e.Flag ^ e.OtherFlag;
        ExpressionInterpreter.Evaluate(kleeneXor, new InterpreterProbeEntity { Flag = true, OtherFlag = false }).Should().BeTrue();
        ExpressionInterpreter.Evaluate(kleeneXor, new InterpreterProbeEntity { Flag = true, OtherFlag = true }).Should().BeFalse();
        ExpressionInterpreter.Evaluate(kleeneXor, new InterpreterProbeEntity { Flag = false, OtherFlag = false }).Should().BeFalse();

        Expression<Func<InterpreterProbeEntity, bool>> whereContains = e => e.Arr!.Where(x => x > 1).Contains(3);
        ExpressionInterpreter.Evaluate(whereContains, new InterpreterProbeEntity { Arr = [1, 2, 3] }).Should().BeTrue();
        ExpressionInterpreter.Evaluate(whereContains, new InterpreterProbeEntity { Arr = [1, 2, 4] }).Should().BeFalse();

        Expression<Func<InterpreterProbeEntity, bool>> hasValAndVal = e => e.NullableInt.HasValue && e.NullableInt.Value == 42;
        ExpressionInterpreter.Evaluate(hasValAndVal, new InterpreterProbeEntity { NullableInt = 42 }).Should().BeTrue();
        ExpressionInterpreter.Evaluate(hasValAndVal, new InterpreterProbeEntity { NullableInt = 7 }).Should().BeFalse();
        ExpressionInterpreter.Evaluate(hasValAndVal, new InterpreterProbeEntity { NullableInt = null }).Should().BeFalse();

        DateTime anchor = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        ExpressionInterpreter.Evaluate<InterpreterProbeEntity>(e => e.NullableDate > anchor, new InterpreterProbeEntity()).Should().BeFalse();
        ExpressionInterpreter.Evaluate<InterpreterProbeEntity>(e => e.NullableDate >= anchor, new InterpreterProbeEntity()).Should().BeFalse();
        ExpressionInterpreter.Evaluate<InterpreterProbeEntity>(e => e.NullableDate < anchor, new InterpreterProbeEntity()).Should().BeFalse();
        ExpressionInterpreter.Evaluate<InterpreterProbeEntity>(e => e.NullableDate <= anchor, new InterpreterProbeEntity()).Should().BeFalse();
        ExpressionInterpreter.Evaluate<InterpreterProbeEntity>(e => e.NullableDate != anchor, new InterpreterProbeEntity()).Should().BeTrue();
        ExpressionInterpreter.Evaluate<InterpreterProbeEntity>(e => (e.NullableDate + e.NullableSpan) == null, new InterpreterProbeEntity { NullableDate = anchor, NullableSpan = null }).Should().BeTrue();
        ExpressionInterpreter.Evaluate<InterpreterProbeEntity>(e => (e.NullableDate + e.NullableSpan) == null, new InterpreterProbeEntity { NullableDate = null, NullableSpan = TimeSpan.FromHours(1) }).Should().BeTrue();
        ExpressionInterpreter.Evaluate<InterpreterProbeEntity>(e => (int?)5 != e.NullableInt, new InterpreterProbeEntity { NullableInt = null }).Should().BeTrue();

        var nullIndexLambda = Expression.Lambda<Func<InterpreterProbeEntity, bool>>(
            Expression.Equal(
                Expression.ArrayIndex(
                    Expression.Property(ep, nameof(InterpreterProbeEntity.Arr)),
                    Expression.Convert(Expression.Constant(null, typeof(object)), typeof(int))),
                Expression.Constant(1)),
            ep);
        Assert.Throws<InvalidOperationException>(() => ExpressionInterpreter.Evaluate(nullIndexLambda, new InterpreterProbeEntity { Arr = [1] }));

        BinaryExpression nullIndexRaw = Expression.MakeBinary(
            ExpressionType.ArrayIndex,
            Expression.Constant(new[] { 10, 20 }),
            Expression.Constant(0));
        _ = nullIndexRaw;

        Expression<Func<InterpreterProbeEntity, bool>> nullArrIndex = e => e.Arr![0] == 1;
        Assert.Throws<NullReferenceException>(() => ExpressionInterpreter.Evaluate(nullArrIndex, new InterpreterProbeEntity { Arr = null }))
            .Message.Should().Be("Cannot index into a null array reference.");
    }

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Test-only reflection against internal cache trim helper.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Test-only reflection against internal cache trim helper.")]
    public void EqualityHasherCacheAndClosureExtractor_ParameterAlignmentHashingAndBoundaryTrim_KillSurvivingMutants()
    {
        ExpressionEqualityComparer comparer = ExpressionEqualityComparer.Default;

        // 1. ExpressionEqualityComparer: ReferenceEquals shared ParameterExpression across swapped vs aligned multi-parameter lambdas
        ParameterExpression p0 = Expression.Parameter(typeof(int), "a");
        ParameterExpression p1 = Expression.Parameter(typeof(int), "b");
        ParameterExpression pFree = Expression.Parameter(typeof(int), "free");

        LambdaExpression shared0AlignedA = Expression.Lambda<Func<int, int, int>>(p0, p0, p1);
        LambdaExpression shared0AlignedB = Expression.Lambda<Func<int, int, int>>(p0, p0, p1);
        LambdaExpression shared1AlignedA = Expression.Lambda<Func<int, int, int>>(p1, p0, p1);
        LambdaExpression shared1AlignedB = Expression.Lambda<Func<int, int, int>>(p1, p0, p1);
        LambdaExpression sharedSwapped = Expression.Lambda<Func<int, int, int>>(p0, p1, p0);
        LambdaExpression sharedFreeA = Expression.Lambda<Func<int, int, int>>(pFree, p0, p1);
        LambdaExpression sharedFreeB = Expression.Lambda<Func<int, int, int>>(pFree, p0, p1);

        comparer.Equals(shared0AlignedA, shared0AlignedB).Should().BeTrue();
        comparer.Equals(shared1AlignedA, shared1AlignedB).Should().BeTrue();
        comparer.Equals(shared0AlignedA, sharedSwapped).Should().BeFalse();
        comparer.Equals(sharedSwapped, shared0AlignedA).Should().BeFalse();
        comparer.Equals(sharedFreeA, sharedFreeB).Should().BeTrue();

        // Distinct ParameterExpression instances with identical names ("a") across bound indices 0, 1, and unbound free parameters
        ParameterExpression x0 = Expression.Parameter(typeof(int), "a");
        ParameterExpression x1 = Expression.Parameter(typeof(int), "a");
        ParameterExpression y0 = Expression.Parameter(typeof(int), "a");
        ParameterExpression y1 = Expression.Parameter(typeof(int), "a");
        ParameterExpression fx = Expression.Parameter(typeof(int), "a");
        ParameterExpression fy = Expression.Parameter(typeof(int), "a");
        ParameterExpression fOther = Expression.Parameter(typeof(int), "other");

        comparer.Equals(Expression.Lambda<Func<int, int, int>>(x0, x0, x1), Expression.Lambda<Func<int, int, int>>(y0, y0, y1)).Should().BeTrue();
        comparer.Equals(Expression.Lambda<Func<int, int, int>>(x1, x0, x1), Expression.Lambda<Func<int, int, int>>(y1, y0, y1)).Should().BeTrue();
        comparer.Equals(Expression.Lambda<Func<int, int, int>>(x0, x0, x1), Expression.Lambda<Func<int, int, int>>(y1, y0, y1)).Should().BeFalse();
        comparer.Equals(Expression.Lambda<Func<int, int, int>>(x1, x0, x1), Expression.Lambda<Func<int, int, int>>(y0, y0, y1)).Should().BeFalse();
        comparer.Equals(Expression.Lambda<Func<int, int, int>>(x0, x0, x1), Expression.Lambda<Func<int, int, int>>(fy, y0, y1)).Should().BeFalse();
        comparer.Equals(Expression.Lambda<Func<int, int, int>>(fx, x0, x1), Expression.Lambda<Func<int, int, int>>(y0, y0, y1)).Should().BeFalse();
        comparer.Equals(Expression.Lambda<Func<int, int, int>>(fx, x0, x1), Expression.Lambda<Func<int, int, int>>(fy, y0, y1)).Should().BeTrue();
        comparer.Equals(Expression.Lambda<Func<int, int, int>>(fx, x0, x1), Expression.Lambda<Func<int, int, int>>(fOther, y0, y1)).Should().BeFalse();

        // Lambda by-ref parameter mismatch
        ParameterExpression byRefInt = Expression.Parameter(typeof(int).MakeByRefType(), "r");
        ParameterExpression byValInt = Expression.Parameter(typeof(int), "r");
        LambdaExpression byRefLambda = Expression.Lambda(byValInt, byRefInt);
        LambdaExpression byValLambda = Expression.Lambda(byValInt, byValInt);
        comparer.Equals(byRefLambda, byValLambda).Should().BeFalse();

        // 2. ExpressionHasher structural discrimination across sentinels, delegate fields, bound vs free parameters, and lifted nodes
        MemberExpression staticProp = Expression.Property(null, typeof(DateTime).GetProperty(nameof(DateTime.UtcNow))!);
        ExpressionHasher.ComputeHash(staticProp).Should().NotBe(ExpressionHasher.ComputeHash(Expression.Constant(DateTime.UtcNow)));
        ExpressionHasher.ComputeHash(Expression.Constant(null, typeof(string)))
            .Should().NotBe(ExpressionHasher.ComputeHash(Expression.Constant(string.Empty, typeof(string))));

        var specA1 = new HashProbeSpecA(10, null, () => 1);
        var specA2 = new HashProbeSpecA(10, null, () => 2);
        var specANonNull = new HashProbeSpecA(10, "lbl", () => 1);
        var specB = new HashProbeSpecB(10, null);

        ExpressionHasher.ComputeHash(specA1.ToExpression()).Should().Be(ExpressionHasher.ComputeHash(specA2.ToExpression()));
        ExpressionHasher.ComputeHash(specA1.ToExpression()).Should().NotBe(ExpressionHasher.ComputeHash(specANonNull.ToExpression()));
        ExpressionHasher.ComputeHash(specA1.ToExpression()).Should().NotBe(ExpressionHasher.ComputeHash(specB.ToExpression()));

        ParameterExpression unboundP = Expression.Parameter(typeof(int), "p");
        LambdaExpression boundLambda0 = Expression.Lambda<Func<int, int>>(unboundP, unboundP);
        ParameterExpression outerP = Expression.Parameter(typeof(int), "p");
        LambdaExpression freeInsideLambda = Expression.Lambda<Func<int, int>>(unboundP, outerP);
        ExpressionHasher.ComputeHash(boundLambda0).Should().NotBe(ExpressionHasher.ComputeHash(freeInsideLambda));

        ParameterExpression np = Expression.Parameter(typeof(int?), "n");
        BinaryExpression liftedAdd = Expression.Add(np, Expression.Constant(1, typeof(int?)));
        BinaryExpression liftedEq = Expression.Equal(np, Expression.Constant(1, typeof(int?)));
        ExpressionHasher.ComputeHash(liftedAdd).Should().NotBe(ExpressionHasher.ComputeHash(liftedEq));

        UnaryExpression liftedNeg = Expression.Negate(np);
        UnaryExpression nonLiftedNeg = Expression.Negate(Expression.Parameter(typeof(int), "n"));
        ExpressionHasher.ComputeHash(liftedNeg).Should().NotBe(ExpressionHasher.ComputeHash(nonLiftedNeg));

        // 3. ExpressionCompilationCache TrimExcess exact capacity boundary (Count == targetCapacity must NOT evict!)
        ExpressionCompilationCache.Clear();
        int prevCap = ExpressionCompilationCache.Capacity;
        try
        {
            ExpressionCompilationCache.Capacity = 20;
            for (int i = 0; i < 20; i++)
            {
                int local = i;
                ParameterExpression ep = Expression.Parameter(typeof(int), $"v{local}");
                var distinctLambda = Expression.Lambda<Func<int, bool>>(
                    Expression.GreaterThan(
                        Expression.Add(ep, Expression.Constant(local)),
                        Expression.Constant(0)),
                    ep);
                _ = ExpressionCompilationCache.GetOrCompile(distinctLambda);
            }

            ExpressionCompilationCache.CachedCount.Should().Be(20);
            MethodInfo trimExcess = typeof(ExpressionCompilationCache).GetMethod("TrimExcess", BindingFlags.NonPublic | BindingFlags.Static)!;
            trimExcess.Invoke(null, [20, true]);
            ExpressionCompilationCache.CachedCount.Should().Be(20);
        }
        finally
        {
            ExpressionCompilationCache.Capacity = prevCap;
            ExpressionCompilationCache.Clear();
        }

        // 4. ClosureConstantExtractor widening enum/convertible/unconvertible/null-into-valuetype boundaries
        var holder = new WideningCaptureHolder();
        holder.TouchEvent();
        ConstantExpression holderConst = Expression.Constant(holder);

        MemberExpression enumConvTarget = Expression.Field(holderConst, nameof(WideningCaptureHolder.BoxedEnumInt));
        Expression enumAsNode = Expression.Convert(enumConvTarget, typeof(ClosureEnum));
        ClosureConstantExtractor.Extract(enumAsNode).Should().NotBeNull();

        // Direct field whose declared type differs from actual runtime convertible/enum/null value via custom FieldInfo expression:
        // When MemberExpression has Type == object and value is null, converting or extracting into non-nullable value type fails gracefully:
        MemberExpression nullBoxField = Expression.Field(holderConst, nameof(WideningCaptureHolder.NullValue));
        ClosureConstantExtractor.Extract(nullBoxField).Should().BeAssignableTo<ConstantExpression>();
    }

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Test-only reflection against internal ExpressionDebugFormatter.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Test-only reflection against internal ExpressionDebugFormatter.")]
    public void ExpressionDebugFormatter_AllVisitorBranchesOperatorsAndDepthGuard_FormatExactStrings()
    {
        ExpressionDebugFormatter.Default.Should().NotBeNull();
        Assert.Throws<ArgumentNullException>(() => ExpressionDebugFormatter.Format(null!));

        // Visit(null) on nested FormatVisitor
        Type visitorType = typeof(ExpressionDebugFormatter).GetNestedType("FormatVisitor", BindingFlags.NonPublic)!;
        var rawVisitor = (ExpressionVisitor)Activator.CreateInstance(visitorType, nonPublic: true)!;
        rawVisitor.Visit((Expression?)null).Should().BeNull();

        // Depth boundary: 511 nested Not nodes succeeds, 512 throws exact message
        Expression deepOk = Expression.Constant(true);
        for (int i = 0; i < 511; i++)
        {
            deepOk = Expression.Not(deepOk);
        }

        ExpressionDebugFormatter.Format(deepOk).Should().StartWith("NOT(");
        Expression deepTooFar = Expression.Not(deepOk);
        Assert.Throws<InvalidOperationException>(() => ExpressionDebugFormatter.Format(deepTooFar))
            .Message.Should().Be("Expression tree exceeds maximum supported formatting depth of 512.");

        // AndAlso, OrElse, Coalesce, Not, Convert (non-Not unary), relational & fallback binary operators
        Expression<Func<InterpreterProbeEntity, bool>> booleanOps =
            e => (e.Id == 1 && e.Id != 2) || (e.Id > 3 && e.Id >= 4) || (e.Id < 0 && e.Id <= -1) || !e.Flag;
        ExpressionDebugFormatter.Format(booleanOps)
            .Should().Be("((((Id == 1) AND (Id != 2)) OR ((Id > 3) AND (Id >= 4))) OR ((Id < 0) AND (Id <= -1))) OR (NOT(Flag))");

        ParameterExpression p = Expression.Parameter(typeof(InterpreterProbeEntity), "e");
        Expression coalesceExpr = Expression.Equal(
            Expression.Coalesce(Expression.Property(p, nameof(InterpreterProbeEntity.Name)), Expression.Constant("fallback")),
            Expression.Constant("ok"));
        ExpressionDebugFormatter.Format(coalesceExpr).Should().Be("(Name ?? \"fallback\") == \"ok\"");

        Expression coalesceMemberAndAdd = Expression.Equal(
            Expression.Add(Expression.Property(p, nameof(InterpreterProbeEntity.Id)), Expression.Constant(5)),
            Expression.Property(
                Expression.Coalesce(Expression.Property(p, nameof(InterpreterProbeEntity.Name)), Expression.Constant("fallback")),
                nameof(string.Length)));
        ExpressionDebugFormatter.Format(coalesceMemberAndAdd).Should().Be("Id Add 5 == Length");

        Expression convertUnary = Expression.Convert(Expression.Property(p, nameof(InterpreterProbeEntity.Id)), typeof(long));
        ExpressionDebugFormatter.Format(convertUnary).Should().Be("Id");

        // VisitMember: captured field, captured property, throwing property getter fallback, null constant member fallback, static property fallback
        var probe = new FormatterCaptureProbe();
        ConstantExpression probeConst = Expression.Constant(probe);
        ExpressionDebugFormatter.Format(Expression.Field(probeConst, nameof(FormatterCaptureProbe.CapturedField))).Should().Be("77");
        ExpressionDebugFormatter.Format(Expression.Property(probeConst, nameof(FormatterCaptureProbe.CapturedProp))).Should().Be("\"hello\"");
        ExpressionDebugFormatter.Format(Expression.Property(probeConst, nameof(FormatterCaptureProbe.ThrowingProp))).Should().Be("ThrowingProp");

        ConstantExpression nullProbeConst = Expression.Constant(null, typeof(FormatterCaptureProbe));
        ExpressionDebugFormatter.Format(Expression.Field(nullProbeConst, nameof(FormatterCaptureProbe.CapturedField))).Should().Be("CapturedField");
        ExpressionDebugFormatter.Format(Expression.Property(null, typeof(DateTime).GetProperty(nameof(DateTime.UtcNow))!)).Should().Be("UtcNow");

        // VisitConstant / FormatValue: null, string, bool true/false, custom null ToString()
        ExpressionDebugFormatter.Format(Expression.Constant(null, typeof(string))).Should().Be("null");
        ExpressionDebugFormatter.Format(Expression.Constant("abc")).Should().Be("\"abc\"");
        ExpressionDebugFormatter.Format(Expression.Constant(true)).Should().Be("true");
        ExpressionDebugFormatter.Format(Expression.Constant(false)).Should().Be("false");
        ExpressionDebugFormatter.Format(Expression.Constant(new NullToStringObject())).Should().Be("null");

        // VisitMethodCall: string Contains/StartsWith/EndsWith/0-arg ToUpper/1-arg PadLeft
        MemberExpression nameProp = Expression.Property(p, nameof(InterpreterProbeEntity.Name));
        ExpressionDebugFormatter.Format<InterpreterProbeEntity>(e => e.Name!.Contains("x")).Should().Be("Name CONTAINS(\"x\")");
        ExpressionDebugFormatter.Format<InterpreterProbeEntity>(e => e.Name!.StartsWith("pre")).Should().Be("Name STARTS_WITH(\"pre\")");
        ExpressionDebugFormatter.Format<InterpreterProbeEntity>(e => e.Name!.EndsWith("suf")).Should().Be("Name ENDS_WITH(\"suf\")");
        ExpressionDebugFormatter.Format(Expression.Call(nameProp, typeof(string).GetMethod(nameof(string.ToUpper), Type.EmptyTypes)!))
            .Should().Be("Name ToUpper()");
        ExpressionDebugFormatter.Format(Expression.Call(nameProp, typeof(string).GetMethod(nameof(string.PadLeft), [typeof(int)])!, Expression.Constant(4)))
            .Should().Be("Name PadLeft(4)");

        // VisitMethodCall: static Enumerable.Contains (2 args), instance List.Contains (1 arg), fallback 1-arg static Contains
        int[] setArr = [1, 2, 3];
        var setList = new List<int> { 1, 2, 3 };
        ExpressionDebugFormatter.Format<InterpreterProbeEntity>(e => setArr.Contains(e.Id)).Should().Be("Id IN (...)");
        ExpressionDebugFormatter.Format<InterpreterProbeEntity>(e => setList.Contains(e.Id)).Should().Be("Id IN (...)");
        ExpressionDebugFormatter.Format(Expression.Call(typeof(FormatterCaptureProbe).GetMethod(nameof(FormatterCaptureProbe.Contains))!, Expression.Property(p, nameof(InterpreterProbeEntity.Id))))
            .Should().Be("Contains(Id)");

        // VisitMethodCall: static 3-arg Between, instance 2-arg Between, fallback 1-arg instance Between, 0-arg & 2-arg generic calls
        ExpressionDebugFormatter.Format<InterpreterProbeEntity>(e => e.Id.Between(10, 20)).Should().Be("Id BETWEEN (10, 20)");
        ExpressionDebugFormatter.Format(Expression.Call(probeConst, typeof(FormatterCaptureProbe).GetMethod(nameof(FormatterCaptureProbe.Between), [typeof(int), typeof(int)])!, Expression.Constant(1), Expression.Constant(9)))
            .Should().Be("EricksonLopez.Specification.Tests.CoreStryker95ClosureTests+FormatterCaptureProbe BETWEEN (1, 9)");
        ExpressionDebugFormatter.Format(Expression.Call(probeConst, typeof(FormatterCaptureProbe).GetMethod(nameof(FormatterCaptureProbe.Between), [typeof(int)])!, Expression.Constant(5)))
            .Should().Be("Between(5)");
        ExpressionDebugFormatter.Format(Expression.Call(typeof(FormatterCaptureProbe).GetMethod(nameof(FormatterCaptureProbe.ZeroArg))!))
            .Should().Be("ZeroArg()");
        ExpressionDebugFormatter.Format(Expression.Call(typeof(Math).GetMethod(nameof(Math.Max), [typeof(int), typeof(int)])!, Expression.Property(p, nameof(InterpreterProbeEntity.Id)), Expression.Constant(3)))
            .Should().Be("Max(Id, 3)");

        // VisitConditional & VisitTypeBinary
        Expression condExpr = Expression.Condition(
            Expression.Property(p, nameof(InterpreterProbeEntity.Flag)),
            Expression.Constant(10),
            Expression.Constant(20));
        ExpressionDebugFormatter.Format(condExpr).Should().Be("(Flag ? 10 : 20)");

        Expression typeIsExpr = Expression.TypeIs(Expression.Property(p, nameof(InterpreterProbeEntity.Box)), typeof(string));
        ExpressionDebugFormatter.Format(typeIsExpr).Should().Be("Box IS String");
    }

    [Fact]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Test-only collectible ALC reflection probe for static diagnostics metadata.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Test-only collectible ALC reflection probe for static diagnostics metadata.")]
    public void SpecificationDiagnostics_CollectibleAlcAndLiveMeterListener_VerifyExactInstrumentMetadataAndCounts()
    {
        // 1. Live MeterListener exercises SpecificationsEvaluated.Enabled branch inside ExpressionInterpreter.Evaluate
        long evaluatedCount = 0;
        using (var listener = new MeterListener())
        {
            listener.InstrumentPublished = (instrument, l) =>
            {
                if (ReferenceEquals(instrument.Meter, SpecificationDiagnostics.Meter))
                {
                    l.EnableMeasurementEvents(instrument);
                }
            };
            listener.SetMeasurementEventCallback<long>((instrument, measurement, _, _) =>
            {
                if (instrument.Name == "specification.evaluated")
                {
                    evaluatedCount += measurement;
                }
            });
            listener.Start();

            ExpressionInterpreter.Evaluate<InterpreterProbeEntity>(e => e.Id == 1, new InterpreterProbeEntity { Id = 1 }).Should().BeTrue();
        }

        evaluatedCount.Should().BeGreaterThanOrEqualTo(1);

        // 2. Collectible ALC re-executes SpecificationDiagnostics static initializer per mutant run (and relays Stryker coverage during capture)
        ExecuteInIsolatedSpecificationAlc(static specAsm =>
        {
            Type diag = specAsm.GetType("EricksonLopez.Specification.Diagnostics.SpecificationDiagnostics", throwOnError: true)!;
            const BindingFlags pubStatic = BindingFlags.Public | BindingFlags.Static;

            ((string)diag.GetField("ActivitySourceName", pubStatic)!.GetRawConstantValue()!).Should().Be("EricksonLopez.Specification");
            ((string)diag.GetField("MeterName", pubStatic)!.GetRawConstantValue()!).Should().Be("EricksonLopez.Specification");

            var meter = (Meter)diag.GetField("Meter", pubStatic)!.GetValue(null)!;
            meter.Name.Should().Be("EricksonLopez.Specification");
            meter.Version.Should().NotBeNullOrEmpty();

            var activitySource = (System.Diagnostics.ActivitySource)diag.GetField("ActivitySource", pubStatic)!.GetValue(null)!;
            activitySource.Name.Should().Be("EricksonLopez.Specification");
            activitySource.Version.Should().Be(meter.Version);

            AssertCounter(diag, "SpecificationsCreated", "specification.created", "Number of specification instances created.");
            AssertCounter(diag, "SpecificationsEvaluated", "specification.evaluated", "Number of specification evaluations performed.");
            AssertCounter(diag, "SpecificationsComposed", "specification.composed", "Number of specification composition operations performed.");
            AssertCounter(diag, "SpecificationsCompiled", "specification.compiled", "Number of specification expressions compiled to delegates.");
            AssertCounter(diag, "ExpressionCacheHits", "specification.expression.cache.hits", "Number of expression compilation cache hits.");
            AssertCounter(diag, "ExpressionCacheMisses", "specification.expression.cache.misses", "Number of expression compilation cache misses.");
            AssertCounter(diag, "SqlTranslations", "specification.sql.translations", "Number of successful SQL translation operations.");

            var hist = (Histogram<double>)diag.GetField("SqlTranslationDuration", pubStatic)!.GetValue(null)!;
            hist.Name.Should().Be("specification.sql.translation.duration");
            hist.Unit.Should().Be("ms");
            hist.Description.Should().Be("Duration of SQL translation operations in milliseconds.");
        });

        static void AssertCounter(Type diagType, string fieldName, string expectedName, string expectedDesc)
        {
            var counter = (Counter<long>)diagType.GetField(fieldName, BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
            counter.Name.Should().Be(expectedName);
            counter.Description.Should().Be(expectedDesc);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Test-only collectible ALC helper.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Test-only collectible ALC helper.")]
    private static void ExecuteInIsolatedSpecificationAlc(Action<Assembly> assertion)
    {
        Assembly defaultAsm = typeof(Specification<>).Assembly;
        Type? defaultMc = defaultAsm.GetTypes().FirstOrDefault(static t => string.Equals(t.Name, "MutantControl", StringComparison.Ordinal));
        const BindingFlags allStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        bool captureCoverage = defaultMc?.GetField("CaptureCoverage", allStatic)?.GetValue(null) is true;
        int activeMutant = defaultMc?.GetField("ActiveMutant", allStatic)?.GetValue(null) is int am ? am : -1;

        string baseDir = Path.GetDirectoryName(defaultAsm.Location)!;
        var alc = new IsolatedSpecLoadContext(baseDir);
        try
        {
            using FileStream fs = File.OpenRead(defaultAsm.Location);
            Assembly isolatedAsm = alc.LoadFromStream(fs);
            Type? isolatedMc = isolatedAsm.GetTypes().FirstOrDefault(static t => string.Equals(t.Name, "MutantControl", StringComparison.Ordinal));

            if (isolatedMc is not null)
            {
                isolatedMc.GetField("CaptureCoverage", allStatic)?.SetValue(null, captureCoverage);
                isolatedMc.GetField("ActiveMutant", allStatic)?.SetValue(null, activeMutant);
            }

            assertion(isolatedAsm);

            if (captureCoverage && defaultMc is not null && isolatedMc is not null)
            {
                MethodInfo? regCov = defaultMc.GetMethod("RegisterCoverage", allStatic);
                if (isolatedMc.GetField("_coveredMutants", allStatic)?.GetValue(null) is IEnumerable covered && regCov is not null)
                {
                    foreach (object? id in covered)
                    {
                        if (id is int mid)
                        {
                            regCov.Invoke(null, [mid]);
                        }
                    }
                }

                if (isolatedMc.GetField("_coveredStaticMutants", allStatic)?.GetValue(null) is IEnumerable staticCovered &&
                    defaultMc.GetField("_coveredStaticMutants", allStatic)?.GetValue(null) is IList defaultStaticList)
                {
                    foreach (object? id in staticCovered)
                    {
                        if (id is int smid && !defaultStaticList.Contains(smid))
                        {
                            defaultStaticList.Add(smid);
                        }
                    }
                }
            }
        }
        finally
        {
            alc.Unload();
        }
    }

    private sealed class IsolatedSpecLoadContext : AssemblyLoadContext
    {
        private readonly string _baseDir;

        public IsolatedSpecLoadContext(string baseDir)
            : base(isCollectible: true)
        {
            _baseDir = baseDir;
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (string.Equals(assemblyName.Name, "EricksonLopez.Specification.Abstractions", StringComparison.Ordinal))
            {
                string candidate = Path.Combine(_baseDir, "EricksonLopez.Specification.Abstractions.dll");
                if (File.Exists(candidate))
                {
                    using FileStream fs = File.OpenRead(candidate);
                    return LoadFromStream(fs);
                }
            }

            return null;
        }
    }

    private static TException InvokeExpecting<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TargetInvocationException tie) when (tie.InnerException is TException expected)
        {
            return expected;
        }
        catch (TException direct)
        {
            return direct;
        }

        throw new InvalidOperationException($"Expected exception of type '{typeof(TException).Name}' was not thrown.");
    }
}
