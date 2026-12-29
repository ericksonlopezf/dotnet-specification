// Copyright © Erickson Lopez. MIT License.

namespace EricksonLopez.Specification.Sql;

/// <summary>
/// Represents a relational comparison between two columns on the target table.
/// </summary>
/// <param name="LeftColumnName">The left-hand SQL column name.</param>
/// <param name="Operator">The relational comparison operator.</param>
/// <param name="RightColumnName">The right-hand SQL column name.</param>
public sealed record ColumnComparisonPredicateNode(
    string LeftColumnName,
    SqlBinaryOperator Operator,
    string RightColumnName) : SqlPredicateNode;
