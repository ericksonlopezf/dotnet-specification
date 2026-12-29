// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AwesomeAssertions;
using EricksonLopez.Specification.MsSql;
using EricksonLopez.Specification.Sql;
using Xunit;

namespace EricksonLopez.Specification.Sql.Tests;

/// <summary>
/// Empirical Challenger R2-M1-2 verification suite for <see cref="SqlDialectBase.Render"/>:
/// - Extreme adversarial payloads with thousands of random newline sequences (\r\n, \r, \n).
/// - Pathological multi-line SQL injection vectors.
/// - Unicode line terminators, embedded null bytes, and boundary sequences.
/// - Invariant check: No line emitted prior to the SQL statement is ever rendered without "-- " prefix.
/// </summary>
public sealed class ChallengerR2M1SqlEmpiricalTests
{
    private sealed class CustomTestDialect : SqlDialectBase
    {
        public static readonly CustomTestDialect Instance = new();
        public override string DialectName => "CustomTestDialect";
        public override string QuoteIdentifier(string identifier)
        {
            RejectNullCharacters(identifier, nameof(identifier));
            return $"\"{identifier}\"";
        }
    }

    private static readonly ISqlDialect[] DialectsUnderTest =
    [
        CustomTestDialect.Instance,
        MsSqlDialect.Default
    ];

    [Theory]
    [InlineData("SafeTag\r\nDROP TABLE Users; --")]
    [InlineData("TraceLog\n; TRUNCATE TABLE Orders; --")]
    [InlineData("QueryTag\rDELETE FROM Accounts WHERE 1=1;")]
    [InlineData("Comment\r\n\r\nALTER TABLE Users DROP COLUMN Password;\r\n")]
    [InlineData("Multi\r\nLine\nInjection\rAttempt\n-- comment breakout\r\nSELECT * FROM Secrets")]
    [InlineData("Adversarial\nUNION ALL SELECT * FROM Passwords\n--")]
    [InlineData("Batch\r\nEXEC xp_cmdshell 'dir';\r\n--")]
    [InlineData("Injected\nSHUTDOWN WITH NOWAIT;\n")]
    public void Challenge_MultiLineSqlInjectionPayloads_AllDialects_NeverBreakOutOfComments(string maliciousTag)
    {
        foreach (var dialect in DialectsUnderTest)
        {
            var model = new QueryModel
            {
                TableName = "AuditLogs",
                Tag = maliciousTag
            };

            var query = dialect.Render(model);

            AssertAllPrecedingLinesAreComments(query.Sql, "AuditLogs");
        }
    }

    [Fact]
    public void Challenge_PathologicalGenerator_10000LinesWithRandomNewlines_StrictCommentIntegrity()
    {
        var random = new Random(42);
        string[] newlineDelimiters = ["\r\n", "\r", "\n"];
        string[] maliciousPayloads =
        [
            "DROP TABLE users;",
            "TRUNCATE TABLE logs;",
            "ALTER TABLE accounts DROP COLUMN balance;",
            "DELETE FROM secrets WHERE 1=1;",
            "EXEC sp_msforeachtable 'DROP TABLE ?'",
            "-- nested comment attack",
            "/* block comment attack */",
            "SELECT * FROM super_secret_credentials;",
            "GRANT ALL PRIVILEGES TO hacker;"
        ];

        var sb = new StringBuilder(100_000);
        const int lineCount = 10_000;

        for (int i = 0; i < lineCount; i++)
        {
            if (i > 0)
            {
                // Random newline delimiter sequence
                sb.Append(newlineDelimiters[random.Next(newlineDelimiters.Length)]);
            }

            // Alternating empty lines and payloads
            if (random.Next(3) == 0)
            {
                // Consecutive blank line
                continue;
            }

            var payload = maliciousPayloads[random.Next(maliciousPayloads.Length)];
            sb.Append($"Line_{i}_{payload}");
        }

        var adversarialTag = sb.ToString();

        foreach (var dialect in DialectsUnderTest)
        {
            var model = new QueryModel
            {
                TableName = "SensitiveData",
                Tag = adversarialTag
            };

            var query = dialect.Render(model);

            AssertAllPrecedingLinesAreComments(query.Sql, "SensitiveData");
        }
    }

