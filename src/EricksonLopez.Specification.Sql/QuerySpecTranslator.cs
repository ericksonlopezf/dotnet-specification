// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;

namespace EricksonLopez.Specification.Sql;

/// <summary>
/// Translates a <see cref="QuerySpec{T}"/> into a provider-agnostic, 100% parameterized <see cref="QueryModel"/>.
/// </summary>
/// <typeparam name="T">The entity type.</typeparam>
public sealed class QuerySpecTranslator<T>
{
    private readonly string _tableName;
    private readonly string? _schemaName;
    private readonly IColumnNameResolver _columnNameResolver;

    /// <summary>
    /// Initializes a new instance of the <see cref="QuerySpecTranslator{T}"/> class.
    /// </summary>
    /// <param name="tableName">The SQL table name for type <typeparamref name="T"/>.</param>
    /// <param name="columnNameResolver">The resolver for mapping property names to column names.</param>
    /// <param name="schemaName">An optional database schema name (e.g., <c>dbo</c> or <c>sales</c>).</param>
    /// <exception cref="ArgumentException"><paramref name="tableName"/> is <see langword="null"/>, whitespace, or contains null characters, or <paramref name="schemaName"/> is non-null and whitespace or contains null characters.</exception>
    public QuerySpecTranslator(string tableName, IColumnNameResolver? columnNameResolver = null, string? schemaName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        if (tableName.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("Table name cannot contain null characters.", nameof(tableName));
        }

        if (schemaName is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
            if (schemaName.Contains('\0', StringComparison.Ordinal))
            {
                throw new ArgumentException("Schema name cannot contain null characters.", nameof(schemaName));
            }
        }

        _tableName = tableName;
        _schemaName = schemaName;
        _columnNameResolver = columnNameResolver ?? SnakeCaseColumnNameResolver.Default;
    }

