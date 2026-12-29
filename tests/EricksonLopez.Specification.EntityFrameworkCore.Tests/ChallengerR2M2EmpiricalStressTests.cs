// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using EricksonLopez.Specification;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EricksonLopez.Specification.EntityFrameworkCore.Tests;

public sealed class ChallengerR2M2EmpiricalStressTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection;
    private readonly TestSpecDbContext _dbContextWithSpec;
    private readonly TestSpecDbContext _dbContextWithoutSpec;

    public ChallengerR2M2EmpiricalStressTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var optionsWithSpec = new DbContextOptionsBuilder<TestSpecDbContext>()
            .UseSqlite(_connection)
            .UseSpecification()
            .Options;

        var optionsWithoutSpec = new DbContextOptionsBuilder<TestSpecDbContext>()
            .UseSqlite(_connection)
            .Options;

        _dbContextWithSpec = new TestSpecDbContext(optionsWithSpec);
        _dbContextWithoutSpec = new TestSpecDbContext(optionsWithoutSpec);
    }

    public async Task InitializeAsync()
    {
        await _dbContextWithSpec.Database.EnsureCreatedAsync();

        _dbContextWithSpec.Products.AddRange(
            new Product { Id = 1, Name = "Gaming Laptop Pro", Price = 1500m, IsActive = true },
            new Product { Id = 2, Name = "Wireless Mouse", Price = 30m, IsActive = true },
            new Product { Id = 3, Name = "Mechanical Keyboard", Price = 80m, IsActive = false },
            new Product { Id = 4, Name = "Office Laptop Ultra", Price = 900m, IsActive = false },
            new Product { Id = 5, Name = "Product With % Wildcard", Price = 50m, IsActive = true }
        );
        await _dbContextWithSpec.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _dbContextWithSpec.DisposeAsync();
        await _dbContextWithoutSpec.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public void Stress1_VerifyGenuinelyTranslatedToSqlLike_NotClientEvaluated()
    {
        var spec = Spec.FullText<Product>(p => p.Name, "Laptop");
        var query = _dbContextWithSpec.Products.Where(spec.ToExpression());
        var sql = query.ToQueryString();

        // Must translate to LIKE in SQL
        sql.Should().Contain("LIKE");
        sql.Should().Contain("%Laptop%");
    }

    [Fact]
    public async Task Stress2_WithoutUseSpecification_ThrowsInvalidOperationException_ProvingNoClientEval()
    {
        var spec = Spec.FullText<Product>(p => p.Name, "Laptop");

        Func<Task> act = async () =>
        {
            await _dbContextWithoutSpec.Products.Where(spec.ToExpression()).ToListAsync();
        };

        // Without UseSpecification, EF Core refuses to translate and will NEVER silently client-evaluate
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*could not be translated*");
    }

    [Fact]
    public async Task Stress3_ParameterizedVariable_TranslatesToSqlConcatenationAndExecutes()
    {
        string search = "Mouse"; // Local variable closure, not constant expression in AST
        var spec = Spec.FullText<Product>(p => p.Name, search);

        var query = _dbContextWithSpec.Products.Where(spec.ToExpression());
        var sql = query.ToQueryString();

        // When parameterized, SQL like should contain LIKE
        sql.Should().Contain("LIKE");

        var results = await query.ToListAsync();
        results.Should().ContainSingle();
        results[0].Name.Should().Be("Wireless Mouse");
    }

    [Fact]
    public async Task Stress4_CompositeSpecification_AndAlso_TranslatesCompositeSql()
    {
        var fullTextSpec = Spec.FullText<Product>(p => p.Name, "Laptop");
        var activeSpec = Spec.For<Product>(p => p.IsActive);
        var composite = fullTextSpec.And(activeSpec);

        var query = _dbContextWithSpec.Products.Where(composite.ToExpression());
        var sql = query.ToQueryString();

        sql.Should().Contain("LIKE");
        sql.Should().Contain("IsActive");

        var results = await query.ToListAsync();
        results.Should().ContainSingle();
        results[0].Name.Should().Be("Gaming Laptop Pro");
    }

    [Fact]
    public async Task Stress5_CompositeSpecification_OrElse_TranslatesCompositeSql()
    {
        var spec1 = Spec.FullText<Product>(p => p.Name, "Mouse");
        var spec2 = Spec.FullText<Product>(p => p.Name, "Keyboard");
        var composite = spec1.Or(spec2);

        var query = _dbContextWithSpec.Products.Where(composite.ToExpression());
        var sql = query.ToQueryString();

        sql.Should().Contain("LIKE");

        var results = await query.ToListAsync();
        results.Should().HaveCount(2);
    }

    [Fact]
    public async Task Stress6_AdversarialSqlInjectionPayload_SafelyHandledWithoutSyntaxError()
    {
        string injectionPayload = "Laptop'; DROP TABLE Products; --";
        var spec = Spec.FullText<Product>(p => p.Name, injectionPayload);

        var results = await _dbContextWithSpec.Products.Where(spec.ToExpression()).ToListAsync();
        results.Should().BeEmpty();

        // Verify Products table still exists and has records
        var count = await _dbContextWithSpec.Products.CountAsync();
        count.Should().Be(5);
    }

    [Fact]
    public async Task Stress7_EfReadRepository_IntegratesWithFullTextSpecification()
    {
        var repo = new EfReadRepository<TestSpecDbContext, Product>(_dbContextWithSpec);
        var spec = Spec.FullText<Product>(p => p.Name, "Ultra");

        var results = await repo.ListAsync(spec);
        results.Should().ContainSingle();
        results[0].Name.Should().Be("Office Laptop Ultra");
    }
}
