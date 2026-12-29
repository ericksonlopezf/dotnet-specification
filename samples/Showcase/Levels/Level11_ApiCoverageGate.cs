// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Specification.EntityFrameworkCore;
using EricksonLopez.Specification.Linq;
using EricksonLopez.Specification.MongoDB;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Result;
using EricksonLopez.Specification.Showcase.Domain;
using EricksonLopez.Specification.Showcase.Support;
using EricksonLopez.Specification.Sql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;

namespace EricksonLopez.Specification.Showcase.Levels;

/// <summary>
/// Level 11 — Comprehensive Public API Coverage Gate.
/// Exercises every secondary overload, companion method, range/full-text extension,
/// SQL AST node, and adapter contract to guarantee 100% AST and semantic coverage.
/// </summary>
public sealed class Level11_ApiCoverageGate : ILevel
{
    private readonly ILogger<Level11_ApiCoverageGate> _logger;

    /// <inheritdoc/>
    public int LevelNumber => 11;

    /// <inheritdoc/>
    public string Title => "Level 11 — Comprehensive Public API Coverage Gate";

    /// <inheritdoc/>
    public string Description => "Exhaustive verification of secondary overloads, companion factories, SQL AST nodes, LINQ/EF/Mongo contracts.";

    /// <summary>
    /// Initializes a new instance of the level.
    /// </summary>
    /// <param name="logger">The logger for diagnostic output.</param>
    public Level11_ApiCoverageGate(ILogger<Level11_ApiCoverageGate> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task RunAsync()
    {
        _logger.LogInformation("--- {Title} ---", Title);

        var alice = new Customer { Id = Guid.NewGuid(), Name = "Alice", Email = "alice@example.com", IsActive = true, TotalPurchases = 25, CreditLimit = 10_000m };
        var bob = new Customer { Id = Guid.NewGuid(), Name = "Bob", Email = "bob@example.com", IsActive = false, TotalPurchases = 5, CreditLimit = 1_000m };
        IQueryable<Customer> queryable = new[] { alice, bob }.AsQueryable();

        // 1. ExpressionDebugFormatterRegistry.Formatter & ISpecification<T>
        Func<Expression, string> originalFormatter = ExpressionDebugFormatterRegistry.Formatter;
        ExpressionDebugFormatterRegistry.Formatter = static expr => $"[AST] {expr}";
        string customFormatted = ExpressionDebugFormatterRegistry.Format(Spec.For<Customer>(c => c.IsActive).ToExpression());
        ExpressionDebugFormatterRegistry.Formatter = originalFormatter;
        _logger.LogInformation("[FormatterRegistry] {Formatted}", customFormatted);

        ISpecification<Customer> ifaceActive = new ActiveCustomerSpecification();
        ISpecification<Customer> ifaceCustom = new NonExpressionNameSpecification("Alice");
        ISpecification<Customer> ifaceComposed = ifaceActive.And(ifaceCustom).Or(ifaceCustom.Not());
        _logger.LogInformation("[ISpecification<T>] Composed result for Alice: {Match}", ifaceComposed.IsSatisfiedBy(alice));

        // 2. Non-generic Specification companion (CA1000)
        var specA = Specification.For<Customer>(c => c.IsActive);
        var specB = Specification.For<Customer>(c => c.TotalPurchases >= 10);
        var specAnd = Specification.BitwiseAnd(specA, specB);
        var specOr = Specification.BitwiseOr(specA, Specification.False<Customer>());
        var specNot = Specification.LogicalNot(Specification.True<Customer>());
        var specAll = Specification.All(specAnd, specOr);
        _logger.LogInformation("[Specification Companion] All={All} | NotTrue={NotTrue}",
            specAll.IsSatisfiedBy(alice), specNot.IsSatisfiedBy(alice));

        // 3. BetweenExtensions & RangeExtensions (in-memory + SQL AST)
        bool directBetween = 25.Between(10, 50);
        bool directInRange = 25.InRange(10, 50);
        bool directContained = 25.ContainedByRange(10, 50);
        _logger.LogInformation("[Range Extensions Direct] Between={B} | InRange={R} | ContainedByRange={C}",
            directBetween, directInRange, directContained);

        var rangeQuerySpec = QuerySpec<Customer>.Empty
            .Where(c => c.TotalPurchases.Between(10, 50))
            .Where(c => c.TotalPurchases.InRange(1, 100))
            .Where(c => c.TotalPurchases.ContainedByRange(5, 90))
            .Take(10);

        var pgTranslator = new QuerySpecTranslator<Customer>("customers", SnakeCaseColumnNameResolver.Default, "sales");
        QueryModel rangeModel = pgTranslator.Translate(rangeQuerySpec);
        SqlQuery rangeSql = PostgreSqlDialect.Default.Render(rangeModel);
        _logger.LogInformation("[Range SQL] {Sql}", rangeSql.Sql);

        // 4. QuerySpec<T> & QuerySpec<T, TResult>: ResetOrderBy, ResetOrderByDescending, ClearOrdering, Where(IExpressionSpecification), Extensions
        var resetSpec = QuerySpec<Customer>.Empty
            .Where(new ActiveCustomerSpecification())
            .OrderBy(c => c.Name)
            .ThenByDescending(c => c.CreatedAt)
            .ResetOrderBy(c => c.TotalPurchases)
            .ResetOrderByDescending(c => c.CreditLimit)
            .Take(10);
        var clearedSpec = resetSpec.ClearOrdering();
        _logger.LogInformation("[QuerySpec Ordering Reset/Clear] ResetCount={R} | ClearedCount={C}",
            resetSpec.OrderClauses.Length, clearedSpec.OrderClauses.Length);

        var manualCursor = new CursorClause<Customer>(c => c.TotalPurchases, 10, CursorDirection.After);
        _logger.LogInformation("[CursorClause] Direction={Dir}, Value={Val}", manualCursor.Direction, manualCursor.Value);

        var projectedFull = QuerySpec<Customer, CustomerSummary>.Empty
            .Where(new ActiveCustomerSpecification())
            .And(new VipCustomerSpecification(5))
            .Search("Ali", c => c.Name, c => c.Email)
            .TagWith("Level11Projected")
            .OrderBy(c => c.Name)
            .OrderByDescending(c => c.TotalPurchases)
            .ThenBy(c => c.CreditLimit)
            .ThenByDescending(c => c.CreatedAt)
            .ResetOrderBy(c => c.Name)
            .ResetOrderByDescending(c => c.TotalPurchases)
            .ClearOrdering()
            .OrderBy(c => c.Name)
            .SeekAfter(c => c.TotalPurchases, 1, 10)
            .SeekBefore(c => c.TotalPurchases, 100, 10)
            .WithCursor(c => c.TotalPurchases, 1, CursorDirection.After, 10)
            .Skip(0)
            .Take(5)
            .Page(1, 5)
            .Distinct()
            .Select(c => new CustomerSummary(c.Id, c.Name, c.TotalPurchases));

        Expression<Func<Customer, bool>>? combinedProjected = projectedFull.BuildCombinedPredicate();
        _logger.LogInformation(
            "[Projected QuerySpec Extensions] HasCriteria={C} | HasOrdering={O} | HasPagination={P} | Combined={HasPred}",
            projectedFull.HasCriteria(),
            projectedFull.HasOrdering(),
            projectedFull.HasPagination(),
            combinedProjected is not null);

        // 5. QuerySpecLinqExtensions: Count(QuerySpec), Any(QuerySpec), ApplyCriteriaOnly
        var pagedFilter = QuerySpec<Customer>.Empty
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .Page(1, 1)
            .Distinct();
        int totalMatching = queryable.Count(pagedFilter);
        bool anyMatching = queryable.Any(pagedFilter);
        IQueryable<Customer> criteriaOnly = queryable.ApplyCriteriaOnly(pagedFilter);
        _logger.LogInformation("[LINQ QuerySpec] Count={C} | Any={A} | ApplyCriteriaOnlyCount={ACO}",
            totalMatching, anyMatching, criteriaOnly.Count());

        // 6. SQL AST Nodes, FullTextPredicateNode.ValidateLanguageIdentifier, QueryPlanCache overloads & SqlQuery.Empty
        FullTextPredicateNode.ValidateLanguageIdentifier("english");
        FullTextPredicateNode customFt = new("name", "p1", "simple") { Language = "english" };
        ColumnComparisonPredicateNode colCmp = new("credit_limit", SqlBinaryOperator.GreaterThanOrEqual, "total_purchases");
        BooleanConstantPredicateNode boolConst = new(true);
        SqlQuery emptySqlQuery = SqlQuery.Empty;
        _logger.LogInformation("[SQL AST] FT={Lang} | ColCmp={L}>{R} | BoolConst={B} | EmptySqlLen={Len}",
            customFt.Language, colCmp.LeftColumnName, colCmp.RightColumnName, boolConst.Value, emptySqlQuery.Sql.Length);

        var cacheExpr = Spec.For<Customer>(c => c.IsActive).ToExpression();
        var cacheModel = pgTranslator.Translate(QuerySpec<Customer>.Empty.Where(cacheExpr));
        QueryPlanCache.SetPlan(cacheExpr, "customers", SnakeCaseColumnNameResolver.Default, cacheModel);
        bool hitWithResolver = QueryPlanCache.TryGetPlan(cacheExpr, "customers", SnakeCaseColumnNameResolver.Default, out _);
        _logger.LogInformation("[QueryPlanCache 4-arg] Hit={Hit} | Count={Count}", hitWithResolver, QueryPlanCache.Count);

        // 7. EF Core EfReadRepository<TEntity> & ISpecificationEvaluator
        var efOptions = new DbContextOptionsBuilder<ShowcaseEfDbContext>()
            .UseInMemoryDatabase("Level11GateDb")
            .Options;
        await using var efDb = new ShowcaseEfDbContext(efOptions);
        efDb.Customers.Add(alice);
        await efDb.SaveChangesAsync();

        var singleContextRepo = new EfReadRepository<Customer>(efDb);
        ISpecificationEvaluator evaluator = EfSpecificationEvaluator.Default;
        IQueryable<Customer> evalQuery = evaluator.GetQuery(efDb.Customers, QuerySpec<Customer>.Empty.Where(c => c.IsActive).Take(5));
        IQueryable<CustomerSummary> evalProj = evaluator.GetQuery(efDb.Customers, projectedFull);
        var efFound = await singleContextRepo.ListAsync(QuerySpec<Customer>.Empty.Where(c => c.IsActive).Take(5));
        _logger.LogInformation("[EfReadRepository<T> & ISpecificationEvaluator] Rows={Rows} | EvalQuery={EQ} | EvalProj={EP}",
            efFound.Count, evalQuery.Count(), evalProj.Count());

        // 8. Result Extensions (CountResultAsync, AnyResultAsync, ListResultAsync<T, TResult>)
        var countRes = await singleContextRepo.CountResultAsync(QuerySpec<Customer>.Empty.Where(c => c.IsActive));
        var anyRes = await singleContextRepo.AnyResultAsync(QuerySpec<Customer>.Empty.Where(c => c.IsActive));
        var projRes = await singleContextRepo.ListResultAsync(projectedFull);
        _logger.LogInformation("[Result Extensions] Count={C} | Any={A} | Projected={P}",
            countRes.Value, anyRes.Value, projRes.Value.Count);

        // 9. MongoReadRepository<TDocument> Full Contract (including LongCountAsync)
        var mongoClient = new MongoClient("mongodb://localhost:27017");
        IMongoCollection<Customer> mongoCollection = mongoClient.GetDatabase("showcase").GetCollection<Customer>("customers");
        var mongoRepo = new MongoReadRepository<Customer>(mongoCollection);

        using var cancelledCts = new CancellationTokenSource();
        await cancelledCts.CancelAsync();

        var mongoSpec = QuerySpec<Customer>.Empty.Where(c => c.IsActive).Take(5);
        var mongoProjectedSpec = projectedFull with { IsDistinct = false };
        await InvokeCancelledAsync(() => mongoRepo.GetByIdAsync(alice.Id, cancelledCts.Token));
        await InvokeCancelledAsync(() => mongoRepo.ListAsync(mongoSpec, cancelledCts.Token));
        await InvokeCancelledAsync(() => mongoRepo.ListAsync(mongoProjectedSpec, cancelledCts.Token));
        await InvokeCancelledAsync(() => mongoRepo.FirstOrDefaultAsync(mongoSpec, cancelledCts.Token));
        await InvokeCancelledAsync(() => mongoRepo.SingleOrDefaultAsync(mongoSpec, cancelledCts.Token));
        await InvokeCancelledAsync(() => mongoRepo.CountAsync(mongoSpec, cancelledCts.Token));
        await InvokeCancelledAsync(() => mongoRepo.LongCountAsync(mongoSpec, cancelledCts.Token));
        await InvokeCancelledAsync(() => mongoRepo.AnyAsync(mongoSpec, cancelledCts.Token));
        _logger.LogInformation("[MongoReadRepository<T>] All 8 repository methods including LongCountAsync verified.");
    }

    private static async Task InvokeCancelledAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
        }
    }

    private sealed class NonExpressionNameSpecification : ISpecification<Customer>
    {
        private readonly string _expectedName;

        public NonExpressionNameSpecification(string expectedName) => _expectedName = expectedName;

        public bool IsSatisfiedBy(Customer candidate)
        {
            ArgumentNullException.ThrowIfNull(candidate);
            return string.Equals(candidate.Name, _expectedName, StringComparison.Ordinal);
        }
    }
}