    /// <summary>
    /// Translates the specified <see cref="QuerySpec{T}"/> to a <see cref="QueryModel"/>.
    /// </summary>
    /// <param name="spec">The specification to translate.</param>
    /// <returns>A <see cref="QueryModel"/> representing the query.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="spec"/> defines a cursor with a <see langword="null"/> value or evaluates a <see langword="null"/> captured reference.</exception>
    /// <exception cref="NotSupportedException">An expression construct cannot be safely translated to parameterized SQL.</exception>
    public QueryModel Translate(QuerySpec<T> spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        using var activity = Diagnostics.SpecificationDiagnostics.ActivitySource.StartActivity("QuerySpecTranslator.Translate");
        bool recordDuration = Diagnostics.SpecificationDiagnostics.SqlTranslationDuration.Enabled;
        long startTicks = recordDuration ? Stopwatch.GetTimestamp() : 0;

        try
        {
            bool isPureCriteriaOnly = spec.SkipCount is null &&
                                      spec.TakeCount is null &&
                                      spec.OrderClauses.IsEmpty &&
                                      !spec.IsDistinct &&
                                      spec.Cursor is null;

            if (!spec.Criteria.IsDefaultOrEmpty &&
                QueryPlanCache.TryGetCriteriaPlan(spec.Criteria, _tableName, _columnNameResolver, out var cachedPlan))
            {
                var currentParameters = new List<SqlParameter>(cachedPlan.Parameters.Length + 1);
                var counter = 0;
                ExtractFilterParametersOnly(spec.Criteria, currentParameters, ref counter);

                if (isPureCriteriaOnly && cachedPlan.SchemaName == _schemaName)
                {
                    if (cachedPlan.Parameters.Length == 0 && currentParameters.Count == 0)
                    {
                        var zeroParamResult = cachedPlan.Tag == spec.Tag
                            ? cachedPlan
                            : cachedPlan with { Tag = spec.Tag };
                        RecordMetrics(recordDuration, startTicks);
                        return zeroParamResult;
                    }

                    var parametersMatch = cachedPlan.Parameters.Length == currentParameters.Count;
                    if (parametersMatch)
                    {
                        for (var i = 0; i < cachedPlan.Parameters.Length; i++)
                        {
                            if (!Equals(cachedPlan.Parameters[i].Value, currentParameters[i].Value) ||
                                !string.Equals(cachedPlan.Parameters[i].Name, currentParameters[i].Name, StringComparison.Ordinal))
                            {
                                parametersMatch = false;
                                break;
                            }
                        }
                    }

                    var tagsMatch = string.Equals(cachedPlan.Tag, spec.Tag, StringComparison.Ordinal);
                    var reparameterizedPlan = (parametersMatch && tagsMatch)
                        ? cachedPlan
                        : (parametersMatch
                            ? cachedPlan with { Tag = spec.Tag }
                            : (tagsMatch
                                ? cachedPlan with { Parameters = [.. currentParameters] }
                                : cachedPlan with { Parameters = [.. currentParameters], Tag = spec.Tag }));

                    RecordMetrics(recordDuration, startTicks);
                    return reparameterizedPlan;
                }

                // Bounded / ordered / cursor query reusing cached filter AST nodes!
                var hitFilters = cachedPlan.Filters;
                var hitOrders = TranslateOrdering(spec.OrderClauses);
                ApplyCursorClause(spec.Cursor, ref hitFilters, ref hitOrders, currentParameters, ref counter);

                var derivedPlan = cachedPlan with
                {
                    SchemaName = _schemaName,
                    Tag = spec.Tag,
                    Filters = hitFilters,
                    Orders = hitOrders,
                    Skip = spec.SkipCount,
                    Take = spec.TakeCount,
                    IsDistinct = spec.IsDistinct,
                    Parameters = [.. currentParameters]
                };

                RecordMetrics(recordDuration, startTicks);
                return derivedPlan;
            }

            var parameters = new List<SqlParameter>();
            var paramCounter = 0;

            var filters = TranslateFilters(spec.Criteria, parameters, ref paramCounter);

            if (!spec.Criteria.IsDefaultOrEmpty)
            {
                var baseCachePlan = new QueryModel
                {
                    SchemaName = _schemaName,
                    TableName = _tableName,
                    Tag = isPureCriteriaOnly ? spec.Tag : null,
                    Filters = filters,
                    Orders = [],
                    Skip = null,
                    Take = null,
                    IsDistinct = false,
                    Parameters = [.. parameters]
                };
                QueryPlanCache.SetCriteriaPlan(spec.Criteria, _tableName, _columnNameResolver, baseCachePlan);

                if (isPureCriteriaOnly)
                {
                    RecordMetrics(recordDuration, startTicks);
                    return baseCachePlan;
                }
            }

            var orders = TranslateOrdering(spec.OrderClauses);
            ApplyCursorClause(spec.Cursor, ref filters, ref orders, parameters, ref paramCounter);

            var plan = new QueryModel
            {
                SchemaName = _schemaName,
                TableName = _tableName,
                Tag = spec.Tag,
                Filters = filters,
                Orders = orders,
                Skip = spec.SkipCount,
                Take = spec.TakeCount,
                IsDistinct = spec.IsDistinct,
                Parameters = [.. parameters]
            };

            RecordMetrics(recordDuration, startTicks);
            return plan;
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
    }

    private static void RecordMetrics(bool recordDuration, long startTicks)
    {
        if (Diagnostics.SpecificationDiagnostics.SqlTranslations.Enabled)
        {
            Diagnostics.SpecificationDiagnostics.SqlTranslations.Add(1);
        }

        if (recordDuration)
        {
            var elapsedMs = Stopwatch.GetElapsedTime(startTicks).TotalMilliseconds;
            Diagnostics.SpecificationDiagnostics.SqlTranslationDuration.Record(elapsedMs);
        }
    }

    private void ApplyCursorClause(
        CursorClause<T>? cursor,
        ref ImmutableArray<SqlPredicateNode> filters,
        ref ImmutableArray<SqlOrderNode> orders,
        List<SqlParameter> parameters,
        ref int paramCounter)
    {
        if (cursor is null)
        {
            return;
        }

        if (cursor.Value is null)
        {
            throw new InvalidOperationException("Cursor value cannot be null for keyset pagination.");
        }

        var cursorColumn = ExtractColumnNameFromOrderSelector(cursor.KeySelector)
            ?? throw new NotSupportedException("Cannot determine column name from cursor key selector.");
        var cursorParamName = $"p{++paramCounter}";
        parameters.Add(new SqlParameter(cursorParamName, cursor.Value));
        var cursorOp = cursor.Direction == CursorDirection.After
            ? SqlBinaryOperator.GreaterThan
            : SqlBinaryOperator.LessThan;
        var cursorNode = new BinaryPredicateNode(cursorColumn, cursorOp, cursorParamName);
        filters = filters.Add(cursorNode);

        if (orders.IsEmpty)
        {
            var autoDirection = cursor.Direction == CursorDirection.Before
                ? OrderDirection.Descending
                : OrderDirection.Ascending;
            orders = [new SqlOrderNode(cursorColumn, autoDirection)];
        }
        else if (cursor.Direction == CursorDirection.Before &&
                 string.Equals(orders[0].ColumnName, cursorColumn, StringComparison.Ordinal) &&
                 orders[0].Direction == OrderDirection.Ascending)
        {
            orders = orders.SetItem(0, new SqlOrderNode(cursorColumn, OrderDirection.Descending));
        }
    }

    private void ExtractFilterParametersOnly(
        ImmutableArray<Expression<Func<T, bool>>> criteria,
        List<SqlParameter> parameters,
        ref int paramCounter)
    {
        for (int i = 0; i < criteria.Length; i++)
        {
            ExtractNodeParametersOnly(criteria[i].Body, criteria[i].Parameters[0], parameters, ref paramCounter);
        }
    }

    private void ExtractNodeParametersOnly(
        Expression node,
        ParameterExpression rootParam,
        List<SqlParameter> parameters,
        ref int paramCounter)
    {
        switch (node)
        {
            case ConstantExpression { Value: bool }:
                return;

            case BinaryExpression b when b.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse:
                ExtractNodeParametersOnly(b.Left, rootParam, parameters, ref paramCounter);
                ExtractNodeParametersOnly(b.Right, rootParam, parameters, ref paramCounter);
                return;

            case UnaryExpression { NodeType: ExpressionType.Not } u
                when u.Operand is MemberExpression bm && (bm.Type == typeof(bool) || bm.Type == typeof(bool?)):
                {
                    if (ExtractBooleanColumnName(bm, rootParam) is not null)
                    {
                        parameters.Add(new SqlParameter($"p{++paramCounter}", false));
                    }

                    return;
                }

            case UnaryExpression { NodeType: ExpressionType.Not } u:
                ExtractNodeParametersOnly(u.Operand, rootParam, parameters, ref paramCounter);
                return;

            case BinaryExpression b when IsComparisonOperator(b.NodeType):
                {
                    var colLeft = ExtractColumnName(b.Left, rootParam);
                    var colRight = ExtractColumnName(b.Right, rootParam);
                    if (colLeft is not null && colRight is not null)
                    {
                        return;
                    }

                    Expression? valueExpr = colLeft is not null ? b.Right : (colRight is not null ? b.Left : null);
                    if (valueExpr is null)
                    {
                        return;
                    }

                    var val = ExtractRequiredConstantValue(valueExpr, rootParam);
                    if (val is not null)
                    {
                        parameters.Add(new SqlParameter($"p{++paramCounter}", val));
                    }

                    return;
                }

            case MethodCallExpression mc when IsStringMethod(mc):
                {
                    var (pattern, _) = BuildLikePattern(mc, rootParam);
                    parameters.Add(new SqlParameter($"p{++paramCounter}", pattern));
                    return;
                }

            case MethodCallExpression mc when IsEnumerableContains(mc):
                {
                    var collectionExpr = mc.Object ?? mc.Arguments[0];
                    var collection = ExtractRequiredConstantValue(collectionExpr, rootParam)
                        ?? throw new NotSupportedException($"Contains() collection cannot be null. Expression: {mc}");
                    parameters.Add(new SqlParameter($"p{++paramCounter}", collection));
                    return;
                }

            case MethodCallExpression mc when mc.Method.Name is "Between" or "InRange" or "ContainedByRange":
                {
                    var (_, lowerExpr, upperExpr) = ExtractThreeMethodArgs(mc);
                    var lowerVal = ExtractRequiredConstantValue(lowerExpr!, rootParam);
                    var upperVal = ExtractRequiredConstantValue(upperExpr!, rootParam);
                    parameters.Add(new SqlParameter($"p{++paramCounter}", lowerVal));
                    parameters.Add(new SqlParameter($"p{++paramCounter}", upperVal));
                    return;
                }

            case MethodCallExpression mc when mc.Method.Name == "MatchesFullText":
                {
                    var (_, textExpr) = ExtractTwoMethodArgs(mc);
                    var textVal = ExtractRequiredConstantValue(textExpr!, rootParam);
                    parameters.Add(new SqlParameter($"p{++paramCounter}", textVal));
                    return;
                }

            case MemberExpression m when m.Type == typeof(bool):
                {
                    if (ExtractBooleanColumnName(m, rootParam) is not null)
                    {
                        parameters.Add(new SqlParameter($"p{++paramCounter}", true));
                    }

                    return;
                }
        }
    }

    private ImmutableArray<SqlPredicateNode> TranslateFilters(
        ImmutableArray<Expression<Func<T, bool>>> criteria,
        List<SqlParameter> parameters,
        ref int paramCounter)
    {
        if (criteria.IsDefaultOrEmpty)
        {
            return [];
        }

        var nodes = new SqlPredicateNode[criteria.Length];
        for (var i = 0; i < criteria.Length; i++)
        {
            nodes[i] = TranslateExpression(criteria[i].Body, criteria[i].Parameters[0], parameters, ref paramCounter);
        }

        return [.. nodes];
    }

    private SqlPredicateNode TranslateExpression(
        Expression node,
        ParameterExpression rootParam,
        List<SqlParameter> parameters,
        ref int paramCounter)
    {
        return node switch
        {
            ConstantExpression { Value: bool boolLiteral }
                => new BooleanConstantPredicateNode(boolLiteral),

            BinaryExpression b when b.NodeType == ExpressionType.AndAlso
                => new AndPredicateNode(
                    TranslateExpression(b.Left, rootParam, parameters, ref paramCounter),
                    TranslateExpression(b.Right, rootParam, parameters, ref paramCounter)),

            BinaryExpression b when b.NodeType == ExpressionType.OrElse
                => new OrPredicateNode(
                    TranslateExpression(b.Left, rootParam, parameters, ref paramCounter),
                    TranslateExpression(b.Right, rootParam, parameters, ref paramCounter)),

            UnaryExpression u when u.NodeType == ExpressionType.Not && u.Operand is MemberExpression bm && bm.Type == typeof(bool)
                => TranslateBoolMember(bm, isNegated: true, rootParam, parameters, ref paramCounter),

            UnaryExpression u when u.NodeType == ExpressionType.Not
                => new NotPredicateNode(TranslateExpression(u.Operand, rootParam, parameters, ref paramCounter)),

            BinaryExpression b when IsComparisonOperator(b.NodeType)
                => TranslateBinaryComparison(b, rootParam, parameters, ref paramCounter),

            MethodCallExpression mc when IsStringMethod(mc)
                => TranslateStringMethod(mc, rootParam, parameters, ref paramCounter),

            MethodCallExpression mc when IsEnumerableContains(mc)
                => TranslateContains(mc, rootParam, parameters, ref paramCounter),

            MethodCallExpression mc when mc.Method.Name == "Between"
                => TranslateBetween(mc, rootParam, parameters, ref paramCounter),

            MethodCallExpression mc when mc.Method.Name == "MatchesFullText"
                => TranslateFullText(mc, rootParam, parameters, ref paramCounter),

            MethodCallExpression mc when mc.Method.Name is "InRange" or "ContainedByRange"
                => TranslateRange(mc, rootParam, parameters, ref paramCounter),

            MemberExpression m when m.Type == typeof(bool)
                => TranslateBoolMember(m, isNegated: false, rootParam, parameters, ref paramCounter),

            _ => throw new NotSupportedException(
                $"Expression node '{node.NodeType}' ({node.GetType().Name}) is not supported in SQL translation. " +
                $"Expression: {node}")
        };
    }

    private SqlPredicateNode TranslateBinaryComparison(
        BinaryExpression b,
        ParameterExpression rootParam,
        List<SqlParameter> parameters,
        ref int paramCounter)
    {
        var columnOnLeft = ExtractColumnName(b.Left, rootParam);
        var columnOnRight = ExtractColumnName(b.Right, rootParam);
        var op = MapOperator(b.NodeType);

        if (columnOnLeft is not null && columnOnRight is not null)
        {
            return new ColumnComparisonPredicateNode(columnOnLeft, op, columnOnRight);
        }

        string columnName;
        object? value;

        if (columnOnLeft is not null)
        {
            columnName = columnOnLeft;
            value = ExtractRequiredConstantValue(b.Right, rootParam);
        }
        else if (columnOnRight is not null)
        {
            columnName = columnOnRight;
            value = ExtractRequiredConstantValue(b.Left, rootParam);
            op = op switch
            {
                SqlBinaryOperator.GreaterThan => SqlBinaryOperator.LessThan,
                SqlBinaryOperator.GreaterThanOrEqual => SqlBinaryOperator.LessThanOrEqual,
                SqlBinaryOperator.LessThan => SqlBinaryOperator.GreaterThan,
                SqlBinaryOperator.LessThanOrEqual => SqlBinaryOperator.GreaterThanOrEqual,
                _ => op
            };
        }
        else
        {
            throw new NotSupportedException($"Cannot determine column name from expression: {b}");
        }

        if (value is null)
        {
            return b.NodeType switch
            {
                ExpressionType.Equal => new BinaryPredicateNode(columnName, SqlBinaryOperator.IsNull, string.Empty),
                ExpressionType.NotEqual => new BinaryPredicateNode(columnName, SqlBinaryOperator.IsNotNull, string.Empty),
                _ => new BooleanConstantPredicateNode(false)
            };
        }

        var paramName = $"p{++paramCounter}";
        parameters.Add(new SqlParameter(paramName, value));
        return new BinaryPredicateNode(columnName, op, paramName);
    }

    private SqlPredicateNode TranslateBoolMember(
        MemberExpression m,
        bool isNegated,
        ParameterExpression rootParam,
        List<SqlParameter> parameters,
        ref int paramCounter)
    {
        var columnName = ExtractBooleanColumnName(m, rootParam);
        if (columnName is not null)
        {
            var paramName = $"p{++paramCounter}";
            parameters.Add(new SqlParameter(paramName, !isNegated));
            return new BinaryPredicateNode(columnName, SqlBinaryOperator.Equal, paramName);
        }

        if (!ContainsParameter(m, rootParam) &&
            TryExtractConstantValue(m, rootParam, out var val) &&
            val is bool capturedBool)
        {
            return new BooleanConstantPredicateNode(isNegated ? !capturedBool : capturedBool);
        }

        throw new NotSupportedException($"Boolean member access '{m}' is not a direct column on '{typeof(T).Name}' and cannot be translated to SQL.");
    }

    private string? ExtractBooleanColumnName(MemberExpression m, ParameterExpression rootParam)
        => ExtractColumnName(m, rootParam);

    private BinaryPredicateNode TranslateStringMethod(
        MethodCallExpression mc,
        ParameterExpression rootParam,
        List<SqlParameter> parameters,
        ref int paramCounter)
    {
        var columnName = ExtractColumnName(mc.Object!, rootParam)
            ?? throw new NotSupportedException($"String method '{mc.Method.Name}' on non-member not supported.");

        var op = mc.Method.Name switch
        {
            nameof(string.Contains) => SqlBinaryOperator.Like,
            nameof(string.StartsWith) => SqlBinaryOperator.LikeStartsWith,
            nameof(string.EndsWith) => SqlBinaryOperator.LikeEndsWith,
            _ => throw new NotSupportedException($"String method '{mc.Method.Name}' is not supported.")
        };

        var (pattern, escaped) = BuildLikePattern(mc, rootParam);
        var paramName = $"p{++paramCounter}";
        parameters.Add(new SqlParameter(paramName, pattern));

        return new BinaryPredicateNode(columnName, op, paramName) { EscapeWildcards = escaped };
    }

    private static (string Pattern, bool Escaped) BuildLikePattern(MethodCallExpression mc, ParameterExpression rootParam)
    {
        if (mc.Arguments.Count != 1)
        {
            throw new NotSupportedException(
                $"String method overload '{mc.Method}' with {mc.Arguments.Count} arguments is not supported in SQL translation. " +
                "Avoid StringComparison overloads in SQL predicates or use Spec.FullText.");
        }

        var rawArg = ExtractRequiredConstantValue(mc.Arguments[0], rootParam)
            ?? throw new NotSupportedException($"String method '{mc.Method.Name}' argument cannot be null. Expression: {mc}");

        string term = rawArg switch
        {
            string s => s,
            char ch => ch.ToString(),
            _ => throw new NotSupportedException($"Unsupported argument type '{rawArg.GetType().Name}' in string method '{mc.Method.Name}'.")
        };

        bool escaped = term.AsSpan().IndexOfAny('%', '_', '\\') >= 0;
        if (escaped)
        {
            term = EscapeLikeLiteral(term);
        }

        var pattern = mc.Method.Name switch
        {
            nameof(string.Contains) => $"%{term}%",
            nameof(string.StartsWith) => $"{term}%",
            nameof(string.EndsWith) => $"%{term}",
            _ => throw new NotSupportedException($"String method '{mc.Method.Name}' is not supported.")
        };

        return (pattern, escaped);
    }

    internal static string EscapeLikeLiteral(string value)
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

    private InPredicateNode TranslateContains(
        MethodCallExpression mc,
        ParameterExpression rootParam,
        List<SqlParameter> parameters,
        ref int paramCounter)
    {
        Expression? itemExpr;
        Expression? collectionExpr;

        if (mc.Object is not null)
        {
            collectionExpr = mc.Object;
            itemExpr = mc.Arguments[0];
        }
        else
        {
            if (mc.Arguments.Count == 3)
            {
                var comparerVal = ExtractRequiredConstantValue(mc.Arguments[2], rootParam);
                if (comparerVal is not null)
                {
                    throw new NotSupportedException($"Contains() with a custom IEqualityComparer is not supported in SQL translation. Expression: {mc}");
                }
            }

            collectionExpr = mc.Arguments[0];
            itemExpr = mc.Arguments[1];
        }

        if (UnwrapConvert(itemExpr) is not MemberExpression)
        {
            throw new NotSupportedException(
                $"Contains() translation requires a direct member access as the item argument. Expression: {mc}");
        }

        var columnName = ExtractColumnName(itemExpr, rootParam)
            ?? throw new NotSupportedException(
                $"Cannot determine column name from Contains() item argument: {itemExpr}");

        var collection = ExtractRequiredConstantValue(collectionExpr, rootParam)
            ?? throw new NotSupportedException($"Contains() collection cannot be null. Expression: {mc}");

        var paramName = $"p{++paramCounter}";
        parameters.Add(new SqlParameter(paramName, collection));
        return new InPredicateNode(columnName, paramName);
    }

    private static (Expression? Target, Expression? Arg1, Expression? Arg2) ExtractThreeMethodArgs(MethodCallExpression mc)
    {
        if (mc.Object is not null)
        {
            return (
                mc.Object,
                mc.Arguments.Count > 0 ? mc.Arguments[0] : null,
                mc.Arguments.Count > 1 ? mc.Arguments[1] : null);
        }

        return (
            mc.Arguments.Count > 0 ? mc.Arguments[0] : null,
            mc.Arguments.Count > 1 ? mc.Arguments[1] : null,
            mc.Arguments.Count > 2 ? mc.Arguments[2] : null);
    }

    private static (Expression? Target, Expression? Arg) ExtractTwoMethodArgs(MethodCallExpression mc)
    {
        if (mc.Object is not null)
        {
            return (
                mc.Object,
                mc.Arguments.Count > 0 ? mc.Arguments[0] : null);
        }

        return (
            mc.Arguments.Count > 0 ? mc.Arguments[0] : null,
            mc.Arguments.Count > 1 ? mc.Arguments[1] : null);
    }

    private BetweenPredicateNode TranslateBetween(
        MethodCallExpression mc,
        ParameterExpression rootParam,
        List<SqlParameter> parameters,
        ref int paramCounter)
    {
        var (targetExpr, lowerExpr, upperExpr) = ExtractThreeMethodArgs(mc);

        if (targetExpr is null || lowerExpr is null || upperExpr is null)
        {
            throw new NotSupportedException($"Between() call could not be parsed: {mc}");
        }

        var columnName = ExtractColumnName(targetExpr, rootParam)
            ?? throw new NotSupportedException($"Cannot determine column name from Between() target: {targetExpr}");

        var lowerVal = ExtractRequiredConstantValue(lowerExpr, rootParam)
            ?? throw new NotSupportedException($"Between() lower bound cannot be null: {mc}");
        var upperVal = ExtractRequiredConstantValue(upperExpr, rootParam)
            ?? throw new NotSupportedException($"Between() upper bound cannot be null: {mc}");

        var lowerParam = $"p{++paramCounter}";
        var upperParam = $"p{++paramCounter}";

        parameters.Add(new SqlParameter(lowerParam, lowerVal));
        parameters.Add(new SqlParameter(upperParam, upperVal));

        return new BetweenPredicateNode(columnName, lowerParam, upperParam);
    }

    private FullTextPredicateNode TranslateFullText(
        MethodCallExpression mc,
        ParameterExpression rootParam,
        List<SqlParameter> parameters,
        ref int paramCounter)
    {
        var (targetExpr, textExpr) = ExtractTwoMethodArgs(mc);

        if (targetExpr is null || textExpr is null)
        {
            throw new NotSupportedException($"MatchesFullText() call could not be parsed: {mc}");
        }

        var columnName = ExtractColumnName(targetExpr, rootParam)
            ?? throw new NotSupportedException($"Cannot determine column name from FullText target: {targetExpr}");

        var textVal = ExtractRequiredConstantValue(textExpr, rootParam)
            ?? throw new NotSupportedException($"FullText search phrase cannot be null: {mc}");
        var paramName = $"p{++paramCounter}";
        parameters.Add(new SqlParameter(paramName, textVal));

        return new FullTextPredicateNode(columnName, paramName);
    }

    private RangePredicateNode TranslateRange(
        MethodCallExpression mc,
        ParameterExpression rootParam,
        List<SqlParameter> parameters,
        ref int paramCounter)
    {
        var (targetExpr, lowerExpr, upperExpr) = ExtractThreeMethodArgs(mc);

        if (targetExpr is null || lowerExpr is null || upperExpr is null)
        {
            throw new NotSupportedException($"Range call could not be parsed: {mc}");
        }

        var columnName = ExtractColumnName(targetExpr, rootParam)
            ?? throw new NotSupportedException($"Cannot determine column name from Range target: {targetExpr}");

        var lowerVal = ExtractRequiredConstantValue(lowerExpr, rootParam)
            ?? throw new NotSupportedException($"Range lower bound cannot be null: {mc}");
        var upperVal = ExtractRequiredConstantValue(upperExpr, rootParam)
            ?? throw new NotSupportedException($"Range upper bound cannot be null: {mc}");

        var lowerParam = $"p{++paramCounter}";
        var upperParam = $"p{++paramCounter}";

        parameters.Add(new SqlParameter(lowerParam, lowerVal));
        parameters.Add(new SqlParameter(upperParam, upperVal));

        return new RangePredicateNode(columnName, lowerParam, upperParam);
    }

    private ImmutableArray<SqlOrderNode> TranslateOrdering(ImmutableArray<IOrderClause<T>> clauses)
    {
        if (clauses.IsDefaultOrEmpty)
        {
            return [];
        }

        var orders = new SqlOrderNode[clauses.Length];
        for (var i = 0; i < clauses.Length; i++)
        {
            var column = ExtractColumnNameFromOrderSelector(clauses[i].KeySelector)
                ?? throw new NotSupportedException("Cannot determine column name from order selector.");
            orders[i] = new SqlOrderNode(column, clauses[i].Direction);
        }

        return [.. orders];
    }

    private static Expression UnwrapConvert(Expression expr)
    {
        while (expr is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } u)
        {
            expr = u.Operand;
        }

        return expr;
    }

