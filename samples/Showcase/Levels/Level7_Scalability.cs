// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using EricksonLopez.Specification.Diagnostics;
using EricksonLopez.Specification.Showcase.Domain;
using Microsoft.Extensions.Logging;

namespace EricksonLopez.Specification.Showcase.Levels;

/// <summary>
/// Level 7 — Scalability and Performance.
/// Demonstrates internal engine performance components:
/// <see cref="ExpressionHasher"/>, <see cref="ExpressionSimplifier"/>,
/// <see cref="ExpressionCompilationCache"/>, <see cref="ExpressionInterpreter"/>,
/// <see cref="ExpressionComposer"/> (AndAll/OrAny), and <see cref="SpecificationDiagnostics"/> (OTel).
/// Also includes <c>Specification&lt;T&gt;.ToCompiledPredicate()</c> for JIT evaluation.
/// </summary>
public sealed class Level7_Scalability : ILevel
{
    private readonly ILogger<Level7_Scalability> _logger;

    /// <inheritdoc/>
    public int LevelNumber => 7;

    /// <inheritdoc/>
    public string Title => "Level 07 — Scalability, AST Engine & Observability";

    /// <inheritdoc/>
    public string Description => "ExpressionHasher, ExpressionSimplifier, ExpressionCompilationCache, ExpressionInterpreter, ExpressionComposer, OpenTelemetry.";

    /// <summary>
    /// Initializes a new instance of the level.
    /// </summary>
    /// <param name="logger">The logger for diagnostic output.</param>
    public Level7_Scalability(ILogger<Level7_Scalability> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc/>
    public Task RunAsync()
    {
        _logger.LogInformation("--- {Title} ---", Title);

        // 1. Specification Expression Creation
        var spec = Spec.For<Customer>(c => c.IsActive && c.TotalPurchases > 10);
        var expr = spec.ToExpression();

        _logger.LogInformation("[Specification] Expression: {E}", expr);

        // 3. ExpressionCompilationCache.GetOrCompile (JIT runtime only)
        //    NOTE: RequiresDynamicCode — guarded for AOT-clean build.
        var customer = new Customer { IsActive = true, TotalPurchases = 15 };
        if (RuntimeFeature.IsDynamicCodeCompiled)
        {
            DemonstrateJitCompilationCache(expr, customer);
        }

        // 4. ExpressionInterpreter.Evaluate
        //    Interpreted evaluation without IL generation — 100% Native AOT safe.
        bool interpretedResult = ExpressionInterpreter.Evaluate(expr, customer);
        _logger.LogInformation("[ExpressionInterpreter] Interpreted evaluation: {R}", interpretedResult);

        // 5. ExpressionComposer — composition without Expression.Invoke
        Expression<Func<Customer, bool>> activeExpr = c => c.IsActive;
        Expression<Func<Customer, bool>> vipExpr = c => c.TotalPurchases > 10;
        Expression<Func<Customer, bool>> recentExpr = c => c.CreatedAt > DateTime.UtcNow.AddDays(-30);

        var andComposed = ExpressionComposer.And(activeExpr, vipExpr);
        var orComposed = ExpressionComposer.Or(activeExpr, vipExpr);
        var notComposed = ExpressionComposer.Not(activeExpr);

        _logger.LogInformation("[ExpressionComposer.And] {E}", andComposed);
        _logger.LogInformation("[ExpressionComposer.Or ] {E}", orComposed);
        _logger.LogInformation("[ExpressionComposer.Not] {E}", notComposed);

        // AndAll — combines array of predicates with AND
        Expression<Func<Customer, bool>>[] predicates = [activeExpr, vipExpr, recentExpr];
        var andAll = ExpressionComposer.AndAll<Customer>(predicates.AsSpan());
        _logger.LogInformation("[ExpressionComposer.AndAll] {E}", andAll);

        // OrAny — combines array of predicates with OR
        var orAny = ExpressionComposer.OrAny<Customer>(predicates.AsSpan());
        _logger.LogInformation("[ExpressionComposer.OrAny] {E}", orAny);

        // 6. SpecificationDiagnostics — Native OpenTelemetry
        _logger.LogInformation("[OTel] ActivitySource: {A}", SpecificationDiagnostics.ActivitySourceName);
        _logger.LogInformation("[OTel] MeterName: {M}", SpecificationDiagnostics.MeterName);

        using var activity = SpecificationDiagnostics.ActivitySource.StartActivity("Level7.Demo");
        activity?.SetTag("showcase.level", 7);

        _logger.LogInformation("[OTel] Active Meter counters: created, composed, cache.hits, cache.misses, sql.translations");

        // 8. Specification<T>.ToCompiledPredicate()
        var activeSpec = new ActiveCustomerSpecification();
        var testCustomer = new Customer { IsActive = true, TotalPurchases = 15 };

        bool interpretedEval = activeSpec.IsSatisfiedBy(testCustomer);
        _logger.LogInformation("[IsSatisfiedBy AOT-safe] Result: {R}", interpretedEval);

        if (RuntimeFeature.IsDynamicCodeCompiled)
        {
            DemonstrateToCompiledPredicate(activeSpec, testCustomer, interpretedEval);
        }

        // 9. Horizontal Scalability & Thread-Safety
        _logger.LogInformation("[Thread-safety] QuerySpec and Specification instances are immutable and thread-safe.");

        return Task.CompletedTask;
    }

    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode",
        Justification = "Guarded by RuntimeFeature.IsDynamicCodeCompiled at call site.")]
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "Guarded by RuntimeFeature.IsDynamicCodeCompiled at call site.")]
    private void DemonstrateJitCompilationCache(Expression<Func<Customer, bool>> expr, Customer customer)
    {
        var compiled1 = ExpressionCompilationCache.GetOrCompile(expr);
        var compiled2 = ExpressionCompilationCache.GetOrCompile(expr);

        _logger.LogInformation("[ExpressionCompilationCache] Capacity: {Cap} | Cached compilations: {Count}",
            ExpressionCompilationCache.Capacity, ExpressionCompilationCache.CachedCount);
        _logger.LogInformation("[ExpressionCompilationCache] Same delegate reused: {Same}", ReferenceEquals(compiled1, compiled2));

        bool compiledResult = compiled1(customer);
        _logger.LogInformation("[GetOrCompile] Compiled evaluation: {R}", compiledResult);
    }

    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode",
        Justification = "Guarded by RuntimeFeature.IsDynamicCodeCompiled at call site.")]
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "Guarded by RuntimeFeature.IsDynamicCodeCompiled at call site.")]
    private void DemonstrateToCompiledPredicate(Specification<Customer> activeSpec, Customer testCustomer, bool interpretedEval)
    {
        var compiledPredicate = activeSpec.ToCompiledPredicate();
        bool compiledEval = compiledPredicate(testCustomer);
        _logger.LogInformation("[ToCompiledPredicate JIT] Result: {R} | same result: {Same}",
            compiledEval, interpretedEval == compiledEval);
    }
}




