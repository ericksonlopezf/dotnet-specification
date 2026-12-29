// Copyright © Erickson Lopez. MIT License.
using System;
using System.Text;
using AwesomeAssertions;
using EricksonLopez.Specification.MariaDb;
using EricksonLopez.Specification.Sql;
using Xunit;

namespace EricksonLopez.Specification.MariaDb.Tests;

public sealed class MariaDbDialectCommentSanitizationTests
{
    private readonly MariaDbDialect _dialect = MariaDbDialect.Default;

    [Theory]
    [InlineData("Safe\r\nDROP TABLE users; --")]
    [InlineData("Trace\n; DELETE FROM orders; --")]
    [InlineData("Multi\r\nLine\nAttack\rPayload\nSELECT 1")]
    public void Render_AdversarialMultiLineTag_NeverBreaksOutOfComments(string tag)
    {
        var model = new QueryModel
        {
            TableName = "items",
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
        var random = new Random(1011);
        string[] seps = ["\r\n", "\r", "\n"];
        var sb = new StringBuilder();
        for (int i = 0; i < 1000; i++)
        {
            sb.Append($"Line_{i}_DROP DATABASE mariadb;").Append(seps[random.Next(seps.Length)]);
        }

        var model = new QueryModel
        {
            TableName = "items",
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
