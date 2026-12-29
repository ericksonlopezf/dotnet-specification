// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Linq;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using AwesomeAssertions;
using EricksonLopez.Specification.Internal;
using Xunit;

namespace EricksonLopez.Specification.Tests;

[Collection("DebugFormatterRegistryTests")]
public sealed class AbstractionsMutationCoverageTests
{
    public sealed class Entity
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class RawExpressionSpecification<T>(Expression<Func<T, bool>> expr) : IExpressionSpecification<T>
    {
        private readonly Func<T, bool> _compiled = expr.Compile();

        public bool IsSatisfiedBy(T candidate) => _compiled(candidate);

        public Expression<Func<T, bool>> ToExpression() => expr;
    }

    private sealed class RawPredicateSpecification<T>(Func<T, bool> predicate) : ISpecification<T>
    {
        public bool IsSatisfiedBy(T candidate) => predicate(candidate);
    }

    [Fact]
    public void ExpressionDebugFormatterRegistry_FormatAndReset_EnforcesNullGuardAndRestoresDefault()
    {
        Action actNull = () => ExpressionDebugFormatterRegistry.Format(null!);
        actNull.Should().Throw<ArgumentNullException>().WithParameterName("expression");

        var original = ExpressionDebugFormatterRegistry.Formatter;
        try
        {
            Expression<Func<Entity, bool>> expr = e => e.Id == 42;
            ExpressionDebugFormatterRegistry.Formatter = static e => "CUSTOM:" + e.NodeType;
            ExpressionDebugFormatterRegistry.Format(expr).Should().Be("CUSTOM:Lambda");
            Action actNullWithCustom = () => ExpressionDebugFormatterRegistry.Format(null!);
            actNullWithCustom.Should().Throw<ArgumentNullException>().WithParameterName("expression");

            ExpressionDebugFormatterRegistry.Formatter = null!;
            ExpressionDebugFormatterRegistry.Format(expr).Should().Be(expr.ToString());
        }
        finally
        {
            ExpressionDebugFormatterRegistry.Formatter = original;
        }
    }

    [Fact]
    public void IExpressionSpecification_ToCompiledPredicate_HandlesValueAndReferenceTypes()
    {
        IExpressionSpecification<int> valueSpec = new RawExpressionSpecification<int>(n => n > 10);
        var valueFn = valueSpec.ToCompiledPredicate();
        valueFn(11).Should().BeTrue();
        valueFn(10).Should().BeFalse();

        IExpressionSpecification<Entity> refSpec = new RawExpressionSpecification<Entity>(e => e.Id > 10);
        var refFn = refSpec.ToCompiledPredicate();
        refFn(new Entity { Id = 11 }).Should().BeTrue();
        refFn(new Entity { Id = 10 }).Should().BeFalse();

        Action actNull = () => refFn(null!);
        actNull.Should().Throw<ArgumentNullException>().WithParameterName("candidate");

        refSpec.ToDebugString().Should().Contain("Id");
    }

