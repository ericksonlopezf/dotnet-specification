// Copyright © Erickson Lopez. MIT License.
using System;

namespace EricksonLopez.Specification.Generators.Internal;

/// <summary>
/// Value-equatable description of an enclosing partial type for nested class generation.
/// </summary>
internal readonly struct ContainingTypeModel : IEquatable<ContainingTypeModel>
{
    public string Keyword { get; }

    public string NameWithTypeParameters { get; }

    public ContainingTypeModel(string keyword, string nameWithTypeParameters)
    {
        Keyword = keyword;
        NameWithTypeParameters = nameWithTypeParameters;
    }

    public bool Equals(ContainingTypeModel other) =>
        string.Equals(Keyword, other.Keyword, StringComparison.Ordinal) &&
        string.Equals(NameWithTypeParameters, other.NameWithTypeParameters, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is ContainingTypeModel other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            return ((Keyword?.GetHashCode() ?? 0) * 397) ^ (NameWithTypeParameters?.GetHashCode() ?? 0);
        }
    }
}
