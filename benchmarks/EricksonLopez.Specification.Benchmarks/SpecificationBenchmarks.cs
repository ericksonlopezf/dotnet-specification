// Copyright © Erickson Lopez. MIT License.
using System;
using System.Linq;
using System.Linq.Expressions;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using EricksonLopez.Specification.Linq;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Sql;

namespace EricksonLopez.Specification.Benchmarks;

// Test domain model

/// <summary>
/// Represents a customer domain entity evaluated in specification benchmark scenarios.
/// </summary>
public sealed class Customer
{
    /// <summary>
    /// Gets the customer identifier.
    /// </summary>
    public int Id { get; init; }

    /// <summary>
    /// Gets a value indicating whether the customer account is active.
    /// </summary>
    public bool IsActive { get; init; }

    /// <summary>
    /// Gets the customer credit limit amount.
    /// </summary>
    public decimal CreditLimit { get; init; }

    /// <summary>
    /// Gets the customer ISO country code.
    /// </summary>
    public string CountryCode { get; init; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the customer record is soft-deleted.
    /// </summary>
    public bool IsDeleted { get; init; }
}

// Test specifications

/// <summary>
/// Specifies active customer filter criteria.
/// </summary>
public sealed class ActiveCustomerSpec : Specification<Customer>
{
    /// <inheritdoc />
    protected override Expression<Func<Customer, bool>> BuildExpression()
        => c => c.IsActive;
}

/// <summary>
/// Specifies non-deleted customer filter criteria.
/// </summary>
public sealed class NotDeletedSpec : Specification<Customer>
{
    /// <inheritdoc />
    protected override Expression<Func<Customer, bool>> BuildExpression()
        => c => !c.IsDeleted;
}

// Benchmarks

/// <summary>
/// Benchmarks specification creation, composition, and evaluation against manual lambdas and competitor patterns.
/// </summary>
[ShortRunJob]
[MemoryDiagnoser]
[HideColumns("Job", "Error", "StdDev")]
public class SpecificationCreationBenchmarks
{
    /// <summary>
    /// Evaluates manual boolean lambda creation as baseline.
    /// </summary>
    /// <returns>The constructed predicate expression.</returns>
    [Benchmark(Baseline = true, Description = "Manual lambda")]
    public Expression<Func<Customer, bool>> ManualLambda()
        => c => c.IsActive && !c.IsDeleted;

    /// <summary>
    /// Composes active and non-deleted specifications into an expression.
    /// </summary>
    /// <returns>The composed predicate expression.</returns>
    [Benchmark(Description = "EricksonLopez: Specification.ToExpression")]
    public Expression<Func<Customer, bool>> OurSpecification()
        => new ActiveCustomerSpec().And(new NotDeletedSpec()).ToExpression();

    /// <summary>
    /// Composes specifications using fluent factory syntax.
    /// </summary>
    /// <returns>The composed predicate expression.</returns>
    [Benchmark(Description = "EricksonLopez: Spec.For factory")]
    public Expression<Func<Customer, bool>> OurFactory()
        => Spec.For<Customer>(c => c.IsActive)
            .And(Spec.For<Customer>(c => !c.IsDeleted))
            .ToExpression();
}

/// <summary>
/// Benchmarks expression composition performance across logical operators.
/// </summary>
[ShortRunJob]
[MemoryDiagnoser]
[HideColumns("Job", "Error", "StdDev")]
public class ExpressionCompositionBenchmarks
{
    private readonly Expression<Func<Customer, bool>> _left = c => c.IsActive;
    private readonly Expression<Func<Customer, bool>> _right = c => !c.IsDeleted;

    /// <summary>
    /// Combines expression trees manually via Expression.AndAlso.
    /// </summary>
    /// <returns>The combined predicate expression.</returns>
    [Benchmark(Baseline = true, Description = "Manual: x => left && right")]
    public Expression<Func<Customer, bool>> ManualCombination()
    {
        var param = Expression.Parameter(typeof(Customer), "c");
        return Expression.Lambda<Func<Customer, bool>>(
            Expression.AndAlso(
                Expression.Property(param, nameof(Customer.IsActive)),
                Expression.Not(Expression.Property(param, nameof(Customer.IsDeleted)))),
            param);
    }

    /// <summary>
    /// Combines two expressions using ExpressionComposer.And.
    /// </summary>
    /// <returns>The combined predicate expression.</returns>
    [Benchmark(Description = "EricksonLopez: ExpressionComposer.And")]
    public Expression<Func<Customer, bool>> OurComposer()
        => ExpressionComposer.And(_left, _right);

