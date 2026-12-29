// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;

namespace EricksonLopez.Specification.EntityFrameworkCore.Query;

/// <summary>
/// Translates <see cref="FullTextExtensions.MatchesFullText"/> method calls to case-insensitive,
/// wildcard-escaped SQL <c>LIKE ... ESCAPE '\'</c> expressions in EF Core.
/// </summary>
internal sealed class FullTextMethodCallTranslator : IMethodCallTranslator
{
    private readonly ISqlExpressionFactory _sqlExpressionFactory;
    private static readonly MethodInfo MatchesFullTextMethod =
        typeof(FullTextExtensions).GetMethod(nameof(FullTextExtensions.MatchesFullText), [typeof(string), typeof(string)])!;

    public FullTextMethodCallTranslator(ISqlExpressionFactory sqlExpressionFactory)
    {
        _sqlExpressionFactory = sqlExpressionFactory ?? throw new ArgumentNullException(nameof(sqlExpressionFactory));
    }

    public SqlExpression? Translate(
        SqlExpression? instance,
        MethodInfo method,
        IReadOnlyList<SqlExpression> arguments,
        IDiagnosticsLogger<DbLoggerCategory.Query> logger)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (method != MatchesFullTextMethod || arguments.Count != 2)
        {
            return null;
        }

        var property = arguments[0];
        var pattern = arguments[1];
        var stringMapping = property.TypeMapping ?? pattern.TypeMapping;
        var escapeChar = _sqlExpressionFactory.Constant("\\", stringMapping);
        var lowerProperty = BuildLower(property, stringMapping);

        if (pattern is SqlConstantExpression constantPattern)
        {
            if (constantPattern.Value is not string phrase)
            {
                return _sqlExpressionFactory.Like(lowerProperty, pattern, escapeChar);
            }

            var escapedPhrase = EscapeLikePattern(phrase);
            var wildcardPattern = _sqlExpressionFactory.Constant($"%{escapedPhrase}%", stringMapping);
            return _sqlExpressionFactory.Like(lowerProperty, BuildLower(wildcardPattern, stringMapping), escapeChar);
        }

        // Dynamic parameter expression: escape '\', '%', and '_' in SQL via nested REPLACE before wrapping in '%...%'
        var escapedParam = BuildReplace(pattern, "\\", "\\\\", stringMapping);
        escapedParam = BuildReplace(escapedParam, "%", "\\%", stringMapping);
        escapedParam = BuildReplace(escapedParam, "_", "\\_", stringMapping);

        var percent = _sqlExpressionFactory.Constant("%", stringMapping);
        var concatenated = _sqlExpressionFactory.Add(
            percent,
            _sqlExpressionFactory.Add(escapedParam, percent, stringMapping),
            stringMapping);

        return _sqlExpressionFactory.Like(lowerProperty, BuildLower(concatenated, stringMapping), escapeChar);
    }

    private SqlExpression BuildLower(SqlExpression argument, RelationalTypeMapping? typeMapping) =>
        _sqlExpressionFactory.Function(
            "LOWER",
            [argument],
            nullable: true,
            argumentsPropagateNullability: [true],
            typeof(string),
            typeMapping);

    private SqlExpression BuildReplace(
        SqlExpression source,
        string oldValue,
        string newValue,
        RelationalTypeMapping? typeMapping) =>
        _sqlExpressionFactory.Function(
            "REPLACE",
            [
                source,
                _sqlExpressionFactory.Constant(oldValue, typeMapping),
                _sqlExpressionFactory.Constant(newValue, typeMapping)
            ],
            nullable: true,
            argumentsPropagateNullability: [true, true, true],
            typeof(string),
            typeMapping);

    private static string EscapeLikePattern(string value)
    {
        var sb = new StringBuilder(value.Length + 4);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c is '\\' or '%' or '_')
            {
                sb.Append('\\');
            }

            sb.Append(c);
        }

        return sb.ToString();
    }
}
