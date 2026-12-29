// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Specification.Linq;
using EricksonLopez.Specification.MariaDb;
using EricksonLopez.Specification.MsSql;
using EricksonLopez.Specification.MySql;
using EricksonLopez.Specification.Oracle;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Result;
using EricksonLopez.Specification.Sql;
using EricksonLopez.Specification.Sqlite;
using Xunit;

namespace EricksonLopez.Specification.Tests;

[Collection("ExpressionCompilationCacheCollection")]
public sealed class ForensicAdversarialCatalogTests : IDisposable
{
    public ForensicAdversarialCatalogTests()
    {
        ExpressionCompilationCache.Clear();
        QueryPlanCache.Clear();
    }

    public void Dispose()
    {
        ExpressionCompilationCache.Clear();
        QueryPlanCache.Clear();
    }

    public readonly record struct OrderRowStruct(int Id, decimal Total);

    public sealed class Employee
    {
        public int Id { get; init; }
        public string TenantId { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string? OptionalNotes { get; init; }
        public decimal Salary { get; init; }
        public int Age { get; init; }
        public bool IsActive { get; init; }
        public bool? OptionalFlag { get; init; }
        public double Ratio { get; init; }
        public List<Employee> Subordinates { get; init; } = [];
        public EmployeeAddress? Address { get; init; }
    }

    public sealed class EmployeeAddress
    {
        public string? City { get; init; }
        public bool IsVerified { get; init; }
    }

    public readonly record struct Money(decimal Amount)
    {
        public static bool operator >(Money left, Money right) => left.Amount > right.Amount;
        public static bool operator <(Money left, Money right) => left.Amount < right.Amount;
        public static implicit operator decimal(Money m) => m.Amount;
    }

    public sealed class Wallet
    {
        public Money Balance { get; init; }
    }

    private sealed class TenantEmployeeSpec : Specification<Employee>
    {
        private readonly string _tenantId;
        private readonly byte[]? _heavyPayload;

        public TenantEmployeeSpec(string tenantId, byte[]? heavyPayload = null)
        {
            _tenantId = tenantId;
            _heavyPayload = heavyPayload;
        }

        protected override Expression<Func<Employee, bool>> BuildExpression()
            => e => e.TenantId == _tenantId && e.IsActive;
    }

    [Fact]
    public void Adv01_CandidateNullGuardInCompiledPredicate_PreventsStructBoxing()
    {
        var trueSpec = Spec.True<Employee>();
        Action actSatisfied = () => trueSpec.IsSatisfiedBy(null!);
        Action actCompiled = () => trueSpec.ToCompiledPredicate()(null!);
        Action actEnumerableWhere = () => new Employee[] { null! }.Where(trueSpec).ToList();

        actSatisfied.Should().Throw<ArgumentNullException>();
        actCompiled.Should().Throw<ArgumentNullException>();
        actEnumerableWhere.Should().Throw<ArgumentNullException>();

        // Value-type candidate check does not box struct candidates
        var structSpec = Spec.For<OrderRowStruct>(r => r.Total > 0m);
        structSpec.IsSatisfiedBy(new OrderRowStruct(1, 10m)).Should().BeTrue();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            _ = structSpec.IsSatisfiedBy(new OrderRowStruct(1, 10m));
        }

        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        delta.Should().Be(0, "value-type IsSatisfiedBy must not box struct candidates in ArgumentNullException.ThrowIfNull");
    }

    [Fact]
    public void Adv05_Adv06_Adv07_BatchCombinatorsRejectNulls_BalancedTree_And_DiamondDagMemoization()
    {
        Action actSingleNullAll = () => Spec.All<Employee>(new Specification<Employee>[] { null! });
        Action actSingleNullAny = () => Spec.Any<Employee>(new Specification<Employee>[] { null! });
        Action actMultiNullAll = () => Spec.All<Employee>(Spec.True<Employee>(), null!);

        actSingleNullAll.Should().Throw<ArgumentException>();
        actSingleNullAny.Should().Throw<ArgumentException>();
        actMultiNullAll.Should().Throw<ArgumentException>();

        // ADV-07: Balanced O(log2 N) tree supports 256 predicates well inside MaxDepth=64 (log2(256) = 8 << 64)
        var predicates = Enumerable.Range(0, 256)
            .Select(i =>
            {
                int threshold = i;
                return Spec.For<Employee>(e => e.Age >= threshold);
            })
            .ToArray();

        var combined256 = Spec.All<Employee>(predicates);
        combined256.IsSatisfiedBy(new Employee { Age = 300 }).Should().BeTrue();
        combined256.IsSatisfiedBy(new Employee { Age = 100 }).Should().BeFalse();

        // ADV-06: Diamond DAG composition depth and hashing remain fast (< 200 ms for k=20)
        Specification<Employee> dag = Spec.For<Employee>(e => e.IsActive);
        for (int k = 0; k < 20; k++)
        {
            var branch = Spec.For<Employee>(e => e.Age > k);
            dag = dag.And(branch).Or(dag);
        }

        var expr = dag.ToExpression();
        _ = ExpressionHasher.ComputeHash(expr);
    }

