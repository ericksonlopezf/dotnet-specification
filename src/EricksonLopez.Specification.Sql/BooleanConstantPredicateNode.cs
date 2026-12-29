// Copyright © Erickson Lopez. MIT License.

namespace EricksonLopez.Specification.Sql;

/// <summary>
/// Represents a Boolean constant tautology (<c>1 = 1</c>) or contradiction (<c>1 = 0</c>) in a SQL predicate tree.
/// </summary>
/// <param name="Value">The constant truth value.</param>
public sealed record BooleanConstantPredicateNode(bool Value) : SqlPredicateNode;