    [Fact]
    public void ISpecification_DefaultCompositionMethods_WorkForExpressionAndPlainImplementations()
    {
        ISpecification<Entity> e1 = new RawExpressionSpecification<Entity>(e => e.Id > 0);
        ISpecification<Entity> e2 = new RawExpressionSpecification<Entity>(e => e.Name == "ok");

        var andExpr = e1.And(e2);
        andExpr.IsSatisfiedBy(new Entity { Id = 1, Name = "ok" }).Should().BeTrue();
        andExpr.IsSatisfiedBy(new Entity { Id = 1, Name = "no" }).Should().BeFalse();
        andExpr.IsSatisfiedBy(new Entity { Id = 0, Name = "ok" }).Should().BeFalse();
        ((IExpressionSpecification<Entity>)andExpr).ToExpression().Compile()(new Entity { Id = 1, Name = "ok" }).Should().BeTrue();

        var orExpr = e1.Or(e2);
        orExpr.IsSatisfiedBy(new Entity { Id = 1, Name = "no" }).Should().BeTrue();
        orExpr.IsSatisfiedBy(new Entity { Id = 0, Name = "ok" }).Should().BeTrue();
        orExpr.IsSatisfiedBy(new Entity { Id = 0, Name = "no" }).Should().BeFalse();
        ((IExpressionSpecification<Entity>)orExpr).ToExpression().Compile()(new Entity { Id = 0, Name = "ok" }).Should().BeTrue();

        var notExpr = e1.Not();
        notExpr.IsSatisfiedBy(new Entity { Id = 1 }).Should().BeFalse();
        notExpr.IsSatisfiedBy(new Entity { Id = 0 }).Should().BeTrue();
        ((IExpressionSpecification<Entity>)notExpr).ToExpression().Compile()(new Entity { Id = 0 }).Should().BeTrue();
        notExpr.Not().Should().BeSameAs(e1);

        var directNot = new ExpressionNotSpecification<Entity>(new RawExpressionSpecification<Entity>(e => !(e.Id > 0)));
        directNot.ToExpression().Compile()(new Entity { Id = 5 }).Should().BeTrue();

        ISpecification<Entity> p1 = new RawPredicateSpecification<Entity>(e => e.Id > 0);
        ISpecification<Entity> p2 = new RawPredicateSpecification<Entity>(e => e.Name == "ok");

        Action actAndNull = () => e1.And(null!);
        actAndNull.Should().Throw<ArgumentNullException>().WithParameterName("other");
        Action actOrNull = () => e1.Or(null!);
        actOrNull.Should().Throw<ArgumentNullException>().WithParameterName("other");

        var plainAnd = p1.And(p2);
        plainAnd.IsSatisfiedBy(new Entity { Id = 1, Name = "ok" }).Should().BeTrue();
        plainAnd.IsSatisfiedBy(new Entity { Id = 1, Name = "no" }).Should().BeFalse();
        plainAnd.IsSatisfiedBy(new Entity { Id = 0, Name = "ok" }).Should().BeFalse();
        p1.Or(p2).IsSatisfiedBy(new Entity { Id = 0, Name = "ok" }).Should().BeTrue();
        var notPlain = p1.Not();
        notPlain.IsSatisfiedBy(new Entity { Id = 0 }).Should().BeTrue();
        notPlain.Not().Should().BeSameAs(p1);
    }

