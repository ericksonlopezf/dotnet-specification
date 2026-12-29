// Copyright © Erickson Lopez. MIT License.
using System;

namespace EricksonLopez.Specification.Generators.Internal;

/// <summary>
/// Pure value-equatable incremental model for <c>[Spec]</c> targets (retains zero Roslyn symbols).
/// </summary>
internal sealed class SpecTargetModel : IEquatable<SpecTargetModel>
{
    public string HintName { get; }

    public string Namespace { get; }

    public string TypeName { get; }

    public string TypeDeclarationName { get; }

    public bool IsPartial { get; }

    public DiagnosticLocationModel? NonPartialDiagnosticLocation { get; }

    public string? EntityFullyQualifiedName { get; }

    public EquatableArray<string> PropertyNames { get; }

    public EquatableArray<ContainingTypeModel> ContainingTypes { get; }

    public SpecTargetModel(
        string hintName,
        string ns,
        string typeName,
        string typeDeclarationName,
        bool isPartial,
        DiagnosticLocationModel? nonPartialDiagnosticLocation,
        string? entityFullyQualifiedName,
        EquatableArray<string> propertyNames,
        EquatableArray<ContainingTypeModel> containingTypes)
    {
        HintName = hintName;
        Namespace = ns;
        TypeName = typeName;
        TypeDeclarationName = typeDeclarationName;
        IsPartial = isPartial;
        NonPartialDiagnosticLocation = nonPartialDiagnosticLocation;
        EntityFullyQualifiedName = entityFullyQualifiedName;
        PropertyNames = propertyNames;
        ContainingTypes = containingTypes;
    }

    public bool Equals(SpecTargetModel? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return string.Equals(HintName, other.HintName, StringComparison.Ordinal) &&
               string.Equals(Namespace, other.Namespace, StringComparison.Ordinal) &&
               string.Equals(TypeName, other.TypeName, StringComparison.Ordinal) &&
               string.Equals(TypeDeclarationName, other.TypeDeclarationName, StringComparison.Ordinal) &&
               IsPartial == other.IsPartial &&
               Nullable.Equals(NonPartialDiagnosticLocation, other.NonPartialDiagnosticLocation) &&
               string.Equals(EntityFullyQualifiedName, other.EntityFullyQualifiedName, StringComparison.Ordinal) &&
               PropertyNames.Equals(other.PropertyNames) &&
               ContainingTypes.Equals(other.ContainingTypes);
    }

    public override bool Equals(object? obj) => Equals(obj as SpecTargetModel);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = HintName.GetHashCode();
            hash = (hash * 397) ^ Namespace.GetHashCode();
            hash = (hash * 397) ^ TypeName.GetHashCode();
            hash = (hash * 397) ^ TypeDeclarationName.GetHashCode();
            hash = (hash * 397) ^ IsPartial.GetHashCode();
            hash = (hash * 397) ^ (NonPartialDiagnosticLocation?.GetHashCode() ?? 0);
            hash = (hash * 397) ^ (EntityFullyQualifiedName?.GetHashCode() ?? 0);
            hash = (hash * 397) ^ PropertyNames.GetHashCode();
            hash = (hash * 397) ^ ContainingTypes.GetHashCode();
            return hash;
        }
    }
}
