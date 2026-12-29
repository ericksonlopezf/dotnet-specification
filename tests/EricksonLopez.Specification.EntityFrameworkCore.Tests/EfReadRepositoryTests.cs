// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace EricksonLopez.Specification.EntityFrameworkCore.Tests;

using System.Linq;
using AwesomeAssertions;
using EricksonLopez.Specification;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public bool IsActive { get; set; }
}

public sealed record ProductDto(int Id, string Name);

public sealed class TestSpecDbContext : DbContext
{
    public DbSet<Product> Products => Set<Product>();

    public TestSpecDbContext(DbContextOptions<TestSpecDbContext> options)
        : base(options)
    {
    }
}

public class EfReadRepositoryTests
{
    private static TestSpecDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TestSpecDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var context = new TestSpecDbContext(options);
        context.Products.AddRange(
            new Product { Id = 1, Name = "Laptop", Price = 1200m, IsActive = true },
            new Product { Id = 2, Name = "Mouse", Price = 25m, IsActive = true },
            new Product { Id = 3, Name = "Keyboard", Price = 75m, IsActive = false },
            new Product { Id = 4, Name = "Monitor", Price = 300m, IsActive = true }
        );
        context.SaveChanges();
        return context;
    }

    [Fact]
    public async Task ListAsync_WhenFilteredAndOrdered_ReturnsMatchingProducts()
    {
        // Arrange
        await using var db = CreateDbContext();
        var repository = new EfReadRepository<TestSpecDbContext, Product>(db);

        var spec = new QuerySpec<Product>()
            .Where(p => p.IsActive)
            .OrderByDescending(p => p.Price);

        // Act
        var results = await repository.ListAsync(spec);

        // Assert
        results.Should().HaveCount(3);
        results.Select(p => p.Name).Should().ContainInOrder("Laptop", "Monitor", "Mouse");
    }

    [Fact]
    public async Task FirstOrDefaultAsync_MatchingEntities_ReturnsFirstMatch()
    {
        // Arrange
        await using var db = CreateDbContext();
        var repository = new EfReadRepository<TestSpecDbContext, Product>(db);

        var spec = new QuerySpec<Product>()
            .Where(p => p.Price < 50m);

        // Act
        var result = await repository.FirstOrDefaultAsync(spec);

        // Assert
        result.Should().NotBeNull();
        result!.Name.Should().Be("Mouse");
    }

    [Fact]
    public async Task CountAsync_WhenMatchingEntitiesExist_ReturnsAccurateCount()
    {
        // Arrange
        await using var db = CreateDbContext();
        var repository = new EfReadRepository<TestSpecDbContext, Product>(db);

        var spec = new QuerySpec<Product>().Where(p => p.IsActive);

        // Act
        var count = await repository.CountAsync(spec);

        // Assert
        count.Should().Be(3);
    }

    [Fact]
    public async Task AnyAsync_WhenMatchingEntitiesExist_ReturnsTrue()
    {
        // Arrange
        await using var db = CreateDbContext();
        var repository = new EfReadRepository<TestSpecDbContext, Product>(db);

        var spec = new QuerySpec<Product>().Where(p => p.IsActive);

        // Act
        var any = await repository.AnyAsync(spec);

        // Assert
        any.Should().BeTrue();
    }

    [Fact]
    public async Task ListAsync_Projected_ReturnsDtos()
    {
        // Arrange
        await using var db = CreateDbContext();
        var repository = new EfReadRepository<TestSpecDbContext, Product>(db);

        var spec = new QuerySpec<Product, ProductDto>
        {
            Selector = p => new ProductDto(p.Id, p.Name)
        }.Where(p => p.IsActive);

        // Act
        var results = await repository.ListAsync(spec);

        // Assert
        results.Should().HaveCount(3);
        results[0].Should().BeOfType<ProductDto>();
    }

    [Fact]
    public async Task SingleOrDefaultAsync_SingleOrNoMatch_ReturnsSingleMatchOrNull()
    {
        // Arrange
        await using var db = CreateDbContext();
        var repository = new EfReadRepository<TestSpecDbContext, Product>(db);

        var specExact = new QuerySpec<Product>().Where(p => p.Name == "Laptop");
        var specNone = new QuerySpec<Product>().Where(p => p.Name == "NonExistent");

        // Act & Assert
        var exact = await repository.SingleOrDefaultAsync(specExact);
        exact.Should().NotBeNull();
        exact!.Name.Should().Be("Laptop");

        var none = await repository.SingleOrDefaultAsync(specNone);
        none.Should().BeNull();

        var specMultiple = new QuerySpec<Product>().Where(p => p.IsActive);
        var actMultiple = () => repository.SingleOrDefaultAsync(specMultiple);
        await actMultiple.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public void EfReadRepository_Constructor_NullDbContext_ThrowsArgumentNullException()
    {
        var act1 = () => new EfReadRepository<TestSpecDbContext, Product>(null!);
        act1.Should().Throw<ArgumentNullException>();

        var act2 = () => new EfReadRepository<Product>(null!);
        act2.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task EfReadRepository_NullSpec_ThrowsArgumentNullException()
    {
        await using var db = CreateDbContext();
        var repository = new EfReadRepository<TestSpecDbContext, Product>(db);

        var actFirst = () => repository.FirstOrDefaultAsync(null!);
        await actFirst.Should().ThrowAsync<ArgumentNullException>();

        var actList = () => repository.ListAsync((QuerySpec<Product>)null!);
        await actList.Should().ThrowAsync<ArgumentNullException>();

        var actListProj = () => repository.ListAsync((QuerySpec<Product, ProductDto>)null!);
        await actListProj.Should().ThrowAsync<ArgumentNullException>();

        var actCount = () => repository.CountAsync(null!);
        await actCount.Should().ThrowAsync<ArgumentNullException>();

        var actAny = () => repository.AnyAsync(null!);
        await actAny.Should().ThrowAsync<ArgumentNullException>();

        var actSingle = () => repository.SingleOrDefaultAsync(null!);
        await actSingle.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task EfReadRepository_DefaultDbContextSubclass_Works()
    {
        await using var db = CreateDbContext();
        var repo = new EfReadRepository<Product>(db);

        var spec = new QuerySpec<Product>().Where(p => p.Name == "Mouse");
        var result = await repo.FirstOrDefaultAsync(spec);
        result.Should().NotBeNull();
        result!.Name.Should().Be("Mouse");
    }

    [Fact]
    public void EfSpecificationEvaluator_GetQuery_AppliesSpecAndValidatesNull()
    {
        var list = new List<Product>
        {
            new() { Id = 1, Name = "A", IsActive = true, Price = 10m },
            new() { Id = 2, Name = "B", IsActive = false, Price = 20m }
        }.AsQueryable();

        var spec = new QuerySpec<Product>().Where(p => p.IsActive);
        var query = EfSpecificationEvaluator.GetQuery(list, spec);
        query.ToList().Should().HaveCount(1);

        var projSpec = new QuerySpec<Product, string> { Selector = p => p.Name }.Where(p => p.IsActive);
        var projQuery = EfSpecificationEvaluator.GetQuery(list, projSpec);
        projQuery.ToList().Should().ContainSingle().Which.Should().Be("A");

        var act1 = () => EfSpecificationEvaluator.GetQuery<Product>(null!, spec);
        act1.Should().Throw<ArgumentNullException>().WithParameterName("source");

        var act2 = () => EfSpecificationEvaluator.GetQuery<Product>(list, null!);
        act2.Should().Throw<ArgumentNullException>().WithParameterName("specification");

        var act3 = () => EfSpecificationEvaluator.GetQuery<Product, string>(null!, projSpec);
        act3.Should().Throw<ArgumentNullException>().WithParameterName("source");

        var act4 = () => EfSpecificationEvaluator.GetQuery<Product, string>(list, null!);
        act4.Should().Throw<ArgumentNullException>().WithParameterName("specification");

        // Interface implementation through default singleton
        ISpecificationEvaluator evaluator = EfSpecificationEvaluator.Default;
        evaluator.Should().NotBeNull();
        var ifaceQuery = evaluator.GetQuery(list, spec);
        ifaceQuery.ToList().Should().HaveCount(1);
        var ifaceProj = evaluator.GetQuery(list, projSpec);
        ifaceProj.ToList().Should().ContainSingle().Which.Should().Be("A");
    }

    [Fact]
    public void AddSpecificationEntityFramework_Overloads_RegisterCorrectly()
    {
        // Generic AddSpecificationEntityFramework<TDbContext> overload
        var services0 = new ServiceCollection();
        var options0 = new DbContextOptionsBuilder<TestSpecDbContext>()
            .UseInMemoryDatabase("DI_Test0")
            .Options;
        services0.AddScoped(_ => new TestSpecDbContext(options0));
        services0.AddSpecificationEntityFramework<TestSpecDbContext>();
        using var provider0 = services0.BuildServiceProvider();
        var repo0 = provider0.GetService<IReadRepository<Product>>();
        repo0.Should().NotBeNull();
        repo0.Should().BeOfType<EfReadRepository<Product>>();
        var eval0 = provider0.GetService<ISpecificationEvaluator>();
        eval0.Should().NotBeNull();
        eval0.Should().BeSameAs(EfSpecificationEvaluator.Default);

        // Parameterless AddSpecificationEntityFramework overload
        var services1 = new ServiceCollection();
        var options1 = new DbContextOptionsBuilder<TestSpecDbContext>()
            .UseInMemoryDatabase("DI_Test1")
            .Options;
        services1.AddScoped<DbContext>(_ => new TestSpecDbContext(options1));
        services1.AddSpecificationEntityFramework();
        using var provider1 = services1.BuildServiceProvider();
        var repo1 = provider1.GetService<IReadRepository<Product>>();
        repo1.Should().NotBeNull();
        repo1.Should().BeOfType<EfReadRepository<Product>>();
        var eval1 = provider1.GetService<ISpecificationEvaluator>();
        eval1.Should().NotBeNull();
        eval1.Should().BeSameAs(EfSpecificationEvaluator.Default);

        // AddEfReadRepository<TDbContext, TEntity> overload
        var services2 = new ServiceCollection();
        var options2 = new DbContextOptionsBuilder<TestSpecDbContext>()
            .UseInMemoryDatabase("DI_Test2")
            .Options;
        services2.AddScoped(_ => new TestSpecDbContext(options2));
        services2.AddEfReadRepository<TestSpecDbContext, Product>();
        using var provider2 = services2.BuildServiceProvider();
        var repo2 = provider2.GetService<IReadRepository<Product>>();
        repo2.Should().NotBeNull();
        repo2.Should().BeOfType<EfReadRepository<TestSpecDbContext, Product>>();

        // Null service collection guards
        IServiceCollection nullServices = null!;
        var actNull1 = () => nullServices.AddSpecificationEntityFramework<TestSpecDbContext>();
        actNull1.Should().Throw<ArgumentNullException>().Which.StackTrace.Should().NotContain("AddScoped");

        var actNull2 = () => nullServices.AddSpecificationEntityFramework();
        actNull2.Should().Throw<ArgumentNullException>().Which.StackTrace.Should().NotContain("AddScoped");

        var actNull3 = () => nullServices.AddEfReadRepository<TestSpecDbContext, Product>();
        actNull3.Should().Throw<ArgumentNullException>().Which.StackTrace.Should().NotContain("TryAdd");
    }

    [Fact]
    public async Task EfReadRepository_CanceledToken_RespectsCancellationToken()
    {
        await using var db = CreateDbContext();
        var repo = new EfReadRepository<TestSpecDbContext, Product>(db);
        var spec = new QuerySpec<Product>().Where(p => p.IsActive);
        var projSpec = new QuerySpec<Product, ProductDto> { Selector = p => new ProductDto(p.Id, p.Name) };

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var actFirst = () => repo.FirstOrDefaultAsync(spec, cts.Token);
        await actFirst.Should().ThrowAsync<OperationCanceledException>();

        var actList = () => repo.ListAsync(spec, cts.Token);
        await actList.Should().ThrowAsync<OperationCanceledException>();

        var actListProj = () => repo.ListAsync(projSpec, cts.Token);
        await actListProj.Should().ThrowAsync<OperationCanceledException>();

        var actCount = () => repo.CountAsync(spec, cts.Token);
        await actCount.Should().ThrowAsync<OperationCanceledException>();

        var actAny = () => repo.AnyAsync(spec, cts.Token);
        await actAny.Should().ThrowAsync<OperationCanceledException>();

        var actSingle = () => repo.SingleOrDefaultAsync(spec, cts.Token);
        await actSingle.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task EfReadRepository_DefaultConfiguration_QueriesUseAsNoTracking()
    {
        await using var db = CreateDbContext();
        var repo = new EfReadRepository<TestSpecDbContext, Product>(db);

        var spec = new QuerySpec<Product>().Where(p => p.Id == 1);
        var entity = await repo.FirstOrDefaultAsync(spec);
        entity.Should().NotBeNull();

        // With AsNoTracking(), the entity returned is detached from the DbContext ChangeTracker
        db.Entry(entity!).State.Should().Be(EntityState.Detached);

        var list = await repo.ListAsync(spec);
        list.Should().ContainSingle();
        db.Entry(list[0]).State.Should().Be(EntityState.Detached);

        var single = await repo.SingleOrDefaultAsync(spec);
        single.Should().NotBeNull();
        db.Entry(single!).State.Should().Be(EntityState.Detached);
    }

    [Fact]
    public async Task ListAsync_ProjectedWithFilterOrderAndPagination_ReturnsExpectedDtos()
    {
        await using var db = CreateDbContext();
        var repo = new EfReadRepository<TestSpecDbContext, Product>(db);

        var spec = new QuerySpec<Product, ProductDto>()
            .Where(p => p.Price > 50m)
            .OrderByDescending(p => p.Price)
            .Page(1, 2)
            .Select(p => new ProductDto(p.Id, p.Name));

        var results = await repo.ListAsync(spec);

        results.Should().HaveCount(2);
        results[0].Name.Should().Be("Laptop");
        results[1].Name.Should().Be("Monitor");
    }

    [Fact]
    public async Task GetByIdAsync_WithExistingId_ReturnsEntity()
    {
        await using var db = CreateDbContext();
        var repo = new EfReadRepository<TestSpecDbContext, Product>(db);

        var product = await repo.GetByIdAsync(1);

        product.Should().NotBeNull();
        product!.Id.Should().Be(1);
        product.Name.Should().Be("Laptop");
    }

    [Fact]
    public async Task GetByIdAsync_WithNonExistentId_ReturnsNull()
    {
        await using var db = CreateDbContext();
        var repo = new EfReadRepository<TestSpecDbContext, Product>(db);

        var product = await repo.GetByIdAsync(999);

        product.Should().BeNull();
    }

    [Fact]
    public async Task GetByIdAsync_WithNullId_ThrowsArgumentNullException()
    {
        await using var db = CreateDbContext();
        var repo = new EfReadRepository<TestSpecDbContext, Product>(db);

        var act = () => repo.GetByIdAsync<string>(null!);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task GetByIdAsync_WithCancellationToken_ThrowsWhenCancelled()
    {
        await using var db = CreateDbContext();
        var repo = new EfReadRepository<TestSpecDbContext, Product>(db);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = () => repo.GetByIdAsync(1, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Evaluator_WithTag_AppliesTagWithToQuery()
    {
        await using var db = CreateDbContext();
        var spec = new QuerySpec<Product>()
            .Where(p => p.IsActive)
            .TagWith("DiagnosticTraceTag-12345");

        var query = EfSpecificationEvaluator.GetQuery(db.Products, spec);
        var result = await query.ToListAsync();

        result.Should().HaveCount(3);
    }

    [Fact]
    public async Task Evaluator_ProjectedWithTag_AppliesTagWithToQuery()
    {
        await using var db = CreateDbContext();
        var spec = new QuerySpec<Product, string>()
            .Where(p => p.IsActive)
            .TagWith("DiagnosticTraceTag-Projected")
            .Select(p => p.Name);

        var query = EfSpecificationEvaluator.GetQuery(db.Products, spec);
        var result = await query.ToListAsync();

        result.Should().HaveCount(3);
    }

    [Fact]
    public async Task CustomEvaluator_ConstructorInjection_CanBeInjectedIntoRepository()
    {
        await using var db = CreateDbContext();
        var customEvaluator = new CustomTestEvaluator();
        var repo = new EfReadRepository<TestSpecDbContext, Product>(db, customEvaluator);

        var spec = new QuerySpec<Product>().Where(p => p.IsActive);
        var results = await repo.ListAsync(spec);

        customEvaluator.GetQueryCalled.Should().BeTrue();
        results.Should().HaveCount(3);
    }

    [Fact]
    public async Task QuerySpecEfCoreExtensions_ApplyWithFlags_ConfiguresQueryable()
    {
        await using var db = CreateDbContext();
        var spec = new QuerySpec<Product>().Where(p => p.IsActive);

        var queryBoth = db.Products.Apply(spec, asSplitQuery: true, ignoreAutoIncludes: true);
        queryBoth.Expression.ToString().Should().Contain("AsSplitQuery").And.Contain("IgnoreAutoIncludes");
        var results = await queryBoth.ToListAsync();
        results.Should().HaveCount(3);

        var querySplitOnly = db.Products.Apply(spec, asSplitQuery: true, ignoreAutoIncludes: false);
        querySplitOnly.Expression.ToString().Should().Contain("AsSplitQuery").And.NotContain("IgnoreAutoIncludes");

        var queryAutoOnly = db.Products.Apply(spec, asSplitQuery: false, ignoreAutoIncludes: true);
        queryAutoOnly.Expression.ToString().Should().NotContain("AsSplitQuery").And.Contain("IgnoreAutoIncludes");

        var queryNone = db.Products.Apply(spec, asSplitQuery: false, ignoreAutoIncludes: false);
        queryNone.Expression.ToString().Should().NotContain("AsSplitQuery").And.NotContain("IgnoreAutoIncludes");

        var projectedSpec = new QuerySpec<Product, string>()
            .Where(p => p.IsActive)
            .Select(p => p.Name);

        var projectedBoth = db.Products.Apply(projectedSpec, asSplitQuery: true, ignoreAutoIncludes: true);
        projectedBoth.Expression.ToString().Should().Contain("AsSplitQuery").And.Contain("IgnoreAutoIncludes");
        var projectedResults = await projectedBoth.ToListAsync();
        projectedResults.Should().HaveCount(3);

        var projSplitOnly = db.Products.Apply(projectedSpec, asSplitQuery: true, ignoreAutoIncludes: false);
        projSplitOnly.Expression.ToString().Should().Contain("AsSplitQuery").And.NotContain("IgnoreAutoIncludes");

        var projAutoOnly = db.Products.Apply(projectedSpec, asSplitQuery: false, ignoreAutoIncludes: true);
        projAutoOnly.Expression.ToString().Should().NotContain("AsSplitQuery").And.Contain("IgnoreAutoIncludes");

        var projNone = db.Products.Apply(projectedSpec, asSplitQuery: false, ignoreAutoIncludes: false);
        projNone.Expression.ToString().Should().NotContain("AsSplitQuery").And.NotContain("IgnoreAutoIncludes");

        // Argument null checks
        var act1 = () => QuerySpecEfCoreExtensions.Apply<Product>(null!, spec);
        act1.Should().Throw<ArgumentNullException>().WithParameterName("source");

        var act2 = () => QuerySpecEfCoreExtensions.Apply<Product>(db.Products, null!);
        act2.Should().Throw<ArgumentNullException>().WithParameterName("specification").Which.StackTrace.Should().NotContain("GetQuery");

        var act3 = () => QuerySpecEfCoreExtensions.Apply<Product, string>(null!, projectedSpec);
        act3.Should().Throw<ArgumentNullException>().WithParameterName("source");

        var act4 = () => QuerySpecEfCoreExtensions.Apply<Product, string>(db.Products, null!);
        act4.Should().Throw<ArgumentNullException>().WithParameterName("specification").Which.StackTrace.Should().NotContain("GetQuery");

        var actBoth1 = () => QuerySpecEfCoreExtensions.Apply<Product>(null!, null!);
        actBoth1.Should().Throw<ArgumentNullException>().WithParameterName("source");

        var actBoth2 = () => QuerySpecEfCoreExtensions.Apply<Product, string>(null!, null!);
        actBoth2.Should().Throw<ArgumentNullException>().WithParameterName("source");
    }

    [Fact]
    public void EfSpecificationEvaluator_BothSourceAndSpecNull_ThrowsForSourceFirst()
    {
        var act1 = () => EfSpecificationEvaluator.GetQuery<Product>(null!, null!);
        act1.Should().Throw<ArgumentNullException>().WithParameterName("source");

        var act2 = () => EfSpecificationEvaluator.GetQuery<Product, string>(null!, null!);
        act2.Should().Throw<ArgumentNullException>().WithParameterName("source");
    }

    [Fact]
    public async Task EfReadRepository_NullSpecWithSpyEvaluator_ThrowsBeforeCallingEvaluator()
    {
        await using var db = CreateDbContext();
        var spy = new CustomTestEvaluator();
        var repo = new EfReadRepository<TestSpecDbContext, Product>(db, spy);

        await FluentActions.Awaiting(() => repo.FirstOrDefaultAsync(null!)).Should().ThrowAsync<ArgumentNullException>().WithParameterName("specification");
        await FluentActions.Awaiting(() => repo.ListAsync((QuerySpec<Product>)null!)).Should().ThrowAsync<ArgumentNullException>().WithParameterName("specification");
        await FluentActions.Awaiting(() => repo.SingleOrDefaultAsync(null!)).Should().ThrowAsync<ArgumentNullException>().WithParameterName("specification");
        await FluentActions.Awaiting(() => repo.ListAsync((QuerySpec<Product, ProductDto>)null!)).Should().ThrowAsync<ArgumentNullException>().WithParameterName("specification");

        spy.GetQueryCalled.Should().BeFalse();
    }

    [Fact]
    public async Task GetByIdAsync_InvalidModelAndKeyContracts_ThrowsExpectedExceptions()
    {
        var options = new DbContextOptionsBuilder<EdgeCaseDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new EdgeCaseDbContext(options);
        db.NullableKeyItems.Add(new NullableKeyItem { Id = 7, Name = "Seven" });
        await db.SaveChangesAsync();

        // Cancelled token must throw OperationCanceledException BEFORE checking unregistered entity model
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var unregisteredRepo = new EfReadRepository<EdgeCaseDbContext, UnregisteredEntity>(db);
        await FluentActions.Awaiting(() => unregisteredRepo.GetByIdAsync(1, cts.Token)).Should().ThrowAsync<OperationCanceledException>();

        // Unregistered entity
        await FluentActions.Awaiting(() => unregisteredRepo.GetByIdAsync(1))
            .Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*UnregisteredEntity*is not registered in*EdgeCaseDbContext*");

        // Keyless entity
        var keylessRepo = new EfReadRepository<EdgeCaseDbContext, KeylessItem>(db);
        await FluentActions.Awaiting(() => keylessRepo.GetByIdAsync(1))
            .Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*KeylessItem*does not define a primary key*");

        // Composite PK
        var compositeRepo = new EfReadRepository<EdgeCaseDbContext, CompositeKeyItem>(db);
        await FluentActions.Awaiting(() => compositeRepo.GetByIdAsync(1))
            .Should().ThrowAsync<NotSupportedException>()
            .WithMessage("*Composite primary keys*CompositeKeyItem*");

        // Shadow PK
        var shadowRepo = new EfReadRepository<EdgeCaseDbContext, ShadowKeyItem>(db);
        await FluentActions.Awaiting(() => shadowRepo.GetByIdAsync(1))
            .Should().ThrowAsync<NotSupportedException>()
            .WithMessage("*Shadow primary key*ShadowId*ShadowKeyItem*");

        // Wrong ID type
        var nullableRepo = new EfReadRepository<EdgeCaseDbContext, NullableKeyItem>(db);
        await FluentActions.Awaiting(() => nullableRepo.GetByIdAsync("wrong-type"))
            .Should().ThrowAsync<ArgumentException>()
            .WithParameterName("id")
            .WithMessage("*Identifier of type 'String' is not compatible*");

        // Nullable PK lookup succeeds
        var found = await nullableRepo.GetByIdAsync(7);
        found.Should().NotBeNull();
        found!.Name.Should().Be("Seven");
    }

    [Fact]
    public void AddEfReadRepository_DefaultEvaluatorRegistration_RegistersAndDoesNotOverwriteExisting()
    {
        var services = new ServiceCollection();
        var options = new DbContextOptionsBuilder<TestSpecDbContext>().UseInMemoryDatabase("DI_Eval_Default").Options;
        services.AddScoped(_ => new TestSpecDbContext(options));
        services.AddEfReadRepository<TestSpecDbContext, Product>();
        using var provider1 = services.BuildServiceProvider();
        provider1.GetRequiredService<ISpecificationEvaluator>().Should().BeSameAs(EfSpecificationEvaluator.Default);

        var custom = new CustomTestEvaluator();
        var services2 = new ServiceCollection();
        services2.AddSingleton<ISpecificationEvaluator>(custom);
        services2.AddScoped(_ => new TestSpecDbContext(options));
        services2.AddEfReadRepository<TestSpecDbContext, Product>();
        using var provider2 = services2.BuildServiceProvider();
        provider2.GetRequiredService<ISpecificationEvaluator>().Should().BeSameAs(custom);
    }

    [Fact]
    public void UseSpecification_NonGenericGenericAndExtensionInfo_EnforceContracts()
    {
        DbContextOptionsBuilder nullNonGeneric = null!;
        ((Action)(() => nullNonGeneric.UseSpecification())).Should().Throw<ArgumentNullException>().WithParameterName("optionsBuilder");

        DbContextOptionsBuilder<TestSpecDbContext> nullGeneric = null!;
        ((Action)(() => nullGeneric.UseSpecification())).Should().Throw<ArgumentNullException>().WithParameterName("optionsBuilder");

        var nonGenericBuilder = new DbContextOptionsBuilder();
        nonGenericBuilder.UseSpecification().Should().BeSameAs(nonGenericBuilder);
        var firstNonGenericExt = nonGenericBuilder.Options.Extensions
            .Single(e => e.GetType().Name == "SpecificationDbContextOptionsExtension");
        nonGenericBuilder.UseSpecification().Should().BeSameAs(nonGenericBuilder);
        var secondNonGenericExt = nonGenericBuilder.Options.Extensions
            .Single(e => e.GetType().Name == "SpecificationDbContextOptionsExtension");
        secondNonGenericExt.Should().BeSameAs(firstNonGenericExt);

        var genericBuilder = new DbContextOptionsBuilder<TestSpecDbContext>();
        genericBuilder.UseSpecification().Should().BeSameAs(genericBuilder);
        var firstGenericExt = genericBuilder.Options.Extensions
            .Single(e => e.GetType().Name == "SpecificationDbContextOptionsExtension");
        genericBuilder.UseSpecification().Should().BeSameAs(genericBuilder);
        var secondGenericExt = genericBuilder.Options.Extensions
            .Single(e => e.GetType().Name == "SpecificationDbContextOptionsExtension");
        secondGenericExt.Should().BeSameAs(firstGenericExt);

        var ext = firstNonGenericExt;
        ext.Info.Should().BeSameAs(ext.Info);
        ext.Info.IsDatabaseProvider.Should().BeFalse();
        ext.Info.LogFragment.Should().Be("using Specification ");
        ext.Info.ShouldUseSameServiceProvider(ext.Info).Should().BeTrue();
        ext.Info.GetServiceProviderHashCode().Should().NotBe(0);

        var debugInfo = new Dictionary<string, string>();
        ext.Info.PopulateDebugInfo(debugInfo);
        debugInfo["Specification:FullText"].Should().Be("1");

        ((Action)(() => ext.ApplyServices(null!))).Should().Throw<ArgumentNullException>().WithParameterName("services");
        ((Action)(() => ext.Info.PopulateDebugInfo(null!))).Should().Throw<ArgumentNullException>().WithParameterName("debugInfo");
    }

    [Fact]
    public void FullTextMethodCallTranslator_ContractAndNullGuards_BehaveDeterministically()
    {
        var asm = typeof(EfSpecificationEvaluator).Assembly;
        var pluginType = asm.GetType("EricksonLopez.Specification.EntityFrameworkCore.Query.FullTextMethodCallTranslatorPlugin", throwOnError: true)!;
        var translatorType = asm.GetType("EricksonLopez.Specification.EntityFrameworkCore.Query.FullTextMethodCallTranslator", throwOnError: true)!;

        ((Action)(() => Activator.CreateInstance(pluginType, [null]))).Should().Throw<System.Reflection.TargetInvocationException>()
            .WithInnerException<ArgumentNullException>().Which.StackTrace.Should().NotContain("FullTextMethodCallTranslator..ctor");

        var sqlExprFactory = CreateSqliteSqlExpressionFactory();
        var translator = (Microsoft.EntityFrameworkCore.Query.IMethodCallTranslator)Activator.CreateInstance(translatorType, [sqlExprFactory])!;
        var matchesMethod = typeof(FullTextExtensions).GetMethod(nameof(FullTextExtensions.MatchesFullText), [typeof(string), typeof(string)])!;
        var otherMethod = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;

        ((Action)(() => translator.Translate(null, matchesMethod, null!, null!))).Should().Throw<ArgumentNullException>().WithParameterName("arguments");

        var strProp = sqlExprFactory.Constant("hello");
        var strPattern = sqlExprFactory.Constant("ell");
        translator.Translate(null, otherMethod, [strProp, strPattern], null!).Should().BeNull();
        translator.Translate(null, matchesMethod, [strProp], null!).Should().BeNull();

        var mappingA = new Microsoft.EntityFrameworkCore.Storage.StringTypeMapping("TEXT", System.Data.DbType.String);
        var mappingB = new Microsoft.EntityFrameworkCore.Storage.StringTypeMapping("VARCHAR(100)", System.Data.DbType.String);

        // Property has TypeMapping, pattern has null TypeMapping -> uses property.TypeMapping
        var typedProp = new Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlParameterExpression("pTyped", typeof(string), mappingA);
        var untypedNullPattern = new Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlParameterExpression("pNull", typeof(string), null);
        var translatedWithPropMapping = (Microsoft.EntityFrameworkCore.Query.SqlExpressions.LikeExpression)translator.Translate(null, matchesMethod, [typedProp, untypedNullPattern], null!)!;
        ((Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlFunctionExpression)translatedWithPropMapping.Match).TypeMapping.Should().BeSameAs(mappingA);
        ((Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlFunctionExpression)translatedWithPropMapping.Match).IsNullable.Should().BeTrue();
        ((Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlFunctionExpression)translatedWithPropMapping.Match).ArgumentsPropagateNullability.Should().Equal(true);

        // Both have distinct TypeMappings -> prefers property.TypeMapping over pattern.TypeMapping
        var otherTypedPattern = new Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlParameterExpression("pOther", typeof(string), mappingB);
        var translatedBoth = (Microsoft.EntityFrameworkCore.Query.SqlExpressions.LikeExpression)translator.Translate(null, matchesMethod, [typedProp, otherTypedPattern], null!)!;
        ((Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlFunctionExpression)translatedBoth.Match).TypeMapping.Should().BeSameAs(mappingA);

        // Verify nested REPLACE SqlFunctionExpression nullability & ArgumentsPropagateNullability
        var outerLowerPattern = (Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlFunctionExpression)translatedWithPropMapping.Pattern;
        var outerConcat = (Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlBinaryExpression)outerLowerPattern.Arguments![0];
        var innerConcat = (Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlBinaryExpression)outerConcat.Right;
        var replaceFn = (Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlFunctionExpression)innerConcat.Left;
        replaceFn.Name.Should().Be("REPLACE");
        replaceFn.IsNullable.Should().BeTrue();
        replaceFn.ArgumentsPropagateNullability.Should().Equal(true, true, true);

        // When property has null TypeMapping, fallback to pattern's TypeMapping
        var untypedProp = new Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlParameterExpression("pProp", typeof(string), null);
        var typedPattern = new Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlParameterExpression("pPat", typeof(string), mappingB);
        var translatedFallback = (Microsoft.EntityFrameworkCore.Query.SqlExpressions.LikeExpression)translator.Translate(null, matchesMethod, [untypedProp, typedPattern], null!)!;
        ((Microsoft.EntityFrameworkCore.Query.SqlExpressions.SqlFunctionExpression)translatedFallback.Match).TypeMapping.Should().BeSameAs(mappingB);
    }

    private static Microsoft.EntityFrameworkCore.Query.ISqlExpressionFactory CreateSqliteSqlExpressionFactory()
    {
        var options = new DbContextOptionsBuilder<TestSpecDbContext>()
            .UseSqlite("DataSource=:memory:")
            .UseSpecification()
            .Options;
        using var ctx = new TestSpecDbContext(options);
        return ((Microsoft.EntityFrameworkCore.Infrastructure.IInfrastructure<IServiceProvider>)ctx).Instance
            .GetRequiredService<Microsoft.EntityFrameworkCore.Query.ISqlExpressionFactory>();
    }

    private sealed class UnregisteredEntity
    {
        public int Id { get; set; }
    }

    private sealed class KeylessItem
    {
        public string Value { get; set; } = string.Empty;
    }

    private sealed class CompositeKeyItem
    {
        public int PartA { get; set; }
        public int PartB { get; set; }
    }

    private sealed class ShadowKeyItem
    {
        public string Name { get; set; } = string.Empty;
    }

    private sealed class NullableKeyItem
    {
        public int? Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class EdgeCaseDbContext(DbContextOptions<EdgeCaseDbContext> options) : DbContext(options)
    {
        public DbSet<KeylessItem> KeylessItems => Set<KeylessItem>();
        public DbSet<CompositeKeyItem> CompositeKeyItems => Set<CompositeKeyItem>();
        public DbSet<ShadowKeyItem> ShadowKeyItems => Set<ShadowKeyItem>();
        public DbSet<NullableKeyItem> NullableKeyItems => Set<NullableKeyItem>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<KeylessItem>().HasNoKey();
            modelBuilder.Entity<CompositeKeyItem>().HasKey(e => new { e.PartA, e.PartB });
            modelBuilder.Entity<ShadowKeyItem>().Property<int>("ShadowId");
            modelBuilder.Entity<ShadowKeyItem>().HasKey("ShadowId");
            modelBuilder.Entity<NullableKeyItem>().HasKey(e => e.Id);
        }
    }

    private sealed class CustomTestEvaluator : ISpecificationEvaluator
    {
        public bool GetQueryCalled { get; private set; }

        public IQueryable<T> GetQuery<T>(IQueryable<T> source, QuerySpec<T> specification)
        {
            GetQueryCalled = true;
            return EfSpecificationEvaluator.GetQuery(source, specification);
        }

        public IQueryable<TResult> GetQuery<T, TResult>(IQueryable<T> source, QuerySpec<T, TResult> specification)
        {
            GetQueryCalled = true;
            return EfSpecificationEvaluator.GetQuery(source, specification);
        }
    }
}








