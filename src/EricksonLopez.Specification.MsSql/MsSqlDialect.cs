// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Text;
using EricksonLopez.Specification.Sql;

namespace EricksonLopez.Specification.MsSql;

/// <summary>
/// Renders <see cref="QueryModel"/> instances as SQL Server (T-SQL)-compatible SQL.
/// </summary>
/// <remarks>
/// <para>Key SQL Server-specific behaviors:</para>
/// <list type="bullet">
/// <item>Identifiers quoted with square brackets: <c>[table_name]</c></item>
/// <item>Parameters use named format: <c>@paramName</c></item>
/// <item>Pagination uses OFFSET ... ROWS FETCH NEXT ... ROWS ONLY (SQL Server 2012+)</item>
/// <item>TOP N used when only Take is specified without Skip</item>
/// <item>IN predicate expands collections into individual named parameters</item>
/// </list>
/// </remarks>
public sealed class MsSqlDialect : SqlDialectBase
{
    /// <summary>Gets the shared singleton instance with default configuration.</summary>
    public static readonly MsSqlDialect Default = new();

    /// <inheritdoc/>
    public override string DialectName => "SQL Server";

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><paramref name="identifier"/> is <see langword="null"/>, whitespace, or contains NUL characters.</exception>
    public override string QuoteIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        RejectNullCharacters(identifier, nameof(identifier));
        return $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]";
    }

    /// <inheritdoc/>
    protected override void NormalizeModelParameters(QueryModel model, Dictionary<string, object?> parameters)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(parameters);

        if (model.Filters.IsEmpty || parameters.Count == 0)
        {
            return;
        }

        foreach (var filter in model.Filters)
        {
            NormalizeFullTextParametersInTree(filter, parameters);
        }
    }

    private static void NormalizeFullTextParametersInTree(SqlPredicateNode node, Dictionary<string, object?> parameters)
    {
        switch (node)
        {
            case FullTextPredicateNode ft:
                if (parameters.TryGetValue(ft.ParameterName, out var raw) &&
                    raw is string phrase &&
                    ContainsWhitespace(phrase) &&
                    !(phrase.Length >= 2 && phrase[0] == '"' && phrase[^1] == '"'))
                {
                    parameters[ft.ParameterName] = $"\"{phrase.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
                }

                break;

            case AndPredicateNode and:
                NormalizeFullTextParametersInTree(and.Left, parameters);
                NormalizeFullTextParametersInTree(and.Right, parameters);
                break;

            case OrPredicateNode or:
                NormalizeFullTextParametersInTree(or.Left, parameters);
                NormalizeFullTextParametersInTree(or.Right, parameters);
                break;

            case NotPredicateNode not:
                NormalizeFullTextParametersInTree(not.Inner, parameters);
                break;
        }
    }

    private static bool ContainsWhitespace(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            if (char.IsWhiteSpace(value[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/>, <paramref name="model"/>, or <paramref name="parameters"/> is <see langword="null"/>.</exception>
    protected override void RenderSelectClause(StringBuilder sql, QueryModel model, Dictionary<string, object?> parameters)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(parameters);

        if (model.QueryType == SqlQueryType.Count)
        {
            sql.Append("SELECT COUNT(*)");
        }
        else if (model.QueryType == SqlQueryType.Exists)
        {
            sql.Append(model.Take.HasValue && !model.Skip.HasValue ? "SELECT TOP (@_take) 1" : "SELECT 1");
        }
        else
        {
            sql.Append("SELECT ");
            if (model.IsDistinct)
            {
                sql.Append("DISTINCT ");
            }

            // TOP N: only when Take is specified WITHOUT Skip (with Skip we use OFFSET/FETCH)
            if (model.Take.HasValue && !model.Skip.HasValue)
            {
                sql.Append("TOP (@_take) ");
            }

            RenderProjectionColumns(sql, model);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/>, <paramref name="model"/>, or <paramref name="parameters"/> is <see langword="null"/>.</exception>
    protected override void RenderPagination(StringBuilder sql, QueryModel model, Dictionary<string, object?> parameters)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(parameters);

        if (model.Skip.HasValue)
        {
            if (model.Orders.IsEmpty)
            {
                // Avoid T-SQL Msg 145 when SELECT DISTINCT is combined with OFFSET without explicit ORDER BY
                sql.Append(model.IsDistinct ? " ORDER BY 1" : " ORDER BY (SELECT NULL)");
            }

            sql.Append(" OFFSET @_skip ROWS");
            if (model.Take.HasValue)
            {
                sql.Append(" FETCH NEXT @_take ROWS ONLY");
            }
        }

        if (model.Take.HasValue)
        {
            parameters["_take"] = model.Take.Value;
        }

        if (model.Skip.HasValue)
        {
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
        sql.Append("CONTAINS(").Append(QuoteIdentifier(fullText.ColumnName)).Append(", @").Append(fullText.ParameterName).Append(')');
    }
}