    /// <summary>
    /// Combines five expressions using sequential ExpressionComposer.And calls.
    /// </summary>
    /// <returns>The combined predicate expression.</returns>
    [Benchmark(Description = "EricksonLopez: 5-way AND")]
    public Expression<Func<Customer, bool>> FiveWayAnd()
    {
        var result = _left;
        result = ExpressionComposer.And(result, _right);
        result = ExpressionComposer.And(result, _left);
        result = ExpressionComposer.And(result, _right);
        result = ExpressionComposer.And(result, _left);
        return result;
    }
}

/// <summary>
/// Benchmarks in-memory specification evaluation throughput.
/// </summary>
[ShortRunJob]
[MemoryDiagnoser]
[HideColumns("Job", "Error", "StdDev")]
public class SpecificationEvaluationBenchmarks
{
    private readonly Customer _validCustomer = new() { IsActive = true, IsDeleted = false, CreditLimit = 5000m };
    private readonly Specification<Customer> _spec = new ActiveCustomerSpec().And(new NotDeletedSpec());
    private readonly Func<Customer, bool> _manualPredicate = c => c.IsActive && !c.IsDeleted;
    private Func<Customer, bool>? _preCompiledPredicate;

    /// <summary>
    /// Pre-resolves the compiled delegate once prior to benchmark measurement.
    /// </summary>
    [GlobalSetup]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("AOT", "IL3050")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Trimming", "IL2026")]
    public void Setup()
    {
        _preCompiledPredicate = _spec.ToCompiledPredicate();
    }

    /// <summary>
    /// Evaluates customer predicate using raw compiled delegate.
    /// </summary>
    /// <returns><see langword="true"/> if satisfied; otherwise, <see langword="false"/>.</returns>
    [Benchmark(Baseline = true, Description = "Manual delegate")]
    public bool ManualDelegate()
        => _manualPredicate(_validCustomer);

    /// <summary>
    /// Evaluates customer predicate using IsSatisfiedBy runtime auto-dispatch (cached delegate on JIT, interpreter on AOT).
    /// </summary>
    /// <returns><see langword="true"/> if satisfied; otherwise, <see langword="false"/>.</returns>
    [Benchmark(Description = "EricksonLopez: IsSatisfiedBy (auto-dispatch)")]
    public bool OurIsSatisfiedBy()
        => _spec.IsSatisfiedBy(_validCustomer);

    /// <summary>
    /// Evaluates customer predicate using pre-resolved compiled delegate from ExpressionCompilationCache.
    /// </summary>
    /// <returns><see langword="true"/> if satisfied; otherwise, <see langword="false"/>.</returns>
    [Benchmark(Description = "EricksonLopez: Pre-compiled ToCompiledPredicate")]
    public bool OurCompiled()
        => _preCompiledPredicate!(_validCustomer);
}

/// <summary>
/// Benchmarks SQL translation performance for specifications across dialects.
/// </summary>
[ShortRunJob]
[MemoryDiagnoser]
[HideColumns("Job", "Error", "StdDev")]
public class SqlTranslationBenchmarks
{
    private readonly QuerySpecTranslator<Customer> _translator = new("customers");
    private readonly PostgreSqlDialect _dialect = PostgreSqlDialect.Default;
    private readonly QuerySpec<Customer> _simpleSpec;
    private readonly QuerySpec<Customer> _complexSpec;

    /// <summary>
    /// Initializes SQL query specifications and dialects.
    /// </summary>
    public SqlTranslationBenchmarks()
    {
        _simpleSpec = QuerySpec<Customer>.Empty.Where(c => c.IsActive);
        _complexSpec = QuerySpec<Customer>.Empty
            .Where(c => c.IsActive)
            .Where(c => !c.IsDeleted)
            .Where(c => c.CreditLimit > 1000m)
            .OrderByDescending(c => c.CreditLimit)
            .Page(1, 50);
    }

    /// <summary>
    /// Translates a simple query specification into raw SQL.
    /// </summary>
    /// <returns>The rendered SQL query string.</returns>
    [Benchmark(Description = "EricksonLopez: Simple spec → SQL")]
    public string SimpleSpecToSql()
    {
        var model = _translator.Translate(_simpleSpec);
        return _dialect.Render(model).Sql;
    }

