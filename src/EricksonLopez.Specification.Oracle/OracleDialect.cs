// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Text;
using EricksonLopez.Specification.Sql;

namespace EricksonLopez.Specification.Oracle;

/// <summary>
/// Renders <see cref="QueryModel"/> instances as Oracle Database-compatible SQL.
/// </summary>
/// <remarks>
/// <para>Key Oracle-specific behaviors:</para>
/// <list type="bullet">
/// <item>Identifiers quoted with double quotes: <c>"table_name"</c> (or uppercased via <see cref="Uppercase"/>)</item>
/// <item>Parameters use colon prefix: <c>:paramName</c></item>
/// <item>Table aliases in FROM clause do not use <c>AS</c> keyword (Oracle syntax: <c>FROM "table" "alias"</c>)</item>
/// <item>Pagination uses standard Oracle 12c+ <c>OFFSET ... ROWS FETCH NEXT ... ROWS ONLY</c></item>
/// <item>IN predicate expands collections into named parameters and automatically chunks lists exceeding 1,000 items (<c>ORA-01795</c>)</item>
/// <item>Full-text search uses Oracle Text syntax: <c>CONTAINS("col", :param) &gt; 0</c></item>
/// </list>
/// </remarks>
public sealed class OracleDialect : SqlDialectBase
{
    private const int MaxOracleInListSize = 1000;

    /// <summary>Gets the shared singleton instance with default configuration.</summary>
    public static readonly OracleDialect Default = new();

    /// <summary>Gets a shared singleton instance that normalizes quoted identifiers to uppercase for standard Oracle catalogs.</summary>
    public static readonly OracleDialect Uppercase = new(uppercaseIdentifiers: true);

    private readonly bool _uppercaseIdentifiers;
    private readonly bool _coerceBooleanToNumber;

    /// <summary>
    /// Initializes a new instance of the <see cref="OracleDialect"/> class.
    /// </summary>
    /// <param name="uppercaseIdentifiers">
    /// When <see langword="true"/>, identifiers are uppercased before double-quoting to match standard unquoted Oracle catalog objects.
    /// </param>
    /// <param name="coerceBooleanToNumber">
    /// When <see langword="true"/>, boolean parameters are converted to <c>1</c>/<c>0</c> for Oracle versions prior to 23ai (<c>NUMBER(1)</c> columns).
    /// </param>
    public OracleDialect(bool uppercaseIdentifiers = false, bool coerceBooleanToNumber = false)
    {
        _uppercaseIdentifiers = uppercaseIdentifiers;
        _coerceBooleanToNumber = coerceBooleanToNumber;
    }

    /// <inheritdoc/>
    public override string DialectName => "Oracle";

    /// <inheritdoc/>
    public override string ParameterPrefix => ":";

    /// <inheritdoc/>
    protected override object? NormalizeParameterValue(object? value)
    {
        if (_coerceBooleanToNumber && value is bool b)
        {
            return b ? 1 : 0;
        }

        return value;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><paramref name="identifier"/> is <see langword="null"/>, whitespace, or contains NUL characters.</exception>
    public override string QuoteIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        RejectNullCharacters(identifier, nameof(identifier));
        var normalized = _uppercaseIdentifiers ? identifier.ToUpperInvariant() : identifier;
        return $"\"{normalized.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> or <paramref name="model"/> is <see langword="null"/>.</exception>
    protected override void RenderFromClause(StringBuilder sql, QueryModel model)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(model);

        // Oracle does not allow AS in table aliases
        sql.Append(" FROM ").Append(QuoteTableIdentifier(model));
        if (model.TableAlias is not null)
        {
            RejectNullCharacters(model.TableAlias, nameof(model));
            sql.Append(' ').Append(QuoteIdentifier(model.TableAlias));
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/>, <paramref name="inNode"/>, or <paramref name="inExpansions"/> is <see langword="null"/>.</exception>
    protected override void RenderInPredicate(StringBuilder sql, InPredicateNode inNode, Dictionary<string, IReadOnlyList<string>> inExpansions)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(inNode);
        ArgumentNullException.ThrowIfNull(inExpansions);

        RejectNullCharacters(inNode.ColumnName, nameof(inNode));
        if (!inExpansions.TryGetValue(inNode.ParameterName, out var names) || names.Count <= MaxOracleInListSize)
        {
            base.RenderInPredicate(sql, inNode, inExpansions);
            return;
        }

        var quotedCol = QuoteIdentifier(inNode.ColumnName);
        var inKeyword = inNode.Negated ? " NOT IN (" : " IN (";
        var joiner = inNode.Negated ? " AND " : " OR ";

        sql.Append('(');
        for (int offset = 0; offset < names.Count; offset += MaxOracleInListSize)
        {
            if (offset > 0)
            {
                sql.Append(joiner);
            }

            sql.Append(quotedCol).Append(inKeyword);
            int end = Math.Min(offset + MaxOracleInListSize, names.Count);
            for (int i = offset; i < end; i++)
            {
                if (i > offset)
                {
                    sql.Append(", ");
                }

                sql.Append(ParameterPrefix).Append(names[i]);
            }

            sql.Append(')');
        }

        sql.Append(')');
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
                sql.Append(model.IsDistinct ? " ORDER BY 1" : " ORDER BY (SELECT NULL FROM DUAL)");
            }

            sql.Append(" OFFSET :_skip ROWS");
            parameters["_skip"] = model.Skip.Value;

            if (model.Take.HasValue)
            {
                sql.Append(" FETCH NEXT :_take ROWS ONLY");
                parameters["_take"] = model.Take.Value;
            }
        }
        else if (model.Take.HasValue)
        {
            sql.Append(" FETCH NEXT :_take ROWS ONLY");
            parameters["_take"] = model.Take.Value;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> or <paramref name="fullText"/> is <see langword="null"/>.</exception>
    protected override void RenderFullTextPredicate(StringBuilder sql, FullTextPredicateNode fullText)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(fullText);

        RejectNullCharacters(fullText.ColumnName, nameof(fullText));
        sql.Append("CONTAINS(").Append(QuoteIdentifier(fullText.ColumnName)).Append(", :").Append(fullText.ParameterName).Append(") > 0");
    }
}
