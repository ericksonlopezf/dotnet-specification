// Copyright © Erickson Lopez. MIT License.
using System;
using System.Linq;
using AwesomeAssertions;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Sql;
using Xunit;

namespace EricksonLopez.Specification.PostgreSql.Tests;

/// <summary>
/// Domain model used in PostgreSQL dialect tests.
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
/// Unit tests for <see cref="PostgreSqlDialect"/>.
/// </summary>
public sealed class PostgreSqlDialectTests
{
    private readonly PostgreSqlDialect _dialect = PostgreSqlDialect.Default;
    // Use VerbatimColumnNameResolver so column names match C# property names exactly
    private readonly QuerySpecTranslator<Product> _translator =
        new("Products", VerbatimColumnNameResolver.Default);

    [Fact]
    public void DialectName_DefaultInstance_IsPostgreSql()
    {
        _dialect.DialectName.Should().Be("PostgreSQL");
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
    public void Render_EmptyModel_ProducesSelectStar()
    {
        var model = _translator.Translate(QuerySpec<Product>.Empty);
        var query = _dialect.Render(model);

        query.Sql.Should().Be("SELECT * FROM \"Products\"");
        query.Parameters.Should().BeEmpty();
    }

    [Fact]
    public void Render_QueryTypeCount_ProducesSelectCount()
    {
        var model = new QueryModel { TableName = "t", QueryType = SqlQueryType.Count };
        var query = _dialect.Render(model);
        query.Sql.Should().StartWith("SELECT COUNT(*) FROM \"t\"");
    }

    [Fact]
    public void Render_QueryTypeExists_ProducesSelect1()
    {
        var model = new QueryModel { TableName = "t", QueryType = SqlQueryType.Exists };
        var query = _dialect.Render(model);
        query.Sql.Should().StartWith("SELECT 1 FROM \"t\"");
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
        result.Parameters.Should().ContainKey("_take").WhoseValue.Should().Be(5);
        result.Parameters.Should().NotContainKey("_skip");
    }

    [Fact]
    public void Render_WithSkipOnly_ProducesOffsetWithoutLimit()
    {
        var spec = QuerySpec<Product>.Empty.Skip(15);
        var model = _translator.Translate(spec);
        var result = _dialect.Render(model);

        result.Sql.Should().Contain("OFFSET @_skip");
        result.Sql.Should().NotContain("LIMIT");
        result.Parameters.Should().ContainKey("_skip").WhoseValue.Should().Be(15);
        result.Parameters.Should().NotContainKey("_take");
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

        result.Sql.Should().Contain("\"Category\" = ANY(@p1)");
        result.Parameters.Should().ContainKey("p1").WhoseValue.Should().BeEquivalentTo(categories);
    }

    [Fact]
    public void Render_EmptyCollectionInPredicate_ProducesAlwaysFalse()
    {
        var empty = Array.Empty<string>();
        var spec = QuerySpec<Product>.Empty.Where(p => empty.Contains(p.Category));

        var model = _translator.Translate(spec);
        var result = _dialect.Render(model);

        result.Sql.Should().Contain("\"Category\" = ANY(@p1)");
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

        result.Sql.Should().Contain("NOT (\"Category\" = ANY(@p1))");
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
        PostgreSqlDialect.Default.Should().NotBeNull();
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
        result.Sql.Should().Contain("NOT (\"A\" = ANY(@p1))");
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
        var query = _dialect.Render(model);

        query.Sql.Should().Contain("NOT (\"A\" = ANY(@p1))");
    }

    [Fact]
    public void Render_BetweenPredicate_NegatedAndNonNegated_RendersCorrectly()
    {
        var model = new QueryModel
        {
            TableName = "products",
            Filters = [
                new BetweenPredicateNode("price", "p1", "p2") { Negated = false },
                new BetweenPredicateNode("weight", "p3", "p4") { Negated = true }
            ],
            Parameters = [
                new SqlParameter("p1", 10), new SqlParameter("p2", 50),
                new SqlParameter("p3", 1), new SqlParameter("p4", 5)
            ]
        };

        var query = _dialect.Render(model);
        query.Sql.Should().Contain("\"price\" BETWEEN @p1 AND @p2");
        query.Sql.Should().Contain("\"weight\" NOT BETWEEN @p3 AND @p4");
    }

    [Fact]
    public void Render_FullTextPredicate_RendersCorrectly()
    {
        var model = new QueryModel
        {
            TableName = "articles",
            Filters = [new FullTextPredicateNode("body", "p1", "english")],
            Parameters = [new SqlParameter("p1", "postgres")]
        };

        var query = _dialect.Render(model);
        query.Sql.Should().Be("SELECT * FROM \"articles\" WHERE to_tsvector('english', \"body\") @@ plainto_tsquery('english', @p1)");
    }

    [Fact]
    public void Render_RangePredicate_RendersCorrectly()
    {
        var model = new QueryModel
        {
            TableName = "events",
            Filters = [new RangePredicateNode("age", "p1", "p2")],
            Parameters = [new SqlParameter("p1", 18), new SqlParameter("p2", 65)]
        };

        var query = _dialect.Render(model);
        query.Sql.Should().Be("SELECT * FROM \"events\" WHERE (\"age\" >= @p1 AND \"age\" <= @p2)");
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
    [InlineData(SqlBinaryOperator.Equal, false, " = @p1")]
    [InlineData(SqlBinaryOperator.NotEqual, false, " <> @p1")]
    [InlineData(SqlBinaryOperator.GreaterThan, false, " > @p1")]
    [InlineData(SqlBinaryOperator.GreaterThanOrEqual, false, " >= @p1")]
    [InlineData(SqlBinaryOperator.LessThan, false, " < @p1")]
    [InlineData(SqlBinaryOperator.LessThanOrEqual, false, " <= @p1")]
    [InlineData(SqlBinaryOperator.Like, false, " LIKE @p1")]
    [InlineData(SqlBinaryOperator.Like, true, " ILIKE @p1")]
    [InlineData(SqlBinaryOperator.LikeStartsWith, false, " LIKE @p1")]
    [InlineData(SqlBinaryOperator.LikeStartsWith, true, " ILIKE @p1")]
    [InlineData(SqlBinaryOperator.LikeEndsWith, false, " LIKE @p1")]
    [InlineData(SqlBinaryOperator.LikeEndsWith, true, " ILIKE @p1")]
    [InlineData(SqlBinaryOperator.NotLike, false, " NOT LIKE @p1")]
    [InlineData(SqlBinaryOperator.NotLike, true, " NOT ILIKE @p1")]
    [InlineData(SqlBinaryOperator.IsNull, false, " IS NULL")]
    [InlineData(SqlBinaryOperator.IsNotNull, false, " IS NOT NULL")]
    public void Render_AllOperators_RendersCorrectSql(SqlBinaryOperator op, bool caseInsensitive, string expectedSuffix)
    {
        var dialect = new PostgreSqlDialect(useCaseInsensitiveLike: caseInsensitive);
        var model = new QueryModel
        {
            TableName = "T",
            Filters = [new BinaryPredicateNode("Col", op, "p1")]
        };

        var query = dialect.Render(model);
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
            .WithMessage("*Operator '999' is not supported by PostgreSQL dialect.*");
    }

    [Fact]
    public void QuoteIdentifier_WithNullByte_ThrowsArgumentException()
    {
        var act = () => _dialect.QuoteIdentifier("bad\0column");
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Render_NormalizeParameterValue_MaterializesTypedAndUntypedEnumerablesWhilePreservingScalarsAndArrays()
    {
        byte[] rawBytes = [1, 2, 3];
        int[] rawArray = [9, 10];
        var model = new QueryModel
        {
            TableName = "T",
            Parameters =
            [
                new SqlParameter("pNull", null),
                new SqlParameter("pStr", "abc"),
                new SqlParameter("pBytes", rawBytes),
                new SqlParameter("pArr", rawArray),
                new SqlParameter("pScalar", 42),
                new SqlParameter("pInts", new System.Collections.Generic.HashSet<int>([1, 2])),
                new SqlParameter("pLongs", new System.Collections.Generic.HashSet<long>([10L])),
                new SqlParameter("pShorts", new System.Collections.Generic.HashSet<short>([(short)3])),
                new SqlParameter("pGuids", new System.Collections.Generic.HashSet<Guid>([Guid.Empty])),
                new SqlParameter("pStrings", new System.Collections.Generic.HashSet<string>(["x"])),
                new SqlParameter("pDecimals", new System.Collections.Generic.HashSet<decimal>([1.5m])),
                new SqlParameter("pDoubles", new System.Collections.Generic.HashSet<double>([2.5])),
                new SqlParameter("pFloats", new System.Collections.Generic.HashSet<float>([3.5f])),
                new SqlParameter("pBools", new System.Collections.Generic.HashSet<bool>([true])),
                new SqlParameter("pDates", new System.Collections.Generic.HashSet<DateTime>([DateTime.UnixEpoch])),
                new SqlParameter("pOffsets", new System.Collections.Generic.HashSet<DateTimeOffset>([DateTimeOffset.UnixEpoch])),
                new SqlParameter("pDateOnlies", new System.Collections.Generic.HashSet<DateOnly>([new DateOnly(2026, 1, 1)])),
                new SqlParameter("pTimeOnlies", new System.Collections.Generic.HashSet<TimeOnly>([new TimeOnly(12, 0)])),
                new SqlParameter("pUntyped", new UntypedSequence("u1", "u2"))
            ]
        };

        var rendered = _dialect.Render(model);

        rendered.Parameters["pNull"].Should().BeNull();
        rendered.Parameters["pStr"].Should().Be("abc");
        rendered.Parameters["pBytes"].Should().BeSameAs(rawBytes);
        rendered.Parameters["pArr"].Should().BeSameAs(rawArray);
        rendered.Parameters["pScalar"].Should().Be(42);
        rendered.Parameters["pInts"].Should().BeOfType<int[]>().Which.Should().Equal(1, 2);
        rendered.Parameters["pLongs"].Should().BeOfType<long[]>().Which.Should().Equal(10L);
        rendered.Parameters["pShorts"].Should().BeOfType<short[]>().Which.Should().Equal((short)3);
        rendered.Parameters["pGuids"].Should().BeOfType<Guid[]>().Which.Should().Equal(Guid.Empty);
        rendered.Parameters["pStrings"].Should().BeOfType<string[]>().Which.Should().Equal("x");
        rendered.Parameters["pDecimals"].Should().BeOfType<decimal[]>().Which.Should().Equal(1.5m);
        rendered.Parameters["pDoubles"].Should().BeOfType<double[]>().Which.Should().Equal(2.5);
        rendered.Parameters["pFloats"].Should().BeOfType<float[]>().Which.Should().Equal(3.5f);
        rendered.Parameters["pBools"].Should().BeOfType<bool[]>().Which.Should().Equal(true);
        rendered.Parameters["pDates"].Should().BeOfType<DateTime[]>().Which.Should().Equal(DateTime.UnixEpoch);
        rendered.Parameters["pOffsets"].Should().BeOfType<DateTimeOffset[]>().Which.Should().Equal(DateTimeOffset.UnixEpoch);
        rendered.Parameters["pDateOnlies"].Should().BeOfType<DateOnly[]>().Which.Should().Equal(new DateOnly(2026, 1, 1));
        rendered.Parameters["pTimeOnlies"].Should().BeOfType<TimeOnly[]>().Which.Should().Equal(new TimeOnly(12, 0));
        rendered.Parameters["pUntyped"].Should().BeOfType<object?[]>().Which.Should().Equal("u1", "u2");
    }

    [Fact]
    public void ProtectedOverrides_NullAndNulAndLanguageGuards_EnforceContracts()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var buildIn = typeof(PostgreSqlDialect).GetMethod("BuildInExpansions", flags)!;
        var renderIn = typeof(PostgreSqlDialect).GetMethod("RenderInPredicate", flags)!;
        var renderFt = typeof(PostgreSqlDialect).GetMethod("RenderFullTextPredicate", flags)!;

        var sb = new System.Text.StringBuilder();
        var model = new QueryModel { TableName = "T" };
        var parameters = new System.Collections.Generic.Dictionary<string, object?>();
        var expansions = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.IReadOnlyList<string>>();
        var validIn = new InPredicateNode("col", "p1");
        var validFt = new FullTextPredicateNode("col", "p1", "english");

        ((Action)(() => buildIn.Invoke(_dialect, [null, parameters]))).Should().Throw<System.Reflection.TargetInvocationException>().WithInnerException<ArgumentNullException>();
        ((Action)(() => buildIn.Invoke(_dialect, [model, null]))).Should().Throw<System.Reflection.TargetInvocationException>().WithInnerException<ArgumentNullException>();

        ((Action)(() => renderIn.Invoke(_dialect, [null, validIn, expansions]))).Should().Throw<System.Reflection.TargetInvocationException>().WithInnerException<ArgumentNullException>();
        ((Action)(() => renderIn.Invoke(_dialect, [sb, null, expansions]))).Should().Throw<System.Reflection.TargetInvocationException>().WithInnerException<ArgumentNullException>();
        ((Action)(() => renderIn.Invoke(_dialect, [sb, validIn, null]))).Should().Throw<System.Reflection.TargetInvocationException>().WithInnerException<ArgumentNullException>();
        ((Action)(() => renderIn.Invoke(_dialect, [sb, new InPredicateNode("bad\0col", "p1"), expansions]))).Should().Throw<System.Reflection.TargetInvocationException>().WithInnerException<ArgumentException>();

        ((Action)(() => renderFt.Invoke(_dialect, [null, validFt]))).Should().Throw<System.Reflection.TargetInvocationException>().WithInnerException<ArgumentNullException>();
        ((Action)(() => renderFt.Invoke(_dialect, [sb, null]))).Should().Throw<System.Reflection.TargetInvocationException>().WithInnerException<ArgumentNullException>();
        ((Action)(() => renderFt.Invoke(_dialect, [sb, new FullTextPredicateNode("bad\0col", "p1", "english")]))).Should().Throw<System.Reflection.TargetInvocationException>().WithInnerException<ArgumentException>();

        var corruptedFt = new FullTextPredicateNode("col", "p1", "english");
        typeof(FullTextPredicateNode)
            .GetField("_language", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(corruptedFt, "english'; DROP TABLE users;--");
        ((Action)(() => renderFt.Invoke(_dialect, [sb, corruptedFt]))).Should().Throw<System.Reflection.TargetInvocationException>().WithInnerException<ArgumentException>();
    }

    private sealed class UntypedSequence(params object?[] items) : System.Collections.IEnumerable
    {
        public System.Collections.IEnumerator GetEnumerator() => items.GetEnumerator();
    }

    private sealed record CustomUnknownSqlPredicateNode : SqlPredicateNode;
}



