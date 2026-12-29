// Copyright © Erickson Lopez. MIT License.
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Dapper;
using EricksonLopez.Specification.Dapper;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Sql;
using Npgsql;
using Xunit;

namespace EricksonLopez.Specification.PostgreSql.IntegrationTests;

[Collection("PostgreSqlDatabase")]
[Trait("Category", "Integration")]
public sealed class QuerySpecDapperPostgreSqlIntegrationTests
{
    private readonly PostgreSqlFixture _fixture;
    private readonly QuerySpecTranslator<Customer> _translator = new("Customers");
    private readonly PostgreSqlDialect _dialect = PostgreSqlDialect.Default;

    public QuerySpecDapperPostgreSqlIntegrationTests(PostgreSqlFixture fixture) => _fixture = fixture;

    private async Task<NpgsqlConnection?> GetConnectionAsync()
    {
        return await _fixture.CreateConnectionAsync();
    }

    [SkippableFact]
    public async Task QueryAsync_FilteredAndOrdered_ExecutesAndReturnsResults()
    {
        var spec = QuerySpec<Customer>.Empty
            .Where(c => c.IsActive)
            .OrderByDescending(c => c.TotalPurchases);

        await using var connection = await GetConnectionAsync();
        Skip.If(connection is null, "PostgreSQL database is not available.");

        var results = await connection.QueryAsync(spec, _translator, _dialect);
        var list = results.ToList();

        list.Should().HaveCount(4);
        list[0].Name.Should().Be("Eve");
        list[1].Name.Should().Be("Charlie");
    }

    [SkippableFact]
    public async Task QueryFirstOrDefaultAsync_MatchingRows_ReturnsFirstResult()
    {
        var spec = QuerySpec<Customer>.Empty
            .Where(c => c.IsActive)
            .OrderByDescending(c => c.TotalPurchases);

        await using var connection = await GetConnectionAsync();
        Skip.If(connection is null, "PostgreSQL database is not available.");

        var result = await connection.QueryFirstOrDefaultAsync(spec, _translator, _dialect);

        result.Should().NotBeNull();
        result!.IsActive.Should().BeTrue();
        result.Name.Should().Be("Eve");
    }

    [SkippableFact]
    public async Task QueryFirstOrDefaultAsync_NoMatchingRows_ReturnsDefault()
    {
        var spec = QuerySpec<Customer>.Empty.Where(c => c.Name == "NonExistent");

        await using var connection = await GetConnectionAsync();
        Skip.If(connection is null, "PostgreSQL database is not available.");

        var result = await connection.QueryFirstOrDefaultAsync(spec, _translator, _dialect);

        result.Should().BeNull();
    }

    [SkippableFact]
    public async Task CountAsync_IgnoresPaginationAndOrdering_ReturnsTotalFilteredCount()
    {
        var spec = QuerySpec<Customer>.Empty
            .Where(c => c.IsActive)
            .OrderBy(c => c.Id)
            .Page(1, 2);

        await using var connection = await GetConnectionAsync();
        Skip.If(connection is null, "PostgreSQL database is not available.");

        var count = await connection.CountAsync(spec, _translator, _dialect);

        count.Should().Be(4);
    }

    [SkippableFact]
    public async Task AnyAsync_MatchingRows_ReturnsTrue()
    {
        var spec = QuerySpec<Customer>.Empty.Where(c => c.IsActive);

        await using var connection = await GetConnectionAsync();
        Skip.If(connection is null, "PostgreSQL database is not available.");

        var exists = await connection.AnyAsync(spec, _translator, _dialect);

        exists.Should().BeTrue();
    }

    [SkippableFact]
    public async Task AnyAsync_NoMatchingRows_ReturnsFalse()
    {
        var spec = QuerySpec<Customer>.Empty.Where(c => c.Name == "NonExistent");

        await using var connection = await GetConnectionAsync();
        Skip.If(connection is null, "PostgreSQL database is not available.");

        var exists = await connection.AnyAsync(spec, _translator, _dialect);

        exists.Should().BeFalse();
    }

    [SkippableFact]
    public async Task QueryAsync_WithTransaction_ExecutesSuccessfully()
    {
        var spec = QuerySpec<Customer>.Empty.Where(c => c.IsActive);

        await using var connection = await GetConnectionAsync();
        Skip.If(connection is null, "PostgreSQL database is not available.");

        using var transaction = await connection.BeginTransactionAsync();

        var results = await connection.QueryAsync(spec, _translator, _dialect, transaction);

        results.Should().HaveCount(4);
        await transaction.CommitAsync();
    }

    [SkippableFact]
    public async Task QueryAsync_ListContainsAndScalarInRangeAndSeekBefore_ExecuteCleanlyInLivePostgreSql()
    {
        await using var connection = await GetConnectionAsync();
        Skip.If(connection is null, "PostgreSQL database is not available.");

        // SPEC-AUD-0006: List<string> (non-array IEnumerable<T>) normalized to string[] for = ANY(@p1)
        var allowedRegions = new System.Collections.Generic.List<string> { "US" };
        // SPEC-AUD-0023: InRange on scalar DECIMAL column translates to B-Tree >= AND <=
        var spec = QuerySpec<Customer>.Empty
            .Where(c => allowedRegions.Contains(c.Region) && c.TotalPurchases.InRange(1000m, 4000m))
            .OrderBy(c => c.Id);

        var list = (await connection.QueryAsync(spec, _translator, _dialect)).ToList();
        list.Should().HaveCount(2);
        list.Select(c => c.Name).Should().ContainInOrder("Alice", "Charlie");

        // SPEC-AUD-0018: SeekBefore orders descending so the immediately preceding window is returned
        var backwardSpec = QuerySpec<Customer>.Empty
            .OrderBy(c => c.Id)
            .SeekBefore(c => c.Id, 5, 2);

        var backwardList = (await connection.QueryAsync(backwardSpec, _translator, _dialect)).ToList();
        backwardList.Should().HaveCount(2);
        backwardList[0].Id.Should().Be(4);
        backwardList[1].Id.Should().Be(3);
    }
}