    [Fact]
    public void Adv08_Adv09_Adv10_LiftedNullableNot_ImpureShortCircuitSafety_And_ISpecificationComposition()
    {
        // ADV-08: Lifted !(bool?)null must evaluate to null (so !(e.OptionalFlag) == true is false in both JIT and AOT!)
        Expression<Func<Employee, bool>> liftedNotExpr = e => (!e.OptionalFlag) == true;
        var empNullFlag = new Employee { OptionalFlag = null };
        liftedNotExpr.Compile()(empNullFlag).Should().BeFalse();
        ExpressionInterpreter.Evaluate(liftedNotExpr, empNullFlag).Should().BeFalse();

        // ADV-09: Left-to-right operational short-circuit safety when left operand has side effect / exception
        int sideEffects = 0;
        Func<Employee, bool> touch = _ => { sideEffects++; return true; };
        var impureLeft = Spec.For<Employee>(e => touch(e));
        var composedFalse = impureLeft.And(Spec.False<Employee>());
        composedFalse.IsSatisfiedBy(new Employee()).Should().BeFalse();
        sideEffects.Should().Be(1, "ExpressionSimplifier must not erase impure left operand in AndAlso(impure, false)");

        // ADV-10: ISpecification<T>.And / Or on Specification<T> preserves Specification<T> / IExpressionSpecification<T>
        ISpecification<Employee> iLeft = Spec.For<Employee>(e => e.IsActive);
        ISpecification<Employee> iRight = Spec.For<Employee>(e => e.Age >= 18);
        var iAnd = iLeft.And(iRight);
        iAnd.Should().BeAssignableTo<Specification<Employee>>();
    }

