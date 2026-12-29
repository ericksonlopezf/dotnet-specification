// Copyright © Erickson Lopez. MIT License.
using System;
using System.Linq;
using AwesomeAssertions;
using EricksonLopez.Specification.Sql;
using Xunit;

namespace EricksonLopez.Specification.Sqlite.Tests;

/// <summary>
/// Domain model used in SQLite dialect tests.
/// </summary>
public sealed class Product
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public decimal Price { get; init; }
    public string Category { get; init; } = string.Empty;
}

/// <summary>
/// Unit tests for <see cref="SqliteDialect"/>.
/// </summary>
public sealed class SqliteDialectTests
{
    private readonly SqliteDialect _dialect = SqliteDialect.Default;
    // Use VerbatimColumnNameResolver so column names match C# property names exactly
    private readonly QuerySpecTranslator<Product> _translator =
        new("Products", VerbatimColumnNameResolver.Default);

    [Fact]
    public void DialectName_DefaultInstance_IsSqlite()
    {
        _dialect.DialectName.Should().Be("SQLite");
    }

    [Fact]
    public void ParameterPrefix_DefaultInstance_IsAtSign()
    {
        _dialect.ParameterPrefix.Should().Be("@");
    }

    [Fact]
    public void QuoteIdentifier_StandardIdentifier_WrapsInDoubleQuotes()
    {
        _dialect.QuoteIdentifier("Name").Should().Be("\"Name\"");
    }

    [Fact]
    public void QuoteIdentifier_EmbeddedDoubleQuotes_EscapesInternalDoubleQuotes()
    {
        _dialect.QuoteIdentifier("weird\"column").Should().Be("\"weird\"\"column\"");
    }

    [Fact]
    public void Render_SimpleWhereSpec_ProducesWhereClause()
    {
        var spec = QuerySpec<Product>.Empty.Where(p => p.IsActive);
        var model = _translator.Translate(spec);

        var result = _dialect.Render(model);

        result.Sql.Should().Contain("WHERE \"IsActive\" = @p1");
        result.Parameters.Should().ContainKey("p1").WhoseValue.Should().Be(true);
    }

    [Fact]
    public void Render_WithPagination_ProducesLimitOffset()
    {
        var spec = QuerySpec<Product>.Empty
            .Where(p => p.IsActive)
            .Skip(10)
            .Take(20);

        var model = _translator.Translate(spec);
        var result = _dialect.Render(model);

        result.Sql.Should().Contain("LIMIT @_take");
        result.Sql.Should().Contain("OFFSET @_skip");
        result.Parameters.Should().ContainKey("_take").WhoseValue.Should().Be(20);
        result.Parameters.Should().ContainKey("_skip").WhoseValue.Should().Be(10);
    }

    [Fact]
    public void Render_WithTakeOnly_ProducesLimitWithoutOffset()
    {
        var spec = QuerySpec<Product>.Empty.Take(5);
        var model = _translator.Translate(spec);
        var result = _dialect.Render(model);

        result.Sql.Should().Contain("LIMIT @_take");
        result.Sql.Should().NotContain("OFFSET");
    }

    [Fact]
    public void Render_WithOrdering_ProducesOrderBy()
    {
        var spec = QuerySpec<Product>.Empty
            .OrderBy(p => p.Price)
            .ThenByDescending(p => p.Name);

        var model = _translator.Translate(spec);
        var result = _dialect.Render(model);

        result.Sql.Should().Contain("ORDER BY \"Price\" ASC, \"Name\" DESC");
    }

    [Fact]
    public void Render_MultipleFilters_ProducesWhereClauseWithAnd()
    {
        var spec = QuerySpec<Product>.Empty.Where(p => p.IsActive).Where(p => p.Price > 10m);
        var model = _translator.Translate(spec);
        var result = _dialect.Render(model);

        result.Sql.Should().Contain("WHERE \"IsActive\" = @p1 AND \"Price\" > @p2");
    }

    [Fact]
    public void Render_WithProjections_ProducesSelectColumns()
    {
        var model = new QueryModel
        {
            TableName = "Products",
            Projections = ["Id", "Name"]
        };
        var result = _dialect.Render(model);

        result.Sql.Should().StartWith("SELECT \"Id\", \"Name\" FROM");
    }

    [Fact]
    public void Render_WithDistinct_ProducesDistinctKeyword()
    {
        var model = new QueryModel
        {
            TableName = "Products",
            IsDistinct = true
        };
        var result = _dialect.Render(model);

        result.Sql.Should().Contain("SELECT DISTINCT");
    }