    [Fact]
    public void CursorClauseAndOrderClauses_EqualityAndHashCode_CoverAllBranches()
    {
        Expression<Func<Entity, object?>> keyId1 = e => e.Id;
        Expression<Func<Entity, object?>> keyId2 = e => e.Id;
        Expression<Func<Entity, object?>> keyName = e => e.Name;

        var c1 = new CursorClause<Entity>(keyId1, 10, CursorDirection.After);
        var c1Same = new CursorClause<Entity>(keyId1, 10, CursorDirection.After);
        var c1Struct = new CursorClause<Entity>(keyId2, 10, CursorDirection.After);
        var cDiffDir = new CursorClause<Entity>(keyId1, 10, CursorDirection.Before);
        var cDiffVal = new CursorClause<Entity>(keyId1, 20, CursorDirection.After);
        var cDiffKey = new CursorClause<Entity>(keyName, 10, CursorDirection.After);

        Assert.False(c1.Equals((CursorClause<Entity>?)null));
        Assert.False(c1.Equals((object?)null));
        Assert.False(c1.Equals("other"));
        Assert.True(c1.Equals(c1));
        Assert.True(c1.Equals(c1Same));
        Assert.True(c1.Equals(c1Struct));
        c1.GetHashCode().Should().Be(c1Struct.GetHashCode());
        Assert.False(c1.Equals(cDiffDir));
        Assert.False(c1.Equals(cDiffVal));
        Assert.False(c1.Equals(cDiffKey));

        var o1 = new OrderClause<Entity>(keyId1, OrderDirection.Ascending);
        var o1Same = new OrderClause<Entity>(keyId1, OrderDirection.Ascending);
        var o1Struct = new OrderClause<Entity>(keyId2, OrderDirection.Ascending);
        var oDiffDir = new OrderClause<Entity>(keyId1, OrderDirection.Descending);
        var oDiffKey = new OrderClause<Entity>(keyName, OrderDirection.Ascending);

        Assert.False(o1.Equals((OrderClause<Entity>?)null));
        Assert.False(o1.Equals((object?)null));
        Assert.False(o1.Equals("other"));
        Assert.True(o1.Equals(o1));
        Assert.True(o1.Equals(o1Same));
        Assert.True(o1.Equals(o1Struct));
        o1.GetHashCode().Should().Be(o1Struct.GetHashCode());
        Assert.False(o1.Equals(oDiffDir));
        Assert.False(o1.Equals(oDiffKey));

        Expression<Func<Entity, int>> tKey1 = e => e.Id;
        Expression<Func<Entity, int>> tKey2 = e => e.Id;
        Expression<Func<Entity, int>> tKey3 = e => e.Id + 1;

        var t1 = new OrderClause<Entity, int>(tKey1, OrderDirection.Ascending);
        var t1Same = new OrderClause<Entity, int>(tKey1, OrderDirection.Ascending);
        var t1Struct = new OrderClause<Entity, int>(tKey2, OrderDirection.Ascending);
        var tDiffDir = new OrderClause<Entity, int>(tKey1, OrderDirection.Descending);
        var tDiffKey = new OrderClause<Entity, int>(tKey3, OrderDirection.Ascending);

        Assert.False(t1.Equals((OrderClause<Entity, int>?)null));
        Assert.False(t1.Equals((object?)null));
        Assert.False(t1.Equals("other"));
        Assert.True(t1.Equals(t1));
        Assert.True(t1.Equals(t1Same));
        Assert.True(t1.Equals(t1Struct));
        t1.GetHashCode().Should().Be(t1Struct.GetHashCode());
        Assert.False(t1.Equals(tDiffDir));
        Assert.False(t1.Equals(tDiffKey));

        // ApplyOrderBy / ApplyThenBy + null guards on both OrderClause<Entity> and OrderClause<Entity, int>
        var rows = new[]
        {
            new Entity { Id = 2, Name = "B" },
            new Entity { Id = 1, Name = "A" },
            new Entity { Id = 1, Name = "C" }
        }.AsQueryable();

        IOrderClause<Entity> ascUntyped = new OrderClause<Entity>(e => e.Id, OrderDirection.Ascending);
        IOrderClause<Entity> descUntyped = new OrderClause<Entity>(e => e.Name, OrderDirection.Descending);
        ascUntyped.ApplyThenBy(ascUntyped.ApplyOrderBy(rows)).Select(x => x.Name).Should().Equal("A", "C", "B");
        descUntyped.ApplyThenBy(new OrderClause<Entity>(e => e.Id, OrderDirection.Descending).ApplyOrderBy(rows)).Select(x => x.Name).Should().Equal("B", "C", "A");
        new OrderClause<Entity>(e => e.Id, OrderDirection.Ascending).ApplyThenBy(rows.OrderBy(e => e.Id)).Select(x => x.Id).Should().Equal(1, 1, 2);

        ((Action)(() => ascUntyped.ApplyOrderBy(null!))).Should().Throw<ArgumentNullException>().WithParameterName("query");
        ((Action)(() => ascUntyped.ApplyThenBy(null!))).Should().Throw<ArgumentNullException>().WithParameterName("query");
        ((Action)(() => new OrderClause<Entity, int>(tKey1, OrderDirection.Ascending).ApplyOrderBy(null!))).Should().Throw<ArgumentNullException>().WithParameterName("query");
        ((Action)(() => new OrderClause<Entity, int>(tKey1, OrderDirection.Ascending).ApplyThenBy(null!))).Should().Throw<ArgumentNullException>().WithParameterName("query");
    }

