// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Text;
using EricksonLopez.Specification.Sql;

namespace EricksonLopez.Specification.Sqlite;

/// <summary>
/// Renders <see cref="QueryModel"/> instances as SQLite-compatible SQL.
/// </summary>
/// <remarks>
/// <para>
/// Key SQLite-specific behaviors:
/// </para>
/// <list type="bullet">
/// <item>Identifiers are quoted with double-quotes: <c>"table_name"</c></item>
/// <item>Parameters use the named format: <c>@paramName</c></item>
/// <item><c>LIMIT n OFFSET m</c> for pagination (<c>LIMIT -1 OFFSET m</c> when <c>Take</c> is omitted)</item>
/// <item><c>IN (@p_0, @p_1, ...)</c> for collection membership — parameters are expanded inline</item>
/// <item><c>LIKE</c> only — no ILIKE (SQLite LIKE is case-insensitive for ASCII by default)</item>
/// </list>
/// </remarks>
public sealed class SqliteDialect : SqlDialectBase
{
    /// <summary>Gets the shared singleton instance with default configuration.</summary>
    public static readonly SqliteDialect Default = new();

    /// <inheritdoc/>
    public override string DialectName => "SQLite";

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><paramref name="identifier"/> is <see langword="null"/>, whitespace, or contains NUL characters.</exception>
    public override string QuoteIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        RejectNullCharacters(identifier, nameof(identifier));
        return $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/>, <paramref name="model"/>, or <paramref name="parameters"/> is <see langword="null"/>.</exception>
    protected override void RenderPagination(StringBuilder sql, QueryModel model, Dictionary<string, object?> parameters)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(parameters);

        if (model.Take.HasValue)
        {
            sql.Append(" LIMIT @_take");
            parameters["_take"] = model.Take.Value;

            if (model.Skip.HasValue)
            {
                sql.Append(" OFFSET @_skip");
                parameters["_skip"] = model.Skip.Value;
            }
        }
        else if (model.Skip.HasValue)
        {
            // SQLite requires a LIMIT clause before OFFSET; LIMIT -1 returns all remaining rows
            sql.Append(" LIMIT -1 OFFSET @_skip");
            parameters["_skip"] = model.Skip.Value;
        }
    }
}