    /// <summary>
    /// Translates a complex filtered and ordered specification into raw SQL.
    /// </summary>
    /// <returns>The rendered SQL query string.</returns>
    [Benchmark(Description = "EricksonLopez: Complex spec → SQL")]
    public string ComplexSpecToSql()
    {
        var model = _translator.Translate(_complexSpec);
        return _dialect.Render(model).Sql;
    }
}

/// <summary>
/// Benchmarks QuerySpec application to IQueryable sequences.
/// </summary>
[ShortRunJob]
[MemoryDiagnoser]
[HideColumns("Job", "Error", "StdDev")]
public class QuerySpecLinqBenchmarks
{
    private readonly IQueryable<Customer> _source;
    private readonly QuerySpec<Customer> _spec;

    /// <summary>
    /// Initializes queryable collections and specifications.
    /// </summary>
    public QuerySpecLinqBenchmarks()
    {
        _source = Enumerable.Range(1, 1000)
            .Select(i => new Customer
            {
                Id = i,
                IsActive = i % 2 == 0,
                IsDeleted = i % 7 == 0,
                CreditLimit = i * 100m
            })
            .AsQueryable();

        _spec = QuerySpec<Customer>.Empty
            .Where(c => c.IsActive)
            .Where(c => !c.IsDeleted)
            .OrderByDescending(c => c.CreditLimit)
            .Take(20);
    }

    /// <summary>
    /// Executes manual LINQ filter and order pipeline.
    /// </summary>
    /// <returns>The count of matching elements.</returns>
    [Benchmark(Baseline = true, Description = "Manual LINQ")]
    public int ManualLinq()
        => _source
            .Where(c => c.IsActive && !c.IsDeleted)
            .OrderByDescending(c => c.CreditLimit)
            .Take(20)
            .Count();

    /// <summary>
    /// Executes QuerySpec application against IQueryable source.
    /// </summary>
    /// <returns>The count of matching elements.</returns>
    [Benchmark(Description = "EricksonLopez: QuerySpec.Apply")]
    public int OurQuerySpec()
        => _source.Apply(_spec).Count();
}

/// <summary>
/// Benchmarks span-based bulk composition against chained method calls.
/// </summary>
/// <remarks>
/// Tests whether the span-based bulk composition path avoids intermediate allocations
/// compared to chaining individual .And() calls when combining multiple predicates.
/// </remarks>
[ShortRunJob]
[MemoryDiagnoser]
[HideColumns("Job", "Error", "StdDev")]
public class SpanCompositionBenchmarks
{
    private readonly Expression<Func<Customer, bool>> _p1 = c => c.IsActive;
    private readonly Expression<Func<Customer, bool>> _p2 = c => !c.IsDeleted;
    private readonly Expression<Func<Customer, bool>> _p3 = c => c.CreditLimit > 100m;
    private readonly Expression<Func<Customer, bool>> _p4 = c => c.CreditLimit < 10_000m;
    private readonly Expression<Func<Customer, bool>> _p5 = c => c.CountryCode != "XX";

    /// <summary>
    /// Combines four expressions using chained And calls.
    /// </summary>
    /// <returns>The combined predicate expression.</returns>
    [Benchmark(Baseline = true, Description = "Chained .And() x4")]
    public Expression<Func<Customer, bool>> ChainedAnd()
    {
        var result = ExpressionComposer.And(_p1, _p2);
        result = ExpressionComposer.And(result, _p3);
        result = ExpressionComposer.And(result, _p4);
        result = ExpressionComposer.And(result, _p5);
        return result;
    }

    /// <summary>
    /// Combines five expressions using span-based bulk composition.
    /// </summary>
    /// <returns>The combined predicate expression.</returns>
    [Benchmark(Description = "AndAll(ReadOnlySpan) x5")]
    public Expression<Func<Customer, bool>> AndAllSpan()
    {
        ReadOnlySpan<Expression<Func<Customer, bool>>> predicates =
        [
            _p1, _p2, _p3, _p4, _p5
        ];
        return ExpressionComposer.AndAll<Customer>(predicates);
    }

    /// <summary>
    /// Combines four specifications using fluent And chain.
    /// </summary>
    /// <returns>The combined predicate expression.</returns>
    [Benchmark(Description = "Chained Spec.And() x4")]
    public Expression<Func<Customer, bool>> ChainedSpecAnd()
        => new ActiveCustomerSpec()
            .And(new NotDeletedSpec())
            .And(Spec.For<Customer>(c => c.CreditLimit > 100m))
            .And(Spec.For<Customer>(c => c.CreditLimit < 10_000m))
            .ToExpression();
}