    [Fact]
    public void ParameterReplacer_DepthMemoizationAndLambdas_KillAllEdgeMutants()
    {
        var p1 = Expression.Parameter(typeof(int), "p1");
        var p2 = Expression.Parameter(typeof(int), "p2");

        // Same reference fast path
        var simple = Expression.Add(p1, Expression.Constant(1));
        ParameterReplacer.Replace(simple, p1, p1).Should().BeSameAs(simple);

        // Depth boundary: 511 levels deep wrapping a static MethodCallExpression (Object is null -> visited at _depth == 512)
        static int IdentityFn(int v) => v;
        var identityMethod = new Func<int, int>(IdentityFn).Method;
        Expression at511 = Expression.Call(null, identityMethod, p1);
        // Visit depth increments once per node: root=1, ..., at511=511 -> Object(null)=512!
        for (int i = 0; i < 510; i++)
        {
            at511 = Expression.UnaryPlus(at511);
        }

        var replaced511 = ParameterReplacer.Replace(at511, p1, p2);
        replaced511.Should().NotBeNull();

        // Depth 512 throws InvalidOperationException mentioning 512, EXCEPT same-reference fast path skips traversal!
        var at512 = Expression.UnaryPlus(at511);
        ParameterReplacer.Replace(at512, p1, p1).Should().BeSameAs(at512);
        Action actTooDeep = () => ParameterReplacer.Replace(at512, p1, p2);
        actTooDeep.Should().Throw<InvalidOperationException>().WithMessage("*512*");

        // Memoization threshold (_depth > 8) with diamond DAGs
        static Expression WrapDepth(Expression leaf, int wrappers)
        {
            var cur = leaf;
            for (int i = 0; i < wrappers; i++)
            {
                cur = Expression.UnaryPlus(cur);
            }

            return cur;
        }

        // Depth == 8 when visiting sharedBinary (7 UnaryPlus wrappers above Add + 1 Add -> _depth is 8 inside Visit(sharedBinary))
        var sharedAt8 = Expression.Add(p1, Expression.Constant(1));
        var dagAt8 = Expression.Add(WrapDepth(sharedAt8, 6), WrapDepth(sharedAt8, 6));
        // Root(Add)=1, 6*UnaryPlus=2..7, sharedAt8=8 => _depth == 8 (NOT memoized)
        var resAt8 = (BinaryExpression)ParameterReplacer.Replace(dagAt8, p1, p2);
        static Expression PeelUnary(Expression e, int count)
        {
            for (int i = 0; i < count; i++)
            {
                e = ((UnaryExpression)e).Operand;
            }

            return e;
        }

        PeelUnary(resAt8.Left, 6).Should().NotBeSameAs(PeelUnary(resAt8.Right, 6));

        // Depth == 9 when visiting shared nodes (Binary, Unary, MethodCall, Conditional) -> MUST be memoized and preserved across subsequent memo writes
        var sharedBin = Expression.Add(p1, Expression.Constant(2));
        var sharedUna = Expression.Negate(p1);
        var sharedCall = Expression.Call(null, identityMethod, p1);
        var sharedCond = Expression.Condition(Expression.Equal(p1, Expression.Constant(0)), Expression.Constant(1), Expression.Constant(2));

        var deepLeft = WrapDepth(sharedBin, 7); // depth at sharedBin = 1 (root) + 7 = 8? Wait: root=1, mid=2, wrap(7)=3..9, sharedBin=10 (>8)
        var deepRight = Expression.Add(
            Expression.Add(WrapDepth(sharedUna, 7), WrapDepth(sharedUna, 7)),
            Expression.Add(
                Expression.Add(WrapDepth(sharedCall, 7), WrapDepth(sharedCall, 7)),
                Expression.Add(WrapDepth(sharedCond, 7), WrapDepth(sharedCond, 7))));
        // Also reuse sharedBin on the right side AFTER other nodes wrote to _memo to kill `_memo = ...` mutation
        var dagAt9 = Expression.Add(
            Expression.Add(deepLeft, deepRight),
            WrapDepth(sharedBin, 6)); // depth: root(1)+6=7? wait +1? No, root=1, right=2, wrap(6)=3..8, sharedBin=9 (>8)!

        var resDag9 = (BinaryExpression)ParameterReplacer.Replace(dagAt9, p1, p2);
        var leftTop = (BinaryExpression)resDag9.Left;
        var resBinLeft = PeelUnary(leftTop.Left, 7);
        var resBinRight = PeelUnary(resDag9.Right, 6);
        resBinLeft.Should().BeSameAs(resBinRight);

        var rightTop = (BinaryExpression)leftTop.Right;
        var unaPair = (BinaryExpression)rightTop.Left;
        PeelUnary(unaPair.Left, 7).Should().BeSameAs(PeelUnary(unaPair.Right, 7));

        var restPair = (BinaryExpression)rightTop.Right;
        var callPair = (BinaryExpression)restPair.Left;
        PeelUnary(callPair.Left, 7).Should().BeSameAs(PeelUnary(callPair.Right, 7));
        var condPair = (BinaryExpression)restPair.Right;
        PeelUnary(condPair.Left, 7).Should().BeSameAs(PeelUnary(condPair.Right, 7));

        // Nested Lambda: shadowing _source in 2nd parameter vs unbound _source
        var otherParam = Expression.Parameter(typeof(int), "other");
        var shadowedLambda = Expression.Lambda<Func<int, int, int>>(Expression.Add(p1, otherParam), otherParam, p1);
        ParameterReplacer.Replace(shadowedLambda, p1, p2).Should().BeSameAs(shadowedLambda);

        var nestedUnboundLambda = Expression.Lambda<Func<int, int>>(Expression.Add(p1, otherParam), otherParam);
        var replacedLambda = (Expression<Func<int, int>>)ParameterReplacer.Replace(nestedUnboundLambda, p1, p2);
        ((BinaryExpression)replacedLambda.Body).Left.Should().BeSameAs(p2);
        Expression.Lambda<Func<int, Func<int, int>>>(replacedLambda, p2).Compile()(5)(10).Should().Be(15);
    }