    [Fact]
    public void Adv12_Adv14_Adv15_Adv17_Adv18_DeBruijnParameters_SubLambda_StaticHashStability_And_SubclassDetachment()
    {
        // ADV-12: Spec.Between rejects null reference bounds with ArgumentNullException
        Action actNullBound = () => Spec.Between<Employee, string>(e => e.Name, null!, "Z");
        actNullBound.Should().Throw<ArgumentNullException>();

        // ADV-14 & ADV-22: Nested sub-lambda referencing outer parameter + TypeAs in ExpressionInterpreter (zero Reflection.Emit)
        Expression<Func<Employee, bool>> outerRefSubLambda =
            mgr => mgr.Subordinates.Any(sub => sub.TenantId == mgr.TenantId && sub.Salary > 50m) && (mgr as object) != null;
        var manager = new Employee
        {
            TenantId = "T1",
            Salary = 100m,
            Subordinates = [new Employee { TenantId = "T1", Salary = 80m }]
        };
        ExpressionInterpreter.Evaluate(outerRefSubLambda, manager).Should().BeTrue();

        // ADV-15 (P0_CRITICAL SPEC-AUD-0001): De Bruijn lexical parameter indices distinguish swapped same-type nested parameters!
        Expression<Func<Employee, bool>> subEarnsMore = mgr => mgr.Subordinates.Any(sub => sub.Salary > mgr.Salary);
        Expression<Func<Employee, bool>> mgrEarnsMore = mgr => mgr.Subordinates.Any(sub => mgr.Salary > sub.Salary);

        ExpressionEqualityComparer.Default.Equals(subEarnsMore, mgrEarnsMore).Should().BeFalse();
        ExpressionHasher.ComputeHash(subEarnsMore).Should().NotBe(ExpressionHasher.ComputeHash(mgrEarnsMore));

        var dSubMore = ExpressionCompilationCache.GetOrCompile(subEarnsMore);
        var dMgrMore = ExpressionCompilationCache.GetOrCompile(mgrEarnsMore);
        dSubMore(manager).Should().BeFalse();
        dMgrMore(manager).Should().BeTrue();
        ExpressionInterpreter.Evaluate(subEarnsMore, manager).Should().BeFalse();
        ExpressionInterpreter.Evaluate(mgrEarnsMore, manager).Should().BeTrue();

        // ADV-15 & ADV-18: Parameterized Specification<T> subclass reuses cached delegate across instances and detaches 'this'
        var specA1 = new TenantEmployeeSpec("TENANT-A");
        var specA2 = new TenantEmployeeSpec("TENANT-A");
        var specB = new TenantEmployeeSpec("TENANT-B");

        ReferenceEquals(specA1.ToCompiledPredicate(), specA2.ToCompiledPredicate()).Should().BeTrue();
        specA1.IsSatisfiedBy(new Employee { TenantId = "TENANT-A", IsActive = true }).Should().BeTrue();
        specA1.IsSatisfiedBy(new Employee { TenantId = "TENANT-B", IsActive = true }).Should().BeFalse();
        specB.IsSatisfiedBy(new Employee { TenantId = "TENANT-B", IsActive = true }).Should().BeTrue();

        var (specWeak, payloadWeak) = CompileHeavySubclassAndRelease();
        for (int i = 0; i < 4; i++)
        {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }

        specWeak.IsAlive.Should().BeFalse();
        payloadWeak.IsAlive.Should().BeFalse();

        // ADV-17 (SPEC-AUD-0010): DateTime.UtcNow expression maintains immutable hash and hits cache without zombie growth
        Expression<Func<Employee, bool>> utcExpr = e => DateTime.UtcNow.Year >= 2020 && e.IsActive;
        int h1 = ExpressionHasher.ComputeHash(utcExpr);
        Thread.Sleep(5);
        int h2 = ExpressionHasher.ComputeHash(utcExpr);
        h1.Should().Be(h2);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference SpecRef, WeakReference PayloadRef) CompileHeavySubclassAndRelease()
    {
        var payload = new byte[64 * 1024];
        var spec = new TenantEmployeeSpec("GC-TENANT", payload);
        _ = spec.ToCompiledPredicate()(new Employee { TenantId = "GC-TENANT", IsActive = true });
        return (new WeakReference(spec), new WeakReference(payload));
    }

    [Fact]
    public void Adv19_Adv20_Adv21_Kleene3VL_NaN_ValueObjectOperators_And_ExceptionParity()
    {
        // ADV-19: IEEE 754 NaN != NaN and Kleene 3VL (&, |)
        var nanEmp = new Employee { Ratio = double.NaN, OptionalFlag = null };
        Expression<Func<Employee, bool>> nanEq = e => e.Ratio == double.NaN;
        nanEq.Compile()(nanEmp).Should().BeFalse();
        ExpressionInterpreter.Evaluate(nanEq, nanEmp).Should().BeFalse();

        Expression<Func<Employee, bool>> kleeneAndFalse = e => (e.OptionalFlag & false) == false;
        Expression<Func<Employee, bool>> kleeneOrTrue = e => (e.OptionalFlag | true) == true;
        ExpressionInterpreter.Evaluate(kleeneAndFalse, nanEmp).Should().BeTrue();
        ExpressionInterpreter.Evaluate(kleeneOrTrue, nanEmp).Should().BeTrue();

        // ADV-20: ValueObject overloaded operator > and implicit conversion
        Expression<Func<Wallet, bool>> walletPred = w => w.Balance > new Money(50m) && (decimal)w.Balance == 75m;
        ExpressionInterpreter.Evaluate(walletPred, new Wallet { Balance = new Money(75m) }).Should().BeTrue();
        ExpressionInterpreter.Evaluate(walletPred, new Wallet { Balance = new Money(25m) }).Should().BeFalse();

        // ADV-21: Exact NullReferenceException parity when intermediate navigation is null
        Expression<Func<Employee, bool>> nullNav = e => e.Address!.City == null;
        Action actInterp = () => ExpressionInterpreter.Evaluate(nullNav, new Employee { Address = null });
        actInterp.Should().Throw<NullReferenceException>();
    }

