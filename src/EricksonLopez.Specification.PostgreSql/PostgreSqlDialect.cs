// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using EricksonLopez.Specification.Sql;

namespace EricksonLopez.Specification.PostgreSql;

/// <summary>
/// Renders <see cref="QueryModel"/> instances as PostgreSQL-compatible SQL.
/// </summary>
/// <remarks>
/// <para>
/// Key PostgreSQL-specific behaviors:
/// </para>
/// <list type="bullet">
/// <item>Identifiers are quoted with double-quotes: <c>"table_name"</c></item>
/// <item>Parameters use the named format: <c>@paramName</c></item>
/// <item>LIMIT and OFFSET for pagination</item>
/// <item>Native array binding (<c>= ANY(@param)</c>) for collection membership</item>
/// <item>ILIKE for case-insensitive string matching (opt-in)</item>
/// </list>
/// </remarks>
public sealed class PostgreSqlDialect : SqlDialectBase
{
    /// <summary>Gets the shared singleton instance with default configuration.</summary>
    public static readonly PostgreSqlDialect Default = new();

    /// <inheritdoc/>
    public override string DialectName => "PostgreSQL";

    private readonly bool _useCaseInsensitiveLike;

    /// <summary>
    /// Initializes a new instance of the <see cref="PostgreSqlDialect"/> class.
    /// </summary>
    /// <param name="useCaseInsensitiveLike">
    /// When <see langword="true"/>, LIKE is rendered as ILIKE for case-insensitive matching.
    /// Default is <see langword="false"/>.
    /// </param>
    public PostgreSqlDialect(bool useCaseInsensitiveLike = false)
    {
        _useCaseInsensitiveLike = useCaseInsensitiveLike;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><paramref name="identifier"/> is <see langword="null"/>, whitespace, or contains NUL characters.</exception>
    public override string QuoteIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        RejectNullCharacters(identifier, nameof(identifier));
        return $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    /// <inheritdoc/>
    protected override object? NormalizeParameterValue(object? value)
    {
        if (value is null or string or byte[] or Array)
        {
            return value;
        }

        if (value is IEnumerable enumerable)
        {
            return enumerable switch
            {
                IEnumerable<int> ints => ints.ToArray(),
                IEnumerable<long> longs => longs.ToArray(),
                IEnumerable<short> shorts => shorts.ToArray(),
                IEnumerable<Guid> guids => guids.ToArray(),
                IEnumerable<string> strings => strings.ToArray(),
                IEnumerable<decimal> decimals => decimals.ToArray(),
                IEnumerable<double> doubles => doubles.ToArray(),
                IEnumerable<float> floats => floats.ToArray(),
                IEnumerable<bool> bools => bools.ToArray(),
                IEnumerable<DateTime> dates => dates.ToArray(),
                IEnumerable<DateTimeOffset> offsets => offsets.ToArray(),
                IEnumerable<DateOnly> dateOnlies => dateOnlies.ToArray(),
                IEnumerable<TimeOnly> timeOnlies => timeOnlies.ToArray(),
                _ => MaterializeUntypedArray(enumerable)
            };
        }

        return value;
    }

    private static object?[] MaterializeUntypedArray(IEnumerable enumerable)
    {
        var list = new List<object?>();
        foreach (var item in enumerable)
        {
            list.Add(item);
        }

        return list.ToArray();
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> or <paramref name="parameters"/> is <see langword="null"/>.</exception>
    protected override Dictionary<string, IReadOnlyList<string>> BuildInExpansions(
        QueryModel model, Dictionary<string, object?> parameters)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(parameters);

        // PostgreSQL uses native array binding (= ANY(@param)), so collections are not expanded.
        return new Dictionary<string, IReadOnlyList<string>>(0);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/>, <paramref name="inNode"/>, or <paramref name="inExpansions"/> is <see langword="null"/>.</exception>
    protected override void RenderInPredicate(StringBuilder sql, InPredicateNode inNode, Dictionary<string, IReadOnlyList<string>> inExpansions)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(inNode);
        ArgumentNullException.ThrowIfNull(inExpansions);

        RejectNullCharacters(inNode.ColumnName, nameof(inNode));
        if (inNode.Negated)
        {
            sql.Append("NOT (")
               .Append(QuoteIdentifier(inNode.ColumnName))
               .Append(" = ANY(@")
               .Append(inNode.ParameterName)
               .Append("))");
        }
        else
        {
            sql.Append(QuoteIdentifier(inNode.ColumnName))
               .Append(" = ANY(@")
               .Append(inNode.ParameterName)
               .Append(')');
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> or <paramref name="fullText"/> is <see langword="null"/>.</exception>
    protected override void RenderFullTextPredicate(StringBuilder sql, FullTextPredicateNode fullText)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(fullText);

        RejectNullCharacters(fullText.ColumnName, nameof(fullText));
        FullTextPredicateNode.ValidateLanguageIdentifier(fullText.Language);

        sql.Append("to_tsvector('")
           .Append(fullText.Language)
           .Append("', ")
           .Append(QuoteIdentifier(fullText.ColumnName))
           .Append(") @@ plainto_tsquery('")
           .Append(fullText.Language)
           .Append("', @")
           .Append(fullText.ParameterName)
           .Append(')');
    }

    /// <inheritdoc/>
    protected override string RenderOperator(SqlBinaryOperator op, string paramName) => op switch
    {
        SqlBinaryOperator.Equal => $" = @{paramName}",
        SqlBinaryOperator.NotEqual => $" <> @{paramName}",
        SqlBinaryOperator.GreaterThan => $" > @{paramName}",
        SqlBinaryOperator.GreaterThanOrEqual => $" >= @{paramName}",
        SqlBinaryOperator.LessThan => $" < @{paramName}",
        SqlBinaryOperator.LessThanOrEqual => $" <= @{paramName}",
        SqlBinaryOperator.Like => _useCaseInsensitiveLike
            ? $" ILIKE @{paramName}"
            : $" LIKE @{paramName}",
        SqlBinaryOperator.LikeStartsWith => _useCaseInsensitiveLike
            ? $" ILIKE @{paramName}"
            : $" LIKE @{paramName}",
        SqlBinaryOperator.LikeEndsWith => _useCaseInsensitiveLike
            ? $" ILIKE @{paramName}"
            : $" LIKE @{paramName}",
        SqlBinaryOperator.NotLike => _useCaseInsensitiveLike
            ? $" NOT ILIKE @{paramName}"
            : $" NOT LIKE @{paramName}",
        SqlBinaryOperator.IsNull => " IS NULL",
        SqlBinaryOperator.IsNotNull => " IS NOT NULL",
        _ => throw new NotSupportedException($"Operator '{op}' is not supported by PostgreSQL dialect.")
    };
}
