// Copyright © Erickson Lopez. MIT License.
using System;
using AwesomeAssertions;
using EricksonLopez.Specification.MsSql;
using EricksonLopez.Specification.Sql;
using Xunit;

namespace EricksonLopez.Specification.Sql.Tests;

public sealed class SqlDialectCommentSanitizationTests
{
    private readonly MsSqlDialect _dialect = MsSqlDialect.Default;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n   \n")]
    public void Render_NullOrWhitespaceTag_DoesNotEmitComment(string? invalidTag)
    {
        var model = new QueryModel
        {
            TableName = "Customers",
            Tag = invalidTag
        };

        var query = _dialect.Render(model);

        query.Sql.Should().NotContain("--");
        query.Sql.Should().StartWith("SELECT * FROM [Customers]");
    }

    [Fact]
    public void Render_SingleLineTag_EmitsSingleCommentLine()
    {
        var model = new QueryModel
        {
            TableName = "Customers",
            Tag = "GetActiveCustomers"
        };

        var query = _dialect.Render(model);

        query.Sql.Should().StartWith("-- GetActiveCustomers\nSELECT * FROM [Customers]");
    }

    [Fact]
    public void Render_MultiLineTag_Crlf_PrefixesEveryLineWithCommentDash()
    {
        var model = new QueryModel
        {
            TableName = "Customers",
            Tag = "TraceId: 12345\r\nModule: Billing"
        };

        var query = _dialect.Render(model);

        query.Sql.Should().StartWith("-- TraceId: 12345\n-- Module: Billing\nSELECT * FROM [Customers]");
    }

    [Fact]
    public void Render_MultiLineTag_Lf_PrefixesEveryLineWithCommentDash()
    {
        var model = new QueryModel
        {
            TableName = "Customers",
            Tag = "Line1\nLine2\nLine3"
        };

        var query = _dialect.Render(model);

        query.Sql.Should().StartWith("-- Line1\n-- Line2\n-- Line3\nSELECT * FROM [Customers]");
    }

    [Fact]
    public void Render_MultiLineTag_Cr_PrefixesEveryLineWithCommentDash()
    {
        var model = new QueryModel
        {
            TableName = "Customers",
            Tag = "Line1\rLine2"
        };

        var query = _dialect.Render(model);

        query.Sql.Should().StartWith("-- Line1\n-- Line2\nSELECT * FROM [Customers]");
    }

    [Fact]
    public void Render_MultiLineTag_MixedNewlines_PrefixesEveryLineWithCommentDash()
    {
        var model = new QueryModel
        {
            TableName = "Customers",
            Tag = "Line1\r\nLine2\nLine3\rLine4"
        };

        var query = _dialect.Render(model);

        query.Sql.Should().StartWith("-- Line1\n-- Line2\n-- Line3\n-- Line4\nSELECT * FROM [Customers]");
    }

    [Fact]
    public void Render_MultiLineTag_ConsecutiveNewlines_PreservesEmptyCommentLines()
    {
        var model = new QueryModel
        {
            TableName = "Customers",
            Tag = "Header\r\n\r\nBody"
        };

        var query = _dialect.Render(model);

        query.Sql.Should().StartWith("-- Header\n-- \n-- Body\nSELECT * FROM [Customers]");
    }

    [Fact]
    public void Render_MultiLineTag_TrailingNewline_PrefixesTrailingEmptyLine()
    {
        var model = new QueryModel
        {
            TableName = "Customers",
            Tag = "Header\n"
        };

        var query = _dialect.Render(model);

        query.Sql.Should().StartWith("-- Header\n-- \nSELECT * FROM [Customers]");
    }

    [Fact]
    public void Render_MultiLineTag_LeadingNewline_PrefixesLeadingEmptyLine()
    {
        var model = new QueryModel
        {
            TableName = "Customers",
            Tag = "\nBody"
        };

        var query = _dialect.Render(model);

        query.Sql.Should().StartWith("-- \n-- Body\nSELECT * FROM [Customers]");
    }

    [Theory]
    [InlineData("SafePrefix\r\nDROP TABLE Users; --")]
    [InlineData("AuditLog\n; DELETE FROM Orders WHERE 1=1; --")]
    [InlineData("QueryTag\rDROP DATABASE master;")]
    [InlineData("Trace\r\n\r\nTRUNCATE TABLE AuditLogs;\r\n--")]
    public void Render_AdversarialSqlInjectionPayload_SafelyNeutralizedInComments(string maliciousTag)
    {
        var model = new QueryModel
        {
            TableName = "Customers",
            Tag = maliciousTag
        };

        var query = _dialect.Render(model);

        // Verify that every line before the SELECT query starts with "-- "
        var lines = query.Sql.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
        var commentLines = lines[..^1]; // all lines except the last SELECT line
        foreach (var commentLine in commentLines)
        {
            if (string.IsNullOrWhiteSpace(commentLine)) continue;
            commentLine.Should().StartWith("-- ");
        }

        // The main statement must remain uncorrupted
        lines[^1].Should().StartWith("SELECT * FROM [Customers]");
    }
}