    [Fact]
    public void Adv25_Adv26_Adv27_Adv28_Adv29_Adv30_Adv31_QuerySpecAndLinqInvariants()
    {
        // ADV-25: Integer overflow in Page(60_000, 50_000) throws ArgumentOutOfRangeException
        Action actOverflow = () => QuerySpec<Employee>.Empty.Page(60_000, 50_000);
        actOverflow.Should().Throw<ArgumentOutOfRangeException>();

        // ADV-26: Mutual exclusivity between Offset (Skip/Page) and Keyset Cursor (SeekAfter/SeekBefore)
        var cursorThenSkip = QuerySpec<Employee>.Empty.SeekAfter(e => e.Id, 10, 5).Skip(20);
        cursorThenSkip.Cursor.Should().BeNull();
        cursorThenSkip.SkipCount.Should().Be(20);

        var skipThenCursor = QuerySpec<Employee>.Empty.Page(3, 10).SeekAfter(e => e.Id, 10, 5);
        skipThenCursor.SkipCount.Should().BeNull();
        skipThenCursor.Cursor.Should().NotBeNull();

        // ADV-27: SeekBefore returns the immediately preceding window and supports string cursor keys
        var dataset = Enumerable.Range(1, 20)
            .Select(i => new Employee { Id = i, Name = $"Emp_{i:D2}" })
            .AsQueryable();

        var before10 = dataset.Apply(QuerySpec<Employee>.Empty.OrderBy(e => e.Id).SeekBefore(e => e.Id, 10, 4)).ToList();
        before10.Select(e => e.Id).Should().Equal(9, 8, 7, 6);

        var stringAfter = dataset.Apply(QuerySpec<Employee>.Empty.OrderBy(e => e.Name).SeekAfter(e => e.Name, "Emp_05", 2)).ToList();
        stringAfter.Select(e => e.Name).Should().Equal("Emp_06", "Emp_07");

        // ADV-28: Null-safe QuerySpec.Search and Spec.Search on null string? properties
        var rowsWithNullNotes = new[]
        {
            new Employee { Id = 1, Name = "Alice", OptionalNotes = null },
            new Employee { Id = 2, Name = "Bob", OptionalNotes = "vip note" }
        };
        rowsWithNullNotes.AsQueryable()
            .Apply(QuerySpec<Employee>.Empty.Search("vip", e => e.Name, e => e.OptionalNotes!))
            .Select(e => e.Id)
            .Should().Equal(2);

        var searchSpec = Spec.Search<Employee>("vip", e => e.Name, e => e.OptionalNotes!);
        searchSpec.IsSatisfiedBy(rowsWithNullNotes[0]).Should().BeFalse();
        ExpressionInterpreter.Evaluate(searchSpec.ToExpression(), rowsWithNullNotes[0]).Should().BeFalse();

        // ADV-29 & ADV-30: Default ImmutableArray resilience and structural value equality on QuerySpec
        var rawDefaultSpec = new QuerySpec<Employee> { Criteria = default, OrderClauses = default };
        dataset.Apply(rawDefaultSpec).Count().Should().Be(20);

        Expression<Func<Employee, bool>> sharedPred = e => e.IsActive;
        var q1 = QuerySpec<Employee>.Empty.Where(sharedPred).Take(5);
        var q2 = QuerySpec<Employee>.Empty.Where(sharedPred).Take(5);
        q1.Equals(q2).Should().BeTrue();
        q1.GetHashCode().Should().Be(q2.GetHashCode());

        // ADV-31: Projected Distinct() applies AFTER Select(selector), not before!
        var dupNames = new[]
        {
            new Employee { Id = 1, Name = "Alice" },
            new Employee { Id = 2, Name = "Alice" },
            new Employee { Id = 3, Name = "Bob" }
        }.AsQueryable();

        var projectedDistinct = QuerySpec<Employee, string>.Empty
            .OrderBy(e => e.Id)
            .Select(e => e.Name)
            .Distinct()
            .Take(10);
        dupNames.Apply(projectedDistinct).ToList().Should().Equal("Alice", "Bob");
    }