    [Fact]
    public void Render_WithTableAlias_ProducesAsAlias()
    {
        var model = new QueryModel
        {
            TableName = "Products",
            TableAlias = "p"
        };
        var result = _dialect.Render(model);

        result.Sql.Should().Contain("FROM \"Products\" AS \"p\"");
    }

    [Fact]
    public void QuoteIdentifier_NullOrWhitespace_ThrowsArgumentException()
    {
        var act = () => _dialect.QuoteIdentifier(" ");
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Render_WithInPredicate_ProducesExpandedInClause()
    {
        var categories = new[] { "Electronics", "Books", "Clothing" };
        var model = new QueryModel
        {
            TableName = "Products",
            Filters = [new InPredicateNode("Category", "p1")],
            Parameters = [new SqlParameter("p1", categories)]
        };

        var result = _dialect.Render(model);

        result.Sql.Should().Contain("\"Category\" IN (@p1_0, @p1_1, @p1_2)");
        result.Sql.Should().NotContain("NOT IN");
        result.Parameters.Should().ContainKey("p1_0").WhoseValue.Should().Be("Electronics");
        result.Parameters.Should().ContainKey("p1_1").WhoseValue.Should().Be("Books");
        result.Parameters.Should().ContainKey("p1_2").WhoseValue.Should().Be("Clothing");
        result.Parameters.Should().NotContainKey("p1");
    }

    [Fact]
    public void Render_InPredicateNode_WithEmptyCollectionParameter_ProducesAlwaysFalse()
    {
        var model = new QueryModel
        {
            TableName = "T",
            Filters = [new InPredicateNode("Category", "p1")],
            Parameters = [new SqlParameter("p1", Array.Empty<string>())]
        };
        var result = _dialect.Render(model);
        result.Sql.Should().Contain("1 = 0");
    }

    [Fact]
    public void Render_InPredicateNode_NegatedWithEmptyCollectionParameter_ProducesAlwaysTrue()
    {
        var model = new QueryModel
        {
            TableName = "T",
            Filters = [new InPredicateNode("Category", "p1", Negated: true)],
            Parameters = [new SqlParameter("p1", Array.Empty<string>())]
        };
        var result = _dialect.Render(model);
        result.Sql.Should().Contain("1 = 1");
    }

    [Fact]
    public void Render_EmptyCollectionInPredicate_ProducesAlwaysFalse()
    {
        var empty = Array.Empty<string>();
        var spec = QuerySpec<Product>.Empty.Where(p => empty.Contains(p.Category));

        var model = _translator.Translate(spec);
        var result = _dialect.Render(model);

        result.Sql.Should().Contain("1 = 0");
    }

    [Fact]
    public void Render_AllOperators_ProduceCorrectSql()
    {
        var spec = QuerySpec<Product>.Empty
            .Where(p => p.Price < 100m)
            .Where(p => p.Price <= 100m)
            .Where(p => p.Price >= 10m)
            .Where(p => p.Price != 50m);

        var model = _translator.Translate(spec);
        var result = _dialect.Render(model);

        result.Sql.Should().Contain("\"Price\" < @p1");
        result.Sql.Should().Contain("\"Price\" <= @p2");
        result.Sql.Should().Contain("\"Price\" >= @p3");
        result.Sql.Should().Contain("\"Price\" <> @p4");
    }

    [Fact]
    public void Render_EmptyCollectionNotInPredicate_ProducesAlwaysTrue()
    {
        var empty = Array.Empty<string>();
        var spec = QuerySpec<Product>.Empty.Where(p => !empty.Contains(p.Category));

        var model = _translator.Translate(spec);
        var result = _dialect.Render(model);

        result.Sql.Should().Contain("NOT (1 = 0)");
    }

    [Fact]
    public void Render_WithLikePredicate_ProducesLikeNotIlike()
    {
        var spec = QuerySpec<Product>.Empty.Where(p => p.Name.StartsWith("Widget"));

        var model = _translator.Translate(spec);
        var result = _dialect.Render(model);

        result.Sql.Should().Contain("LIKE");
        result.Sql.Should().NotContain("ILIKE");
    }

    [Fact]
    public void Render_ComplexSpec_ProducesFullQuery()
    {
        var categories = new[] { "A", "B" };
        var spec = QuerySpec<Product>.Empty
            .Where(p => p.IsActive)
            .Where(p => p.Price > 10m)
            .Where(p => categories.Contains(p.Category))
            .OrderByDescending(p => p.Price)
            .Skip(0)
            .Take(50);

        var model = _translator.Translate(spec);
        var result = _dialect.Render(model);

        result.Sql.Should().StartWith("SELECT *");
        result.Sql.Should().Contain("FROM \"Products\"");
        result.Sql.Should().Contain("WHERE");
        result.Sql.Should().Contain("ORDER BY");
        result.Sql.Should().Contain("LIMIT");
        result.Sql.Should().Contain("OFFSET");
    }

    [Fact]
    public void Render_NullModel_ThrowsArgumentNullException()
    {
        var act = () => _dialect.Render(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Default_Singleton_IsNotNull()
    {
        SqliteDialect.Default.Should().NotBeNull();
    }

    [Fact]
    public void Render_AndPredicateNode_ProducesAndClause()
    {
        var model = new QueryModel
        {
            TableName = "T",
            Filters = [new AndPredicateNode(
                new BinaryPredicateNode("A", SqlBinaryOperator.Equal, "p1"),
                new BinaryPredicateNode("B", SqlBinaryOperator.Equal, "p2")
            )]
        };
        var result = _dialect.Render(model);
        result.Sql.Should().Contain("(\"A\" = @p1 AND \"B\" = @p2)");
    }

    [Fact]
    public void Render_OrPredicateNode_ProducesOrClause()
    {
        var model = new QueryModel
        {
            TableName = "T",
            Filters = [new OrPredicateNode(
                new BinaryPredicateNode("A", SqlBinaryOperator.Equal, "p1"),
                new BinaryPredicateNode("B", SqlBinaryOperator.Equal, "p2")
            )]
        };
        var result = _dialect.Render(model);
        result.Sql.Should().Contain("(\"A\" = @p1 OR \"B\" = @p2)");
    }

    [Fact]
    public void Render_NotPredicateNode_ProducesNotClause()
    {
        var model = new QueryModel
        {
            TableName = "T",
            Filters = [new NotPredicateNode(
                new BinaryPredicateNode("A", SqlBinaryOperator.Equal, "p1")
            )]
        };
        var result = _dialect.Render(model);
        result.Sql.Should().Contain("NOT (\"A\" = @p1)");
    }

    [Fact]
    public void Render_InPredicateNode_Negated_ProducesNotIn()
    {
        var model = new QueryModel
        {
            TableName = "T",
            Filters = [new InPredicateNode("A", "p1") { Negated = true }],
            Parameters = [new SqlParameter("p1", new int[] { 1, 2 })]
        };
        var result = _dialect.Render(model);
        result.Sql.Should().Contain("\"A\" NOT IN (@p1_0, @p1_1)");
    }

    [Fact]
    public void Render_InPredicateNode_NegatedEmpty_ProducesAlwaysTrue()
    {
        var model = new QueryModel
        {
            TableName = "T",
            Filters = [new InPredicateNode("A", "p1") { Negated = true }],
            // no parameters provided for p1
        };
        var result = _dialect.Render(model);
        result.Sql.Should().Contain("1 = 1");
    }

    [Fact]
    public void Render_BetweenPredicate_RendersCorrectly()
    {
        var model = new QueryModel
        {
            TableName = "products",
            Filters = [new BetweenPredicateNode("price", "p1", "p2")],
            Orders = [],
            Parameters = [new SqlParameter("p1", 10), new SqlParameter("p2", 50)]
        };

        var query = _dialect.Render(model);
        query.Sql.Should().Be("SELECT * FROM \"products\" WHERE \"price\" BETWEEN @p1 AND @p2");
    }

    [Fact]
    public void Render_FullTextPredicate_RendersCorrectly()
    {
        var model = new QueryModel
        {
            TableName = "articles",
            Filters = [new FullTextPredicateNode("body", "p1")],
            Orders = [],
            Parameters = [new SqlParameter("p1", "database")]
        };

        var query = _dialect.Render(model);
        query.Sql.Should().Be("SELECT * FROM \"articles\" WHERE \"body\" LIKE '%' || REPLACE(REPLACE(REPLACE(@p1, '\\', '\\\\'), '%', '\\%'), '_', '\\_') || '%' ESCAPE '\\'");
    }

    [Fact]
    public void Render_RangePredicate_RendersCorrectly()
    {
        var model = new QueryModel
        {
            TableName = "events",
            Filters = [new RangePredicateNode("event_date", "p1", "p2")],
            Orders = [],
            Parameters = [new SqlParameter("p1", "2025-01-01"), new SqlParameter("p2", "2025-12-31")]
        };

        var query = _dialect.Render(model);
        query.Sql.Should().Be("SELECT * FROM \"events\" WHERE (\"event_date\" >= @p1 AND \"event_date\" <= @p2)");
    }

    [Fact]
    public void Render_BetweenPredicate_Negated_RendersCorrectly()

    {
        var model = new QueryModel
        {
            TableName = "products",
            Filters = [new BetweenPredicateNode("price", "p1", "p2") { Negated = true }],
            Parameters = [new SqlParameter("p1", 10), new SqlParameter("p2", 50)]
        };

        var query = _dialect.Render(model);
        query.Sql.Should().Be("SELECT * FROM \"products\" WHERE \"price\" NOT BETWEEN @p1 AND @p2");
    }

    [Fact]
    public void RawPredicateNode_IsDeleted_AndColumnComparisonRendersQuotedIdentifiers()
    {
        typeof(SqlPredicateNode).Assembly.GetType("EricksonLopez.Specification.Sql.RawPredicateNode").Should().BeNull();
        var model = new QueryModel
        {
            TableName = "products",
            Filters = [new ColumnComparisonPredicateNode("price", SqlBinaryOperator.GreaterThan, "cost")]
        };

        var query = _dialect.Render(model);
        query.Sql.Should().Be("SELECT * FROM \"products\" WHERE \"price\" > \"cost\"");
    }

    [Fact]
    public void Render_UnknownPredicateNode_ThrowsNotSupportedException()
    {
        var model = new QueryModel
        {
            TableName = "products",
            Filters = [new CustomUnknownSqlPredicateNode()]
        };

        var act = () => _dialect.Render(model);
        act.Should().Throw<NotSupportedException>()
            .WithMessage("*Unknown predicate node type: CustomUnknownSqlPredicateNode*");
    }

    [Theory]
    [InlineData(SqlBinaryOperator.Like, " LIKE @p1")]
    [InlineData(SqlBinaryOperator.LikeStartsWith, " LIKE @p1")]
    [InlineData(SqlBinaryOperator.LikeEndsWith, " LIKE @p1")]
    [InlineData(SqlBinaryOperator.NotLike, " NOT LIKE @p1")]
    [InlineData(SqlBinaryOperator.IsNull, " IS NULL")]
    [InlineData(SqlBinaryOperator.IsNotNull, " IS NOT NULL")]
    public void Render_RemainingOperators_RendersCorrectSql(SqlBinaryOperator op, string expectedSuffix)

    {
        var model = new QueryModel
        {
            TableName = "T",
            Filters = [new BinaryPredicateNode("Col", op, "p1")]
        };

        var query = _dialect.Render(model);
        query.Sql.Should().Be($"SELECT * FROM \"T\" WHERE \"Col\"{expectedSuffix}");
    }

    [Fact]
    public void Render_UnsupportedOperator_ThrowsNotSupportedException()
    {
        var model = new QueryModel
        {
            TableName = "T",
            Filters = [new BinaryPredicateNode("Col", (SqlBinaryOperator)999, "p1")]
        };

        var act = () => _dialect.Render(model);
        act.Should().Throw<NotSupportedException>()
            .WithMessage("*Operator '999' is not supported by SQLite dialect.*");
    }

    [Fact]
    public void QuoteIdentifier_WithNullByte_ThrowsArgumentException()
    {
        var act = () => _dialect.QuoteIdentifier("bad\0column");
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Render_WithSkipOnly_ProducesLimitMinusOneOffsetAndSkipParameter()
    {
        var spec = QuerySpec<Product>.Empty.Skip(15);
        var model = _translator.Translate(spec);

        var result = _dialect.Render(model);

        result.Sql.Should().Contain("LIMIT -1 OFFSET @_skip");
        result.Parameters.Should().ContainKey("_skip").WhoseValue.Should().Be(15);
    }

    [Fact]
    public void RenderPagination_NullArguments_ThrowsArgumentNullException()
    {
        var method = typeof(SqliteDialect).GetMethod(
            "RenderPagination",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var sb = new System.Text.StringBuilder();
        var model = new QueryModel { TableName = "Products" };
        var parameters = new System.Collections.Generic.Dictionary<string, object?>();

        var actSql = () => method.Invoke(_dialect, [null, model, parameters]);
        actSql.Should().Throw<System.Reflection.TargetInvocationException>()
            .WithInnerException<ArgumentNullException>();

        var actModel = () => method.Invoke(_dialect, [sb, null, parameters]);
        actModel.Should().Throw<System.Reflection.TargetInvocationException>()
            .WithInnerException<ArgumentNullException>();

        var actParams = () => method.Invoke(_dialect, [sb, model, null]);
        actParams.Should().Throw<System.Reflection.TargetInvocationException>()
            .WithInnerException<ArgumentNullException>();
    }

    private sealed record CustomUnknownSqlPredicateNode : SqlPredicateNode;
}





