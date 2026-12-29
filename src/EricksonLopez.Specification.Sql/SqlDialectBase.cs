// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;

namespace EricksonLopez.Specification.Sql;

/// <summary>
/// Provides a base implementation of <see cref="ISqlDialect"/> containing standard AST traversal,
/// parameter management, predicate rendering, and extensible SQL clause composition.
/// </summary>
public abstract class SqlDialectBase : ISqlDialect
{
    private static readonly string[] TagLineSeparators = ["\r\n", "\r", "\n"];

    /// <inheritdoc/>
    public abstract string DialectName { get; }

    /// <inheritdoc/>
    public virtual string ParameterPrefix => "@";

    /// <summary>
    /// Gets the SQL <c>ESCAPE</c> clause appended to <c>LIKE</c> predicates when wildcard characters are backslash-escaped.
    /// </summary>
    protected virtual string LikeEscapeClause => " ESCAPE '\\'";

    /// <inheritdoc/>
    public abstract string QuoteIdentifier(string identifier);

    /// <summary>
    /// Validates that a string does not contain embedded NUL (<c>\0</c>) characters.
    /// </summary>
    /// <param name="value">The identifier or tag string to validate.</param>
    /// <param name="paramName">The parameter name for exception diagnostics.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> contains a NUL (<c>\0</c>) character.</exception>
    protected static void RejectNullCharacters(string value, string paramName)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("Null characters are not permitted in SQL identifiers or query tags.", paramName);
        }
    }

    /// <summary>
    /// Quotes a table name, handling explicit <see cref="QueryModel.SchemaName"/> or dot-qualified <c>schema.table</c> names safely.
    /// </summary>
    /// <param name="model">The query model providing <see cref="QueryModel.TableName"/> and optional <see cref="QueryModel.SchemaName"/>.</param>
    /// <returns>The dialect-quoted table reference.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><see cref="QueryModel.TableName"/> or <see cref="QueryModel.SchemaName"/> is invalid or contains NUL characters.</exception>
    protected virtual string QuoteTableIdentifier(QueryModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        RejectNullCharacters(model.TableName, nameof(model));

        if (!string.IsNullOrWhiteSpace(model.SchemaName))
        {
            RejectNullCharacters(model.SchemaName, nameof(model));
            return $"{QuoteIdentifier(model.SchemaName)}.{QuoteIdentifier(model.TableName)}";
        }

        if (model.TableName.Contains('.', StringComparison.Ordinal))
        {
            var parts = model.TableName.Split('.');
            var sb = new StringBuilder(model.TableName.Length + (parts.Length * 3));
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(parts[i]))
                {
                    throw new ArgumentException($"Invalid schema-qualified table name '{model.TableName}'.", nameof(model));
                }

                if (i > 0)
                {
                    sb.Append('.');
                }

                sb.Append(QuoteIdentifier(parts[i]));
            }

            return sb.ToString();
        }

        return QuoteIdentifier(model.TableName);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="model"/> contains an invalid or NUL-containing identifier or query tag.</exception>
    /// <exception cref="NotSupportedException"><paramref name="model"/> contains an unsupported predicate node or operator.</exception>
    public virtual SqlQuery Render(QueryModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var sql = new StringBuilder(256);
        if (!string.IsNullOrWhiteSpace(model.Tag))
        {
            RejectNullCharacters(model.Tag, nameof(model));
            var lines = model.Tag.Split(TagLineSeparators, StringSplitOptions.None);
            foreach (var line in lines)
            {
                sql.Append("-- ").Append(line).Append('\n');
            }
        }

        var parameters = new Dictionary<string, object?>(model.Parameters.Length + 2, StringComparer.Ordinal);
        var inExpansions = BuildInExpansions(model, parameters);

        foreach (var p in model.Parameters)
        {
            if (!inExpansions.ContainsKey(p.Name))
            {
                parameters[p.Name] = NormalizeParameterValue(p.Value);
            }
        }

        NormalizeModelParameters(model, parameters);

        if (model.QueryType == SqlQueryType.Count && model.IsDistinct)
        {
            sql.Append("SELECT COUNT(*) FROM (SELECT DISTINCT ");
            RenderProjectionColumns(sql, model);
            RenderFromClause(sql, model);
            RenderWhereClause(sql, model, inExpansions);
            sql.Append(") ").Append(QuoteIdentifier("_distinct_count"));
        }
        else
        {
            RenderSelectClause(sql, model, parameters);
            RenderFromClause(sql, model);
            RenderWhereClause(sql, model, inExpansions);
            RenderOrderByClause(sql, model);
            RenderPagination(sql, model, parameters);
        }

        return new SqlQuery
        {
            Sql = sql.ToString(),
            Parameters = parameters
        };
    }

    /// <summary>
    /// Allows dialects to normalize scalar or array parameter values prior to binding.
    /// </summary>
    /// <param name="value">The raw parameter value extracted from the query model.</param>
    /// <returns>The normalized parameter value suitable for the target database provider.</returns>
    protected virtual object? NormalizeParameterValue(object? value) => value;

    /// <summary>
    /// Allows dialects to normalize bound parameter entries with full <see cref="QueryModel"/> AST context.
    /// </summary>
    /// <param name="model">The query model being rendered.</param>
    /// <param name="parameters">The mutable dictionary of parameter values to normalize in place.</param>
    protected virtual void NormalizeModelParameters(QueryModel model, Dictionary<string, object?> parameters)
    {
    }

    /// <summary>
    /// Builds expanded parameter mapping for collection-based parameters used in IN clauses.
    /// </summary>
    /// <param name="model">The query model containing collection parameters.</param>
    /// <param name="parameters">The parameter dictionary populated with expanded scalar entries.</param>
    /// <returns>A mapping from original collection parameter names to their expanded parameter names.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> or <paramref name="parameters"/> is <see langword="null"/>.</exception>
    protected virtual Dictionary<string, IReadOnlyList<string>> BuildInExpansions(
        QueryModel model, Dictionary<string, object?> parameters)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(parameters);

        var expansions = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var p in model.Parameters)
        {
            if (p.Value is IEnumerable enumerable and not string and not byte[])
            {
                var names = new List<string>();
                var idx = 0;
                foreach (var item in enumerable)
                {
                    var expandedName = $"{p.Name}_{idx++}";
                    names.Add(expandedName);
                    parameters[expandedName] = NormalizeParameterValue(item);
                }

                expansions[p.Name] = names;
            }
        }

        return expansions;
    }

    /// <summary>
    /// Renders the SELECT projection clause.
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="model">The query model describing query type, distinctness, and projections.</param>
    /// <param name="parameters">The bound parameter dictionary.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/>, <paramref name="model"/>, or <paramref name="parameters"/> is <see langword="null"/>.</exception>
    protected virtual void RenderSelectClause(StringBuilder sql, QueryModel model, Dictionary<string, object?> parameters)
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
            sql.Append("SELECT 1");
        }
        else
        {
            sql.Append("SELECT ");
            if (model.IsDistinct)
            {
                sql.Append("DISTINCT ");
            }

            RenderProjectionColumns(sql, model);
        }
    }

    /// <summary>
    /// Renders the projection column list or <c>*</c>.
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="model">The query model supplying <see cref="QueryModel.Projections"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> or <paramref name="model"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A projection column name contains NUL characters.</exception>
    protected void RenderProjectionColumns(StringBuilder sql, QueryModel model)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(model);

        if (model.Projections.IsEmpty)
        {
            sql.Append('*');
        }
        else
        {
            for (var i = 0; i < model.Projections.Length; i++)
            {
                if (i > 0)
                {
                    sql.Append(", ");
                }

                RejectNullCharacters(model.Projections[i], nameof(model));
                sql.Append(QuoteIdentifier(model.Projections[i]));
            }
        }
    }

    /// <summary>
    /// Renders the FROM table and optional alias clause.
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="model">The query model supplying table name, schema, and optional alias.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> or <paramref name="model"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The table name, schema, or alias contains NUL characters or is invalid.</exception>
    protected virtual void RenderFromClause(StringBuilder sql, QueryModel model)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(model);

        sql.Append(" FROM ").Append(QuoteTableIdentifier(model));
        if (model.TableAlias is not null)
        {
            RejectNullCharacters(model.TableAlias, nameof(model));
            sql.Append(" AS ").Append(QuoteIdentifier(model.TableAlias));
        }
    }

    /// <summary>
    /// Renders the WHERE filter predicates clause.
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="model">The query model supplying <see cref="QueryModel.Filters"/>.</param>
    /// <param name="inExpansions">The expanded parameter names for collection-based <c>IN</c> predicates.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/>, <paramref name="model"/>, or <paramref name="inExpansions"/> is <see langword="null"/>.</exception>
    protected virtual void RenderWhereClause(StringBuilder sql, QueryModel model, Dictionary<string, IReadOnlyList<string>> inExpansions)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(inExpansions);

        if (!model.Filters.IsEmpty)
        {
            sql.Append(" WHERE ");
            RenderPredicate(sql, model.Filters[0], inExpansions);
            for (var i = 1; i < model.Filters.Length; i++)
            {
                sql.Append(" AND ");
                RenderPredicate(sql, model.Filters[i], inExpansions);
            }
        }
    }

    /// <summary>
    /// Renders the ORDER BY sort columns clause.
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="model">The query model supplying <see cref="QueryModel.Orders"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> or <paramref name="model"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An ordering column name contains NUL characters.</exception>
    protected virtual void RenderOrderByClause(StringBuilder sql, QueryModel model)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(model);

        if (!model.Orders.IsEmpty)
        {
            sql.Append(" ORDER BY ");
            for (var i = 0; i < model.Orders.Length; i++)
            {
                if (i > 0)
                {
                    sql.Append(", ");
                }

                RejectNullCharacters(model.Orders[i].ColumnName, nameof(model));
                sql.Append(QuoteIdentifier(model.Orders[i].ColumnName));
                sql.Append(model.Orders[i].Direction == OrderDirection.Ascending ? " ASC" : " DESC");
            }
        }
    }

    /// <summary>
    /// Renders the dialect-specific pagination clause (e.g., LIMIT / OFFSET / FETCH).
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="model">The query model supplying <see cref="QueryModel.Skip"/> and <see cref="QueryModel.Take"/>.</param>
    /// <param name="parameters">The parameter dictionary where pagination parameters are added.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/>, <paramref name="model"/>, or <paramref name="parameters"/> is <see langword="null"/>.</exception>
    protected virtual void RenderPagination(StringBuilder sql, QueryModel model, Dictionary<string, object?> parameters)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(parameters);

        if (model.Take.HasValue)
        {
            sql.Append(" LIMIT ").Append(ParameterPrefix).Append("_take");
            parameters["_take"] = model.Take.Value;
        }

        if (model.Skip.HasValue)
        {
            sql.Append(" OFFSET ").Append(ParameterPrefix).Append("_skip");
            parameters["_skip"] = model.Skip.Value;
        }
    }

    /// <summary>
    /// Renders a predicate AST node into SQL.
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="node">The predicate AST node to render.</param>
    /// <param name="inExpansions">The expanded parameter names for collection-based <c>IN</c> predicates.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/>, <paramref name="node"/>, or <paramref name="inExpansions"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="node"/> is an unrecognized predicate node type or uses an unsupported operator.</exception>
    protected virtual void RenderPredicate(StringBuilder sql, SqlPredicateNode node, Dictionary<string, IReadOnlyList<string>> inExpansions)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(inExpansions);

        switch (node)
        {
            case BinaryPredicateNode b:
                RenderBinaryPredicate(sql, b);
                break;

            case ColumnComparisonPredicateNode colCmp:
                RenderColumnComparisonPredicate(sql, colCmp);
                break;

            case BooleanConstantPredicateNode boolConst:
                sql.Append(boolConst.Value ? "1 = 1" : "1 = 0");
                break;

            case InPredicateNode inNode:
                RenderInPredicate(sql, inNode, inExpansions);
                break;

            case AndPredicateNode and:
                sql.Append('(');
                RenderPredicate(sql, and.Left, inExpansions);
                sql.Append(" AND ");
                RenderPredicate(sql, and.Right, inExpansions);
                sql.Append(')');
                break;

            case OrPredicateNode or:
                sql.Append('(');
                RenderPredicate(sql, or.Left, inExpansions);
                sql.Append(" OR ");
                RenderPredicate(sql, or.Right, inExpansions);
                sql.Append(')');
                break;

            case NotPredicateNode not:
                sql.Append("NOT (");
                RenderPredicate(sql, not.Inner, inExpansions);
                sql.Append(')');
                break;

            case BetweenPredicateNode between:
                RenderBetweenPredicate(sql, between);
                break;

            case FullTextPredicateNode ft:
                RenderFullTextPredicate(sql, ft);
                break;

            case RangePredicateNode range:
                RenderRangePredicate(sql, range);
                break;

            default:
                throw new NotSupportedException($"Unknown predicate node type: {node.GetType().Name}");
        }
    }

    /// <summary>
    /// Renders a binary predicate node (e.g. col = @val).
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="binary">The binary predicate node to render.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> or <paramref name="binary"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><see cref="BinaryPredicateNode.ColumnName"/> contains NUL characters.</exception>
    protected virtual void RenderBinaryPredicate(StringBuilder sql, BinaryPredicateNode binary)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(binary);

        RejectNullCharacters(binary.ColumnName, nameof(binary));
        sql.Append(QuoteIdentifier(binary.ColumnName));
        sql.Append(RenderOperator(binary.Operator, binary.ParameterName));
        if (binary.EscapeWildcards && IsLikeOperator(binary.Operator))
        {
            sql.Append(LikeEscapeClause);
        }
    }

    private static bool IsLikeOperator(SqlBinaryOperator op) => op is
        SqlBinaryOperator.Like or
        SqlBinaryOperator.LikeStartsWith or
        SqlBinaryOperator.LikeEndsWith or
        SqlBinaryOperator.NotLike;

    /// <summary>
    /// Renders a column-to-column relational comparison predicate node.
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="comparison">The column comparison predicate node to render.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> or <paramref name="comparison"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Either column name in <paramref name="comparison"/> contains NUL characters.</exception>
    /// <exception cref="NotSupportedException"><see cref="ColumnComparisonPredicateNode.Operator"/> is not supported for column-to-column comparisons.</exception>
    protected virtual void RenderColumnComparisonPredicate(StringBuilder sql, ColumnComparisonPredicateNode comparison)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(comparison);

        RejectNullCharacters(comparison.LeftColumnName, nameof(comparison));
        RejectNullCharacters(comparison.RightColumnName, nameof(comparison));

        var opSql = comparison.Operator switch
        {
            SqlBinaryOperator.Equal => " = ",
            SqlBinaryOperator.NotEqual => " <> ",
            SqlBinaryOperator.GreaterThan => " > ",
            SqlBinaryOperator.GreaterThanOrEqual => " >= ",
            SqlBinaryOperator.LessThan => " < ",
            SqlBinaryOperator.LessThanOrEqual => " <= ",
            _ => throw new NotSupportedException($"Column-to-column operator '{comparison.Operator}' is not supported by {DialectName} dialect.")
        };

        sql.Append(QuoteIdentifier(comparison.LeftColumnName))
           .Append(opSql)
           .Append(QuoteIdentifier(comparison.RightColumnName));
    }

    /// <summary>
    /// Renders an IN / NOT IN predicate node.
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="inNode">The <c>IN</c> predicate node to render.</param>
    /// <param name="inExpansions">The expanded parameter names for collection parameters.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/>, <paramref name="inNode"/>, or <paramref name="inExpansions"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><see cref="InPredicateNode.ColumnName"/> contains NUL characters.</exception>
    protected virtual void RenderInPredicate(StringBuilder sql, InPredicateNode inNode, Dictionary<string, IReadOnlyList<string>> inExpansions)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(inNode);
        ArgumentNullException.ThrowIfNull(inExpansions);

        RejectNullCharacters(inNode.ColumnName, nameof(inNode));
        if (inExpansions.TryGetValue(inNode.ParameterName, out var names) && names.Count > 0)
        {
            sql.Append(QuoteIdentifier(inNode.ColumnName));
            sql.Append(inNode.Negated ? " NOT IN (" : " IN (");
            for (var i = 0; i < names.Count; i++)
            {
                if (i > 0)
                {
                    sql.Append(", ");
                }

                sql.Append(ParameterPrefix).Append(names[i]);
            }

            sql.Append(')');
        }
        else
        {
            sql.Append(inNode.Negated ? "1 = 1" : "1 = 0");
        }
    }

    /// <summary>
    /// Renders a BETWEEN predicate node.
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="between">The <c>BETWEEN</c> predicate node to render.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> or <paramref name="between"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><see cref="BetweenPredicateNode.ColumnName"/> contains NUL characters.</exception>
    protected virtual void RenderBetweenPredicate(StringBuilder sql, BetweenPredicateNode between)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(between);

        RejectNullCharacters(between.ColumnName, nameof(between));
        sql.Append(QuoteIdentifier(between.ColumnName));
        sql.Append(between.Negated ? " NOT BETWEEN " : " BETWEEN ");
        sql.Append(ParameterPrefix).Append(between.LowerParameterName);
        sql.Append(" AND ");
        sql.Append(ParameterPrefix).Append(between.UpperParameterName);
    }

    /// <summary>
    /// Renders a full-text search predicate node.
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="fullText">The full-text predicate node to render.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> or <paramref name="fullText"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><see cref="FullTextPredicateNode.ColumnName"/> contains NUL characters.</exception>
    protected virtual void RenderFullTextPredicate(StringBuilder sql, FullTextPredicateNode fullText)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(fullText);

        RejectNullCharacters(fullText.ColumnName, nameof(fullText));
        sql.Append(QuoteIdentifier(fullText.ColumnName))
           .Append(" LIKE '%' || REPLACE(REPLACE(REPLACE(")
           .Append(ParameterPrefix)
           .Append(fullText.ParameterName)
           .Append(", '\\', '\\\\'), '%', '\\%'), '_', '\\_') || '%' ESCAPE '\\'");
    }

    /// <summary>
    /// Renders a sargable B-Tree range predicate node honoring <see cref="RangePredicateNode.Inclusive"/>.
    /// </summary>
    /// <param name="sql">The SQL string builder to append to.</param>
    /// <param name="range">The range predicate node to render.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> or <paramref name="range"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><see cref="RangePredicateNode.ColumnName"/> contains NUL characters.</exception>
    protected virtual void RenderRangePredicate(StringBuilder sql, RangePredicateNode range)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(range);

        RejectNullCharacters(range.ColumnName, nameof(range));
        var lowerOp = range.Inclusive ? " >= " : " > ";
        var upperOp = range.Inclusive ? " <= " : " < ";

        sql.Append('(');
        sql.Append(QuoteIdentifier(range.ColumnName)).Append(lowerOp).Append(ParameterPrefix).Append(range.LowerParameterName);
        sql.Append(" AND ");
        sql.Append(QuoteIdentifier(range.ColumnName)).Append(upperOp).Append(ParameterPrefix).Append(range.UpperParameterName);
        sql.Append(')');
    }

    /// <summary>
    /// Renders a binary operator with its bound parameter name.
    /// </summary>
    /// <param name="op">The binary operator to render.</param>
    /// <param name="paramName">The parameter name without dialect prefix.</param>
    /// <returns>The rendered SQL operator fragment including the prefixed parameter placeholder when applicable.</returns>
    /// <exception cref="NotSupportedException"><paramref name="op"/> is not supported by this dialect.</exception>
    protected virtual string RenderOperator(SqlBinaryOperator op, string paramName) => op switch
    {
        SqlBinaryOperator.Equal => $" = {ParameterPrefix}{paramName}",
        SqlBinaryOperator.NotEqual => $" <> {ParameterPrefix}{paramName}",
        SqlBinaryOperator.GreaterThan => $" > {ParameterPrefix}{paramName}",
        SqlBinaryOperator.GreaterThanOrEqual => $" >= {ParameterPrefix}{paramName}",
        SqlBinaryOperator.LessThan => $" < {ParameterPrefix}{paramName}",
        SqlBinaryOperator.LessThanOrEqual => $" <= {ParameterPrefix}{paramName}",
        SqlBinaryOperator.Like => $" LIKE {ParameterPrefix}{paramName}",
        SqlBinaryOperator.LikeStartsWith => $" LIKE {ParameterPrefix}{paramName}",
        SqlBinaryOperator.LikeEndsWith => $" LIKE {ParameterPrefix}{paramName}",
        SqlBinaryOperator.NotLike => $" NOT LIKE {ParameterPrefix}{paramName}",
        SqlBinaryOperator.IsNull => " IS NULL",
        SqlBinaryOperator.IsNotNull => " IS NOT NULL",
        _ => throw new NotSupportedException($"Operator '{op}' is not supported by {DialectName} dialect.")
    };
}