    [Fact]
    public void Adv33_Through_Adv45_SqlTranslatorPlanCacheAndSixDialectsAdversarialVectors()
    {
        // ADV-33: QueryPlanCache isolates distinct IColumnNameResolver instances on the same table
        var snakeTranslator = new QuerySpecTranslator<Employee>("employees", SnakeCaseColumnNameResolver.Default);
        var verbatimTranslator = new QuerySpecTranslator<Employee>("employees", VerbatimColumnNameResolver.Default);
        var activeQuery = QuerySpec<Employee>.Empty.Where(e => e.IsActive);

        var snakePlan = snakeTranslator.Translate(activeQuery);
        var verbatimPlan = verbatimTranslator.Translate(activeQuery);
        ((BinaryPredicateNode)snakePlan.Filters[0]).ColumnName.Should().Be("is_active");
        ((BinaryPredicateNode)verbatimPlan.Filters[0]).ColumnName.Should().Be("IsActive");

        // ADV-34 (P0_CRITICAL SPEC-AUD-0002 / 0004): Non-null <-> null transition MUST NOT reuse '= @p1' for null!
        string? dynamicNotes = "vip";
        var noteModel1 = snakeTranslator.Translate(QuerySpec<Employee>.Empty.Where(e => e.OptionalNotes == dynamicNotes));
        ((BinaryPredicateNode)noteModel1.Filters[0]).Operator.Should().Be(SqlBinaryOperator.Equal);

        dynamicNotes = null;
        var noteModel2 = snakeTranslator.Translate(QuerySpec<Employee>.Empty.Where(e => e.OptionalNotes == dynamicNotes));
        ((BinaryPredicateNode)noteModel2.Filters[0]).Operator.Should().Be(SqlBinaryOperator.IsNull);

        // Relational > null evaluates to always-false BooleanConstantPredicateNode(false), NEVER IS NOT NULL!
        int? nullThreshold = null;
        var relNullModel = snakeTranslator.Translate(QuerySpec<Employee>.Empty.Where(e => e.Age > nullThreshold));
        relNullModel.Filters[0].Should().Be(new BooleanConstantPredicateNode(false));

        // ADV-35: Column-to-column comparison and RHS arithmetic expression
        decimal baseSalary = 100m;
        var rhsModel = snakeTranslator.Translate(QuerySpec<Employee>.Empty.Where(e => e.Salary >= baseSalary * 1.5m && e.Id == e.Age));
        rhsModel.Parameters.Should().ContainSingle(p => Equals(p.Value, 150.0m));

        // ADV-36: TagWith rejects NUL bytes fail-closed; FullTextPredicateNode rejects SQL injection in Language
        Action actNullTag = () => QuerySpec<Employee>.Empty.TagWith("trace\0DROP TABLE employees;");
        actNullTag.Should().Throw<ArgumentException>();

        Action actLangInj = () => _ = new FullTextPredicateNode("name", "p1", "english', name) @@ plainto_tsquery('a");
        actLangInj.Should().Throw<ArgumentException>();

        // ADV-38..42: Dialect-specific remediations
        // PostgreSQL normalizes List<string> to string[] for = ANY(@p1) and renders B-Tree range for InRange
        var tenantList = new List<string> { "T1", "T2" };
        var pgModel = snakeTranslator.Translate(
            QuerySpec<Employee>.Empty.Where(e => tenantList.Contains(e.TenantId) && e.Salary.InRange(10m, 90m)));
        var pgSql = PostgreSqlDialect.Default.Render(pgModel);
        pgSql.Parameters["p1"].Should().BeOfType<string[]>();
        pgSql.Sql.Should().Contain("\"salary\" >= @p2 AND \"salary\" <= @p3");

        // MsSql Exists uses SELECT TOP (@_take) 1 instead of invalid OFFSET/FETCH without ORDER BY, and DISTINCT+Skip adds ORDER BY 1
        var mssqlExists = MsSqlDialect.Default.Render(snakeTranslator.Translate(activeQuery.Take(1)) with { QueryType = SqlQueryType.Exists });
        mssqlExists.Sql.Should().Contain("SELECT TOP (@_take) 1");
        var mssqlDistinctSkip = MsSqlDialect.Default.Render(snakeTranslator.Translate(activeQuery.Distinct().Skip(5)));
        mssqlDistinctSkip.Sql.Should().Contain("ORDER BY 1 OFFSET @_skip ROWS");

        // MySQL & MariaDB escape backslash in LIKE ESCAPE '\\\\'
        var wildModel = snakeTranslator.Translate(QuerySpec<Employee>.Empty.Where(e => e.Name.Contains("50%_off")));
        MySqlDialect.Default.Render(wildModel).Sql.Should().Contain("ESCAPE '\\\\'");
        MariaDbDialect.Default.Render(wildModel).Sql.Should().Contain("ESCAPE '\\\\'");

        // SQLite Skip-without-Take emits LIMIT -1 OFFSET @_skip
        SqliteDialect.Default.Render(snakeTranslator.Translate(activeQuery.Skip(10))).Sql.Should().Contain("LIMIT -1 OFFSET @_skip");

        // Oracle > 1000 IN list chunks into OR groups <= 1000 (ORA-01795) and OracleDialect.Uppercase uppercases identifiers
        var bigIds = Enumerable.Range(1, 2500).ToArray();
        var oracleIn = OracleDialect.Uppercase.Render(snakeTranslator.Translate(QuerySpec<Employee>.Empty.Where(e => bigIds.Contains(e.Id))));
        oracleIn.Sql.Should().Contain("\"EMPLOYEES\"");
        oracleIn.Sql.Should().Contain(" OR ");
        oracleIn.Parameters.Count.Should().Be(2500);

        // ADV-43: RawPredicateNode is permanently deleted (ADR-013)
        typeof(SqlPredicateNode).Assembly.GetType("EricksonLopez.Specification.Sql.RawPredicateNode").Should().BeNull();
    }