    [Fact]
    public void QuerySpec_DefaultArraysGuardsPageBoundaryAndEquality_KillAllMutants()
    {
        var withDefaults = QuerySpec<Entity>.Empty with
        {
            Criteria = default,
            OrderClauses = default
        };
        withDefaults.Criteria.IsDefault.Should().BeFalse();
        withDefaults.Criteria.Length.Should().Be(0);
        withDefaults.OrderClauses.IsDefault.Should().BeFalse();
        withDefaults.OrderClauses.Length.Should().Be(0);

#pragma warning disable SYSLIB0050
        var uninitSpec = (QuerySpec<Entity>)RuntimeHelpers.GetUninitializedObject(typeof(QuerySpec<Entity>));
#pragma warning restore SYSLIB0050
        uninitSpec.Criteria.IsDefault.Should().BeFalse();
        uninitSpec.Criteria.Length.Should().Be(0);
        uninitSpec.OrderClauses.IsDefault.Should().BeFalse();
        uninitSpec.OrderClauses.Length.Should().Be(0);

        Action actNullCursor = () => QuerySpec<Entity>.Empty.WithCursor<string>(e => e.Name, null!, CursorDirection.After, 10);
        actNullCursor.Should().Throw<ArgumentNullException>().WithParameterName("cursorValue");

        Action actNullCharTag = () => QuerySpec<Entity>.Empty.TagWith("a\0b");
        actNullCharTag.Should().Throw<ArgumentException>().WithParameterName("tag").WithMessage("*null characters*");

        static string FirstAbsFrame(Exception ex)
            => ex.StackTrace!.Split('\n').First(static l => l.Contains("EricksonLopez.Specification.", StringComparison.Ordinal));

        var exOrder1 = Assert.Throws<ArgumentNullException>(() => QuerySpec<Entity>.Empty.OrderBy<int>(null!));
        FirstAbsFrame(exOrder1).Should().Contain(".OrderBy[");
        var exOrder2 = Assert.Throws<ArgumentNullException>(() => QuerySpec<Entity>.Empty.OrderByDescending<int>(null!));
        FirstAbsFrame(exOrder2).Should().Contain(".OrderByDescending[");
        var exReset1 = Assert.Throws<ArgumentNullException>(() => QuerySpec<Entity>.Empty.ResetOrderBy<int>(null!));
        FirstAbsFrame(exReset1).Should().Contain(".ResetOrderBy[");
        var exReset2 = Assert.Throws<ArgumentNullException>(() => QuerySpec<Entity>.Empty.ResetOrderByDescending<int>(null!));
        FirstAbsFrame(exReset2).Should().Contain(".ResetOrderByDescending[");

        // Exact int.MaxValue skip succeeds, +1 overflows with "page"
        var maxSkip = QuerySpec<Entity>.Empty.Page(2, int.MaxValue);
        maxSkip.SkipCount.Should().Be(int.MaxValue);
        maxSkip.TakeCount.Should().Be(int.MaxValue);

        Action actOverflow = () => QuerySpec<Entity>.Empty.Page(65537, 32768);
        actOverflow.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("page").WithMessage("*Int32.MaxValue*");

        Expression<Func<Entity, bool>> crit1 = e => e.Id > 1;
        Expression<Func<Entity, bool>> crit1Copy = e => e.Id > 1;
        Expression<Func<Entity, bool>> crit2 = e => e.Id > 2;

        var baseSpec = QuerySpec<Entity>.Empty
            .Where(crit1)
            .OrderBy(e => e.Id)
            .Skip(5)
            .Take(10)
            .Distinct()
            .TagWith("q1")
            .WithCursor(e => e.Id, 3, CursorDirection.After, 10);

        var sameRefCritSpec = baseSpec with { Criteria = baseSpec.Criteria };
        var structEqualSpec = QuerySpec<Entity>.Empty
            .Where(crit1Copy)
            .OrderBy(e => e.Id)
            .Skip(5)
            .Take(10)
            .Distinct()
            .TagWith("q1")
            .WithCursor(e => e.Id, 3, CursorDirection.After, 10);

        Assert.False(baseSpec.Equals((QuerySpec<Entity>?)null));
        Assert.True(baseSpec.Equals(baseSpec));
        Assert.True(baseSpec.Equals(sameRefCritSpec));
        Assert.True(baseSpec.Equals(structEqualSpec));
        baseSpec.GetHashCode().Should().Be(structEqualSpec.GetHashCode());

        // Single-field differences must all return false and alter hash code
        baseSpec.Equals(baseSpec with { SkipCount = 99 }).Should().BeFalse();
        baseSpec.Equals(baseSpec with { TakeCount = 99 }).Should().BeFalse();
        baseSpec.Equals(baseSpec with { IsDistinct = false }).Should().BeFalse();
        baseSpec.Equals(baseSpec with { Tag = "q2" }).Should().BeFalse();
        baseSpec.Equals(baseSpec with { Cursor = null }).Should().BeFalse();
        baseSpec.Equals(baseSpec with { Criteria = ImmutableArray<Expression<Func<Entity, bool>>>.Empty }).Should().BeFalse();
        baseSpec.Equals(baseSpec with { Criteria = [crit2] }).Should().BeFalse();
        baseSpec.Equals(baseSpec with { OrderClauses = ImmutableArray<IOrderClause<Entity>>.Empty }).Should().BeFalse();
        baseSpec.Equals(baseSpec.ResetOrderByDescending(e => e.Id)).Should().BeFalse();

        baseSpec.GetHashCode().Should().NotBe((baseSpec with { SkipCount = 99 }).GetHashCode());
        baseSpec.GetHashCode().Should().NotBe((baseSpec with { TakeCount = 99 }).GetHashCode());
        baseSpec.GetHashCode().Should().NotBe((baseSpec with { IsDistinct = false }).GetHashCode());
        baseSpec.GetHashCode().Should().NotBe((baseSpec with { Tag = "q2" }).GetHashCode());
        baseSpec.GetHashCode().Should().NotBe((baseSpec with { Cursor = null }).GetHashCode());
        baseSpec.GetHashCode().Should().NotBe((baseSpec with { Criteria = [crit2] }).GetHashCode());
        baseSpec.GetHashCode().Should().NotBe(baseSpec.ResetOrderByDescending(e => e.Id).GetHashCode());
    }

