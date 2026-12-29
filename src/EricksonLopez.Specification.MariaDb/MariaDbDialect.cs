// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Text;
using EricksonLopez.Specification.Sql;

namespace EricksonLopez.Specification.MariaDb;

/// <summary>
/// Renders <see cref="QueryModel"/> instances as MariaDB-compatible SQL.
/// </summary>
/// <remarks>
/// <para>
/// Key MariaDB-specific behaviors:
/// </para>
/// <list type="bullet">
/// <item>Identifiers are quoted with backticks: <c>`table_name`</c></item>
/// <item>Parameters use the named format: <c>@paramName</c></item>
/// <item><c>LIMIT n OFFSET m</c> for pagination (<c>LIMIT 18446744073709551615 OFFSET m</c> when <c>Take</c> is omitted)</item>
/// <item><c>IN (@p_0, @p_1, ...)</c> for collection membership — parameters are expanded inline</item>
/// <item><c>MATCH ... AGAINST(... IN NATURAL LANGUAGE MODE)</c> for full-text search</item>
/// </list>
/// </remarks>
public sealed class MariaDbDialect : SqlDialectBase
{
    /// <summary>Gets the shared singleton instance with default configuration.</summary>
    public static readonly MariaDbDialect Default = new();

    /// <inheritdoc/>
    public override string DialectName => "MariaDB";

    /// <inheritdoc/>
    protected override string LikeEscapeClause => " ESCAPE '\\\\'";

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><paramref name="identifier"/> is <see langword="null"/>, whitespace, or contains NUL characters.</exception>
    public override string QuoteIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        RejectNullCharacters(identifier, nameof(identifier));
        return $"`{identifier.Replace("`", "``", StringComparison.Ordinal)}`";
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/>, <paramref name="model"/>, or <paramref name="parameters"/> is <see langword="null"/>.</exception>
    protected override void RenderPagination(StringBuilder sql, QueryModel model, Dictionary<string, object?> parameters)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(parameters);

        if (model.Take.HasValue && model.Skip.HasValue)
        {
            sql.Append(" LIMIT @_take OFFSET @_skip");
            parameters["_take"] = model.Take.Value;
            parameters["_skip"] = model.Skip.Value;
        }
        else if (model.Take.HasValue)
        {
            sql.Append(" LIMIT @_take");
            parameters["_take"] = model.Take.Value;
        }
        else if (model.Skip.HasValue)
        {
            // MariaDB syntax for Skip without Take: LIMIT 18446744073709551615 OFFSET offset
            sql.Append(" LIMIT 18446744073709551615 OFFSET @_skip");
            parameters["_skip"] = model.Skip.Value;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> or <paramref name="fullText"/> is <see langword="null"/>.</exception>
    protected override void RenderFullTextPredicate(StringBuilder sql, FullTextPredicateNode fullText)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(fullText);

        RejectNullCharacters(fullText.ColumnName, nameof(fullText));
        sql.Append("MATCH(").Append(QuoteIdentifier(fullText.ColumnName))
           .Append(") AGAINST(@").Append(fullText.ParameterName).Append(" IN NATURAL LANGUAGE MODE)");
    }
}