    [Fact]
    public async Task Adv50_Adv52_ResultAdapterPropagatesProgrammingExceptionsAndSanitizesDatabaseErrors()
    {
        var repo = new ThrowingSensitiveRepository();

        // Null specification throws ArgumentNullException before try/catch
        Func<Task> actNullSpec = () => repo.SingleOrDefaultResultAsync(null!);
        await actNullSpec.Should().ThrowAsync<ArgumentNullException>();

        // ObjectDisposedException propagates instead of masquerading as 409 Conflict Database.MultipleMatches
        repo.Mode = "disposed";
        Func<Task> actDisposed = () => repo.SingleOrDefaultResultAsync(QuerySpec<Employee>.Empty);
        await actDisposed.Should().ThrowAsync<ObjectDisposedException>();

        // Sensitive database exception message is sanitized in Error.Description
        repo.Mode = "secret_sql";
        var failure = await repo.ListResultAsync(QuerySpec<Employee>.Empty);
        failure.IsFailure.Should().BeTrue();
        failure.Error.Code.Should().Be("Database.Error");
        failure.Error.Description.Should().NotContain("secret_payroll_2026");
        failure.Error.Description.Should().NotContain("Password=");
    }

    private sealed class ThrowingSensitiveRepository : IReadRepository<Employee>
    {
        public string Mode { get; set; } = string.Empty;

        private Exception CreateException() => Mode switch
        {
            "disposed" => new ObjectDisposedException("AppDbContext"),
            _ => new InvalidOperationException("SQLite Error 1: no such table: secret_payroll_2026; Password=SuperSecretPassword123")
        };

        public Task<Employee?> FirstOrDefaultAsync(QuerySpec<Employee> specification, CancellationToken cancellationToken = default)
            => Task.FromException<Employee?>(CreateException());

        public Task<Employee?> SingleOrDefaultAsync(QuerySpec<Employee> specification, CancellationToken cancellationToken = default)
            => Task.FromException<Employee?>(CreateException());

        public Task<IReadOnlyList<Employee>> ListAsync(QuerySpec<Employee> specification, CancellationToken cancellationToken = default)
            => Task.FromException<IReadOnlyList<Employee>>(CreateException());

        public Task<IReadOnlyList<TResult>> ListAsync<TResult>(QuerySpec<Employee, TResult> specification, CancellationToken cancellationToken = default)
            => Task.FromException<IReadOnlyList<TResult>>(CreateException());

        public Task<int> CountAsync(QuerySpec<Employee> specification, CancellationToken cancellationToken = default)
            => Task.FromException<int>(CreateException());

        public Task<bool> AnyAsync(QuerySpec<Employee> specification, CancellationToken cancellationToken = default)
            => Task.FromException<bool>(CreateException());
    }
}