    [Fact]
    public void QuerySpecProjected_DefaultArraysGuardsPageBoundaryAndEquality_KillAllMutants()
    {
        var withDefaults = QuerySpec<Entity, int>.Empty with
        {
            Criteria = default,
            OrderClauses = default
        };
        withDefaults.Criteria.IsDefault.Should().BeFalse();
        withDefaults.Criteria.Length.Should().Be(0);
        withDefaults.OrderClauses.IsDefault.Should().BeFalse();
        withDefaults.OrderClauses.Length.Should().Be(0);

#pragma warning disable SYSLIB0050
        var uninitProj = (QuerySpec<Entity, int>)RuntimeHelpers.GetUninitializedObject(typeof(QuerySpec<Entity, int>));
#pragma warning restore SYSLIB0050
        uninitProj.Criteria.IsDefault.Should().BeFalse();
        uninitProj.Criteria.Length.Should().Be(0);
        uninitProj.OrderClauses.IsDefault.Should().BeFalse();
        uninitProj.OrderClauses.Length.Should().Be(0);

        Action actNullCursor = () => QuerySpec<Entity, int>.Empty.WithCursor<string>(e => e.Name, null!, CursorDirection.After, 10);
        actNullCursor.Should().Throw<ArgumentNullException>().WithParameterName("cursorValue");

        Action actNullCharTag = () => QuerySpec<Entity, int>.Empty.TagWith("a\0b");
        actNullCharTag.Should().Throw<ArgumentException>().WithParameterName("tag").WithMessage("*null characters*");

        static string FirstAbsFrame(Exception ex)
            => ex.StackTrace!.Split('\n').First(static l => l.Contains("EricksonLopez.Specification.", StringComparison.Ordinal));

        var exOrder1 = Assert.Throws<ArgumentNullException>(() => QuerySpec<Entity, int>.Empty.OrderBy<int>(null!));
        FirstAbsFrame(exOrder1).Should().Contain(".OrderBy[");
        var exOrder2 = Assert.Throws<ArgumentNullException>(() => QuerySpec<Entity, int>.Empty.OrderByDescending<int>(null!));
        FirstAbsFrame(exOrder2).Should().Contain(".OrderByDescending[");
        var exReset1 = Assert.Throws<ArgumentNullException>(() => QuerySpec<Entity, int>.Empty.ResetOrderBy<int>(null!));
        FirstAbsFrame(exReset1).Should().Contain(".ResetOrderBy[");
        var exReset2 = Assert.Throws<ArgumentNullException>(() => QuerySpec<Entity, int>.Empty.ResetOrderByDescending<int>(null!));
        FirstAbsFrame(exReset2).Should().Contain(".ResetOrderByDescending[");

        var maxSkip = QuerySpec<Entity, int>.Empty.Page(2, int.MaxValue);
        maxSkip.SkipCount.Should().Be(int.MaxValue);

        Action actOverflow = () => QuerySpec<Entity, int>.Empty.Page(65537, 32768);
        actOverflow.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("page").WithMessage("*Int32.MaxValue*");

        Expression<Func<Entity, bool>> crit1 = e => e.Id > 1;
        Expression<Func<Entity, bool>> crit1Copy = e => e.Id > 1;
        Expression<Func<Entity, bool>> crit2 = e => e.Id > 2;
        Expression<Func<Entity, int>> sel1 = e => e.Id;
        Expression<Func<Entity, int>> sel1Copy = e => e.Id;
        Expression<Func<Entity, int>> sel2 = e => e.Id + 1;

        var baseProj = QuerySpec<Entity, int>.Empty
            .Select(sel1)
            .Where(crit1)
            .OrderBy(e => e.Id)
            .Skip(5)
            .Take(10)
            .Distinct()
            .TagWith("p1")
            .WithCursor(e => e.Id, 4, CursorDirection.After, 10);

        var structProj = QuerySpec<Entity, int>.Empty
            .Select(sel1Copy)
            .Where(crit1Copy)
            .OrderBy(e => e.Id)
            .Skip(5)
            .Take(10)
            .Distinct()
            .TagWith("p1")
            .WithCursor(e => e.Id, 4, CursorDirection.After, 10);

        Assert.False(baseProj.Equals((QuerySpec<Entity, int>?)null));
        Assert.True(baseProj.Equals(baseProj));
        Assert.True(baseProj.Equals(baseProj with { Selector = sel1 }));
        Assert.True(baseProj.Equals(structProj));
        baseProj.GetHashCode().Should().Be(structProj.GetHashCode());

        var noSel1 = baseProj with { Selector = null };
        var noSel2 = structProj with { Selector = null };
        noSel1.Equals(noSel2).Should().BeTrue();
        noSel1.GetHashCode().Should().Be(noSel2.GetHashCode());
        baseProj.Equals(noSel1).Should().BeFalse();
        noSel1.Equals(baseProj).Should().BeFalse();
        baseProj.Equals(baseProj with { Selector = sel2 }).Should().BeFalse();

        baseProj.Equals(baseProj with { SkipCount = 99 }).Should().BeFalse();
        baseProj.Equals(baseProj with { TakeCount = 99 }).Should().BeFalse();
        baseProj.Equals(baseProj with { IsDistinct = false }).Should().BeFalse();
        baseProj.Equals(baseProj with { Tag = "p2" }).Should().BeFalse();
        baseProj.Equals(baseProj with { Cursor = null }).Should().BeFalse();
        baseProj.Equals(baseProj with { Criteria = ImmutableArray<Expression<Func<Entity, bool>>>.Empty }).Should().BeFalse();
        baseProj.Equals(baseProj with { Criteria = [crit2] }).Should().BeFalse();
        baseProj.Equals(baseProj with { OrderClauses = ImmutableArray<IOrderClause<Entity>>.Empty }).Should().BeFalse();
        baseProj.Equals(baseProj.ResetOrderByDescending(e => e.Id)).Should().BeFalse();

        baseProj.GetHashCode().Should().NotBe(noSel1.GetHashCode());
        baseProj.GetHashCode().Should().NotBe((baseProj with { Selector = sel2 }).GetHashCode());
        baseProj.GetHashCode().Should().NotBe((baseProj with { SkipCount = 99 }).GetHashCode());
        baseProj.GetHashCode().Should().NotBe((baseProj with { TakeCount = 99 }).GetHashCode());
        baseProj.GetHashCode().Should().NotBe((baseProj with { IsDistinct = false }).GetHashCode());
        baseProj.GetHashCode().Should().NotBe((baseProj with { Tag = "p2" }).GetHashCode());
        baseProj.GetHashCode().Should().NotBe((baseProj with { Cursor = null }).GetHashCode());
        baseProj.GetHashCode().Should().NotBe((baseProj with { Criteria = [crit2] }).GetHashCode());
        baseProj.GetHashCode().Should().NotBe(baseProj.ResetOrderByDescending(e => e.Id).GetHashCode());
    }
}
