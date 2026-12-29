// Copyright © Erickson Lopez. MIT License.
using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace EricksonLopez.Specification.Generators.Internal;

/// <summary>
/// Value-equatable diagnostic span detached from live <see cref="SyntaxTree"/> instances.
/// </summary>
internal readonly struct DiagnosticLocationModel : IEquatable<DiagnosticLocationModel>
{
    public string FilePath { get; }

    public TextSpan TextSpan { get; }

    public LinePositionSpan LineSpan { get; }

    public DiagnosticLocationModel(string filePath, TextSpan textSpan, LinePositionSpan lineSpan)
    {
        FilePath = filePath;
        TextSpan = textSpan;
        LineSpan = lineSpan;
    }

    public static DiagnosticLocationModel FromLocation(Location location)
    {
        var mapped = location.GetLineSpan();
        return new DiagnosticLocationModel(
            mapped.Path ?? location.SourceTree?.FilePath ?? string.Empty,
            location.SourceSpan,
            mapped.Span);
    }

    public Location ToLocation() => Location.Create(FilePath, TextSpan, LineSpan);

    public bool Equals(DiagnosticLocationModel other) =>
        string.Equals(FilePath, other.FilePath, StringComparison.Ordinal) &&
        TextSpan.Equals(other.TextSpan) &&
        LineSpan.Equals(other.LineSpan);

    public override bool Equals(object? obj) => obj is DiagnosticLocationModel other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = FilePath?.GetHashCode() ?? 0;
            hash = (hash * 397) ^ TextSpan.GetHashCode();
            hash = (hash * 397) ^ LineSpan.GetHashCode();
            return hash;
        }
    }
}
