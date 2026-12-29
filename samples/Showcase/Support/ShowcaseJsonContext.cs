// Copyright © Erickson Lopez. MIT License.
using System.Collections.Generic;
using System.Text.Json.Serialization;
using EricksonLopez.Specification.Showcase.Domain;

namespace EricksonLopez.Specification.Showcase.Support;

/// <summary>
/// Represents an AOT-serializable snapshot of a rendered SQL query for diagnostics and transport.
/// </summary>
public sealed record SqlQuerySnapshot(
    string DialectName,
    string Sql,
    int ParameterCount,
    string? Tag);

/// <summary>
/// Source-generated System.Text.Json serialization context for 100% Native AOT compatibility.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = false)]
[JsonSerializable(typeof(CustomerSummary))]
[JsonSerializable(typeof(List<CustomerSummary>))]
[JsonSerializable(typeof(IReadOnlyList<CustomerSummary>))]
[JsonSerializable(typeof(SqlQuerySnapshot))]
internal sealed partial class ShowcaseJsonContext : JsonSerializerContext
{
}
