// Copyright © Erickson Lopez. MIT License.
using System;
using System.Text;
using AwesomeAssertions;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Sql;
using Xunit;

namespace EricksonLopez.Specification.PostgreSql.Tests;

public sealed class PostgreSqlDialectCommentSanitizationTests
{
    private readonly PostgreSqlDialect _dialect = PostgreSqlDialect.Default;

    [Theory]
    [InlineData("Safe\r\nDROP TABLE users; --")]
    [InlineData("Trace\n; DELETE FROM orders; --")]
    [InlineData("Multi\r\nLine\nAttack\rPayload\nSELECT 1")]
    public void Render_AdversarialMultiLineTag_NeverBreaksOutOfComments(string tag)
    {
        var model = new QueryModel
        {
            TableName = "products",
            Tag = tag
        };

        var query = _dialect.Render(model);

        var lines = query.Sql.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
        int selectIdx = Array.FindIndex(lines, l => l.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase));
        selectIdx.Should().BeGreaterThan(0);

        for (int i = 0; i < selectIdx; i++)
        {
            lines[i].Should().StartWith("-- ");
        }
        lines[selectIdx].Should().StartWith("SELECT");
    }

    [Fact]
    public void Render_PathologicalRandomNewlines_CommentIntegrityPreserved()
    {
        var random = new Random(123);
        string[] seps = ["\r\n", "\r", "\n"];
        var sb = new StringBuilder();
        for (int i = 0; i < 1000; i++)
        {
            sb.Append($"Line_{i}_DROP TABLE accounts;").Append(seps[random.Next(seps.Length)]);
        }

        var model = new QueryModel
        {
            TableName = "products",
            Tag = sb.ToString()
        };

        var query = _dialect.Render(model);
        var lines = query.Sql.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
        int selectIdx = Array.FindIndex(lines, l => l.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase));
        selectIdx.Should().BeGreaterThan(0);

        for (int i = 0; i < selectIdx; i++)
        {
            lines[i].Should().StartWith("-- ");
        }
    }
}