    private string? ExtractColumnName(Expression expr, ParameterExpression rootParam)
    {
        while (true)
        {
            if (expr is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } u)
            {
                expr = u.Operand;
                continue;
            }

            if (expr is MemberExpression { Member.Name: "Value", Expression: not null } nullableVal &&
                Nullable.GetUnderlyingType(nullableVal.Expression.Type) is not null)
            {
                expr = nullableVal.Expression;
                continue;
            }

            if (expr is MemberExpression { Member.Name: "HasValue", Expression: not null } nullableHasVal &&
                Nullable.GetUnderlyingType(nullableHasVal.Expression.Type) is not null)
            {
                return null;
            }

            break;
        }

        if (expr is MemberExpression member && ReferenceEquals(member.Expression, rootParam))
        {
            return _columnNameResolver.Resolve(member.Member.Name);
        }

        return null;
    }

    private string? ExtractColumnNameFromOrderSelector(LambdaExpression expr)
        => ExtractColumnName(expr.Body, expr.Parameters[0]);

    private static object? ExtractRequiredConstantValue(Expression expr, ParameterExpression rootParam)
    {
        if (!TryExtractConstantValue(expr, rootParam, out var value))
        {
            throw new NotSupportedException(
                $"Expression '{expr}' cannot be evaluated to a SQL parameter constant. " +
                "Computed entity expressions and untranslatable method calls are not supported.");
        }

        return value;
    }

    private static bool ContainsParameter(Expression? expr, ParameterExpression rootParam)
    {
        if (expr is null)
        {
            return false;
        }

        return expr switch
        {
            ParameterExpression p => ReferenceEquals(p, rootParam),
            MemberExpression m => ContainsParameter(m.Expression, rootParam),
            UnaryExpression u => ContainsParameter(u.Operand, rootParam),
            BinaryExpression b => ContainsParameter(b.Left, rootParam) || ContainsParameter(b.Right, rootParam),
            ConditionalExpression c => ContainsParameter(c.Test, rootParam) || ContainsParameter(c.IfTrue, rootParam) || ContainsParameter(c.IfFalse, rootParam),
            MethodCallExpression mc => ContainsParameter(mc.Object, rootParam) || AnyContainsParameter(mc.Arguments, rootParam),
            NewExpression ne => AnyContainsParameter(ne.Arguments, rootParam),
            NewArrayExpression na => AnyContainsParameter(na.Expressions, rootParam),
            InvocationExpression inv => ContainsParameter(inv.Expression, rootParam) || AnyContainsParameter(inv.Arguments, rootParam),
            LambdaExpression l => ContainsParameter(l.Body, rootParam),
            _ => false
        };
    }

    private static bool AnyContainsParameter(System.Collections.ObjectModel.ReadOnlyCollection<Expression> args, ParameterExpression rootParam)
    {
        for (int i = 0; i < args.Count; i++)
        {
            if (ContainsParameter(args[i], rootParam))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryExtractConstantValue(Expression? expr, ParameterExpression rootParam, out object? value)
    {
        value = null;
        if (expr is null || ContainsParameter(expr, rootParam))
        {
            return false;
        }

        switch (expr)
        {
            case ConstantExpression c:
                value = c.Value;
                return true;

            case DefaultExpression d:
                value = d.Type.IsValueType && Nullable.GetUnderlyingType(d.Type) is null
                    ? CreateDefaultStruct(d.Type)
                    : null;
                return true;

            case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } u:
                {
                    if (!TryExtractConstantValue(u.Operand, rootParam, out var inner))
                    {
                        return false;
                    }

                    if (u.Method is not null)
                    {
                        value = InvokeUnwrapped(() => u.Method.Invoke(null, [inner]));
                        return true;
                    }

                    if (inner is null)
                    {
                        value = null;
                        return true;
                    }

                    var underlying = Nullable.GetUnderlyingType(u.Type) ?? u.Type;
                    if (underlying.IsInstanceOfType(inner))
                    {
                        value = inner;
                        return true;
                    }

                    value = underlying.IsEnum
                        ? Enum.ToObject(underlying, inner)
                        : Convert.ChangeType(inner, underlying, CultureInfo.InvariantCulture);
                    return true;
                }

            case UnaryExpression { NodeType: ExpressionType.Negate or ExpressionType.NegateChecked or ExpressionType.Not or ExpressionType.UnaryPlus } u:
                {
                    if (!TryExtractConstantValue(u.Operand, rootParam, out var inner))
                    {
                        return false;
                    }

                    if (u.Method is not null)
                    {
                        value = InvokeUnwrapped(() => u.Method.Invoke(null, [inner]));
                        return true;
                    }

                    if (inner is null)
                    {
                        value = null;
                        return true;
                    }

                    value = u.NodeType switch
                    {
                        ExpressionType.UnaryPlus => inner,
                        ExpressionType.Not when inner is bool bVal => !bVal,
                        ExpressionType.Negate or ExpressionType.NegateChecked => NegateNumber(inner, u.NodeType == ExpressionType.NegateChecked),
                        _ => throw new NotSupportedException($"Unsupported unary constant expression '{u}'.")
                    };
                    return true;
                }

            case MemberExpression m:
                {
                    object? obj = null;
                    if (m.Expression is not null)
                    {
                        if (!TryExtractConstantValue(m.Expression, rootParam, out obj))
                        {
                            return false;
                        }

                        if (obj is null)
                        {
                            if (Nullable.GetUnderlyingType(m.Expression.Type) is not null)
                            {
                                if (m.Member.Name == "HasValue")
                                {
                                    value = false;
                                    return true;
                                }

                                if (m.Member.Name == "Value")
                                {
                                    throw new InvalidOperationException("Nullable captured value is null.");
                                }
                            }

                            throw new InvalidOperationException($"Null reference encountered while extracting constant value from '{m}'.");
                        }

                        if (Nullable.GetUnderlyingType(m.Expression.Type) is not null)
                        {
                            if (m.Member.Name == "HasValue")
                            {
                                value = true;
                                return true;
                            }

                            if (m.Member.Name == "Value")
                            {
                                value = obj;
                                return true;
                            }
                        }
                    }

                    if (m.Member is FieldInfo fi)
                    {
                        value = InvokeUnwrapped(() => fi.GetValue(fi.IsStatic ? null : obj));
                        return true;
                    }

                    if (m.Member is PropertyInfo { GetMethod: not null } pi)
                    {
                        value = InvokeUnwrapped(() => pi.GetValue(pi.GetMethod.IsStatic ? null : obj));
                        return true;
                    }

                    return false;
                }

            // C# 14 / .NET 10 implicit T[] -> ReadOnlySpan<T> or Span<T> conversion inside Contains()
            case MethodCallExpression { Method: { Name: "op_Implicit", DeclaringType: { IsGenericType: true } dt } } spanConv
                when (dt.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>) ||
                      dt.GetGenericTypeDefinition() == typeof(Span<>)) &&
                     spanConv.Arguments.Count == 1:
                return TryExtractConstantValue(spanConv.Arguments[0], rootParam, out value);

            case NewExpression ne:
                {
                    if (ne.Constructor is null)
                    {
                        value = CreateDefaultStruct(ne.Type);
                        return true;
                    }

                    var args = new object?[ne.Arguments.Count];
                    for (int i = 0; i < ne.Arguments.Count; i++)
                    {
                        if (!TryExtractConstantValue(ne.Arguments[i], rootParam, out args[i]))
                        {
                            return false;
                        }
                    }

                    value = InvokeUnwrapped(() => ne.Constructor.Invoke(args));
                    return true;
                }

            case NewArrayExpression { NodeType: ExpressionType.NewArrayInit } na:
                {
                    var elemType = na.Type.GetElementType()!;
                    var list = new object?[na.Expressions.Count];
                    for (int i = 0; i < na.Expressions.Count; i++)
                    {
                        if (!TryExtractConstantValue(na.Expressions[i], rootParam, out list[i]))
                        {
                            return false;
                        }
                    }

                    value = ConvertObjectBufferToTypedCollection(elemType, list);
                    return true;
                }

            case MethodCallExpression mc when IsSafeConstantMethod(mc.Method):
                {
                    object? target = null;
                    if (mc.Object is not null)
                    {
                        if (!TryExtractConstantValue(mc.Object, rootParam, out target))
                        {
                            return false;
                        }

                        if (target is null && !mc.Method.IsStatic)
                        {
                            throw new InvalidOperationException($"Null target while evaluating constant method '{mc}'.");
                        }
                    }

                    var args = new object?[mc.Arguments.Count];
                    for (int i = 0; i < mc.Arguments.Count; i++)
                    {
                        if (!TryExtractConstantValue(mc.Arguments[i], rootParam, out args[i]))
                        {
                            return false;
                        }
                    }

                    value = InvokeUnwrapped(() => mc.Method.Invoke(target, args));
                    return true;
                }

            case BinaryExpression b:
                {
                    // Pure parameter-free binary expression (e.g. basePrice * 1.18m, minAge + 1)
                    if (!TryExtractConstantValue(b.Left, rootParam, out var left) ||
                        !TryExtractConstantValue(b.Right, rootParam, out var right))
                    {
                        return false;
                    }

                    if (b.Method is not null)
                    {
                        value = InvokeUnwrapped(() => b.Method.Invoke(null, [left, right]));
                        return true;
                    }

                    if (TryEvaluateBinaryConstant(b.NodeType, left, right, out value))
                    {
                        return true;
                    }

                    return false;
                }

            default:
                return false;
        }
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2067",
        Justification = "Value types referenced in an expression tree have metadata preserved at compile time.")]
    private static object CreateDefaultStruct(Type structType)
        => RuntimeHelpers.GetUninitializedObject(structType);

    private static object? InvokeUnwrapped(Func<object?> action)
    {
        try
        {
            return action();
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            return null;
        }
    }

    private static object NegateNumber(object val, bool isChecked) => val switch
    {
        int i => (object)(isChecked ? checked(-i) : unchecked(-i)),
        long l => isChecked ? checked(-l) : unchecked(-l),
        double d => -d,
        float f => -f,
        _ => throw new NotSupportedException($"Cannot negate constant of type '{val.GetType().Name}'.")
    };

    private static object ConvertObjectBufferToTypedCollection(Type elemType, object?[] items)
    {
        if (elemType == typeof(int)) return Array.ConvertAll(items, static x => (int)x!);
        if (elemType == typeof(long)) return Array.ConvertAll(items, static x => (long)x!);
        if (elemType == typeof(string)) return Array.ConvertAll(items, static x => (string)x!);
        if (elemType == typeof(Guid)) return Array.ConvertAll(items, static x => (Guid)x!);
        if (elemType == typeof(decimal)) return Array.ConvertAll(items, static x => (decimal)x!);
        if (elemType == typeof(short)) return Array.ConvertAll(items, static x => (short)x!);
        if (elemType == typeof(byte)) return Array.ConvertAll(items, static x => (byte)x!);
        return items;
    }

    private static bool IsSafeConstantMethod(MethodInfo method)
    {
        var dt = method.DeclaringType;
        return dt == typeof(Array) ||
               (dt == typeof(Enumerable) && method.Name == nameof(Enumerable.Empty)) ||
               dt == typeof(DateTime) ||
               dt == typeof(DateTimeOffset) ||
               dt == typeof(TimeSpan) ||
               dt == typeof(DateOnly) ||
               dt == typeof(TimeOnly) ||
               dt == typeof(Guid) ||
               dt == typeof(string) ||
               dt == typeof(Math) ||
               dt == typeof(decimal) ||
               dt == typeof(Convert);
    }

    private static bool TryEvaluateBinaryConstant(ExpressionType nodeType, object? left, object? right, out object? result)
    {
        result = null;
        if (left is null || right is null)
        {
            if (nodeType == ExpressionType.Coalesce)
            {
                result = left ?? right;
                return true;
            }

            if (nodeType == ExpressionType.Equal)
            {
                result = left is null && right is null;
                return true;
            }

            if (nodeType == ExpressionType.NotEqual)
            {
                result = !(left is null && right is null);
                return true;
            }

            return false;
        }

        if (left is int li && right is int ri)
        {
            result = nodeType switch
            {
                ExpressionType.Add => li + ri,
                ExpressionType.AddChecked => checked(li + ri),
                ExpressionType.Subtract => li - ri,
                ExpressionType.SubtractChecked => checked(li - ri),
                ExpressionType.Multiply => li * ri,
                ExpressionType.MultiplyChecked => checked(li * ri),
                ExpressionType.Divide => li / ri,
                ExpressionType.Modulo => li % ri,
                ExpressionType.Equal => li == ri,
                ExpressionType.NotEqual => li != ri,
                ExpressionType.GreaterThan => li > ri,
                ExpressionType.GreaterThanOrEqual => li >= ri,
                ExpressionType.LessThan => li < ri,
                ExpressionType.LessThanOrEqual => li <= ri,
                _ => null
            };
            return result is not null;
        }

        if (left is long ll && right is long rl)
        {
            result = nodeType switch
            {
                ExpressionType.Add => ll + rl,
                ExpressionType.Subtract => ll - rl,
                ExpressionType.Multiply => ll * rl,
                ExpressionType.Divide => ll / rl,
                ExpressionType.Modulo => ll % rl,
                ExpressionType.Equal => ll == rl,
                ExpressionType.NotEqual => ll != rl,
                _ => null
            };
            return result is not null;
        }

        if (left is double ld && right is double rd)
        {
            result = nodeType switch
            {
                ExpressionType.Add => ld + rd,
                ExpressionType.Subtract => ld - rd,
                ExpressionType.Multiply => ld * rd,
                ExpressionType.Divide => ld / rd,
                ExpressionType.Modulo => ld % rd,
                _ => null
            };
            return result is not null;
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsComparisonOperator(ExpressionType nodeType) => nodeType is
        ExpressionType.Equal or
        ExpressionType.NotEqual or
        ExpressionType.GreaterThan or
        ExpressionType.GreaterThanOrEqual or
        ExpressionType.LessThan or
        ExpressionType.LessThanOrEqual;

    private static bool IsStringMethod(MethodCallExpression mc) =>
        mc.Object?.Type == typeof(string) &&
        mc.Method.Name is nameof(string.Contains)
            or nameof(string.StartsWith)
            or nameof(string.EndsWith);

    private static bool IsEnumerableContains(MethodCallExpression mc)
    {
        if (mc.Object is null && mc.Method.Name == nameof(Enumerable.Contains))
        {
            if (mc.Arguments.Count == 2)
            {
                return true;
            }

            if (mc.Arguments.Count == 3 && mc.Method.DeclaringType == typeof(MemoryExtensions))
            {
                return true;
            }
        }

        if (mc.Object is not null &&
            mc.Method.Name == "Contains" &&
            mc.Arguments.Count == 1 &&
            mc.Object.Type != typeof(string))
        {
            return true;
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SqlBinaryOperator MapOperator(ExpressionType nodeType) => nodeType switch
    {
        ExpressionType.Equal => SqlBinaryOperator.Equal,
        ExpressionType.NotEqual => SqlBinaryOperator.NotEqual,
        ExpressionType.GreaterThan => SqlBinaryOperator.GreaterThan,
        ExpressionType.GreaterThanOrEqual => SqlBinaryOperator.GreaterThanOrEqual,
        ExpressionType.LessThan => SqlBinaryOperator.LessThan,
        ExpressionType.LessThanOrEqual => SqlBinaryOperator.LessThanOrEqual,
        _ => throw new NotSupportedException($"Operator '{nodeType}' cannot be mapped to a SQL operator.")
    };
}