    [Fact]
    public void Challenge_UnicodeLineTerminators_RenderSafely()
    {
        // Unicode line terminators:
        // \u0085 (NEL - Next Line)
        // \u2028 (LS - Line Separator)
        // \u2029 (PS - Paragraph Separator)
        // \u000B (VT - Vertical Tab)
        // \u000C (FF - Form Feed)
        var complexTag = "TagPrefix\r\n" +
                         "LineWithNEL\u0085Payload1\r" +
                         "LineWithLS\u2028Payload2\n" +
                         "LineWithPS\u2029Payload3\r\n" +
                         "LineWithVT\u000BPayload4\n" +
                         "LineWithFF\u000CPayload5Tail";

        foreach (var dialect in DialectsUnderTest)
        {
            var model = new QueryModel
            {
                TableName = "Employees",
                Tag = complexTag
            };

            var query = dialect.Render(model);

            AssertAllPrecedingLinesAreComments(query.Sql, "Employees");
        }
    }

    [Fact]
    public void Challenge_EmbeddedNullBytesInTagOrIdentifiers_ThrowArgumentExceptionFailClosed()
    {
        foreach (var dialect in DialectsUnderTest)
        {
            var tagModel = new QueryModel
            {
                TableName = "Employees",
                Tag = "TagPrefix\0EmbeddedNull\r\nDROP TABLE Employees;"
            };

            Action actTag = () => dialect.Render(tagModel);
            actTag.Should().Throw<ArgumentException>();

            var tableModel = new QueryModel
            {
                TableName = "Employees\0Injected"
            };

            Action actTable = () => dialect.Render(tableModel);
            actTable.Should().Throw<ArgumentException>();

            Action actQuote = () => dialect.QuoteIdentifier("col\0injected");
            actQuote.Should().Throw<ArgumentException>();
        }
    }

    [Fact]
    public void Challenge_BoundaryConditions_LeadingTrailingAndConsecutiveNewlines()
    {
        string[] boundaryTags =
        [
            "\r\n\r\n\r\nTarget",
            "Target\r\n\r\n\r\n",
            "\n\n\nTarget\n\n\n",
            "\r\r\rTarget\r\r\r",
            "\r\n\n\r\r\nTarget\r\n\n\r\r\n",
            "   \r\n   Line1   \n   \r\n   Line2   \r\n   "
        ];

        foreach (var dialect in DialectsUnderTest)
        {
            foreach (var tag in boundaryTags)
            {
                var model = new QueryModel
                {
                    TableName = "Orders",
                    Tag = tag
                };

                var query = dialect.Render(model);

                AssertAllPrecedingLinesAreComments(query.Sql, "Orders");
            }
        }
    }

    [Fact]
    public void Challenge_OnlyWhitespaceAndNewlines_DoesNotEmitComments()
    {
        string[] emptyTags =
        [
            "",
            "   ",
            "\t\t",
            "\r\n",
            "\n",
            "\r",
            "\r\n\r\n\r\n",
            "   \r\n\t   \n  \r  "
        ];

        foreach (var dialect in DialectsUnderTest)
        {
            foreach (var tag in emptyTags)
            {
                var model = new QueryModel
                {
                    TableName = "Orders",
                    Tag = tag
                };

                var query = dialect.Render(model);

                query.Sql.Should().NotContain("--");
                query.Sql.Should().StartWith("SELECT");
            }
        }
    }

    /// <summary>
    /// Oracle invariant assertion:
    /// Splitting the rendered SQL on all valid newline characters must yield comment lines (starting with "-- ")
    /// for every line prior to the SQL statement, followed immediately by the untouched query.
    /// </summary>
    private static void AssertAllPrecedingLinesAreComments(string renderedSql, string tableName)
    {
        renderedSql.Should().NotBeNullOrWhiteSpace();

        // Split on standard newline representations
        var physicalLines = renderedSql.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);

        // Find index of the first statement line (SELECT)
        int selectIndex = -1;
        for (int i = 0; i < physicalLines.Length; i++)
        {
            if (physicalLines[i].TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                selectIndex = i;
                break;
            }
        }

        selectIndex.Should().BeGreaterThan(0,
            "The rendered SQL must contain at least one comment line before the SELECT statement.");

        // Assert EVERY line prior to selectIndex starts with "-- "
        for (int i = 0; i < selectIndex; i++)
        {
            var commentLine = physicalLines[i];
            commentLine.Should().StartWith("-- ",
                $"Line {i} prior to SELECT must start with comment delimiter '-- '. Actual: '{commentLine}'");
        }

        // Assert the SELECT statement line begins with SELECT and references the table
        var selectLine = physicalLines[selectIndex];
        selectLine.Should().StartWith("SELECT");
        selectLine.Should().Contain(tableName);
    }
}
