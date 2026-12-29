// Copyright © Erickson Lopez. MIT License.
using System;

namespace EricksonLopez.Specification.Generators.Internal;

/// <summary>
/// Pure value-equatable incremental model for <c>[SpecColumnResolver]</c> targets (retains zero Roslyn symbols).
/// </summary>
internal sealed class ColumnResolverTargetModel : IEquatable<ColumnResolverTargetModel>
{
    public string HintName { get; }

    public string Namespace { get; }

    public string TypeName { get; }

    public string TypeDeclarationName { get; }

    public bool IsStatic { get; }

    public bool IsPartial { get; }

    public DiagnosticLocationModel? NonPartialDiagnosticLocation { get; }

    public string? EntitySimpleName { get; }

    public int Convention { get; }

    public EquatableArray<string> PropertyNames { get; }

    public EquatableArray<ContainingTypeModel> ContainingTypes { get; }

    public ColumnResolverTargetModel(
        string hintName,
        string ns,
        string typeName,
        string typeDeclarationName,
        bool isStatic,
        bool isPartial,
        DiagnosticLocationModel? nonPartialDiagnosticLocation,
        string? entitySimpleName,
        int convention,
        EquatableArray<string> propertyNames,
        EquatableArray<ContainingTypeModel> containingTypes)
    {
        HintName = hintName;
        Namespace = ns;
        TypeName = typeName;
        TypeDeclarationName = typeDeclarationName;
        IsStatic = isStatic;
        IsPartial = isPartial;
        NonPartialDiagnosticLocation = nonPartialDiagnosticLocation;
        EntitySimpleName = entitySimpleName;
        Convention = convention;
        PropertyNames = propertyNames;
        ContainingTypes = containingTypes;
    }

    public bool Equals(ColumnResolverTargetModel? other)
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
               IsStatic == other.IsStatic &&
               IsPartial == other.IsPartial &&
               Nullable.Equals(NonPartialDiagnosticLocation, other.NonPartialDiagnosticLocation) &&
               string.Equals(EntitySimpleName, other.EntitySimpleName, StringComparison.Ordinal) &&
               Convention == other.Convention &&
               PropertyNames.Equals(other.PropertyNames) &&
               ContainingTypes.Equals(other.ContainingTypes);
    }

    public override bool Equals(object? obj) => Equals(obj as ColumnResolverTargetModel);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = HintName.GetHashCode();
            hash = (hash * 397) ^ Namespace.GetHashCode();
            hash = (hash * 397) ^ TypeName.GetHashCode();
            hash = (hash * 397) ^ TypeDeclarationName.GetHashCode();
            hash = (hash * 397) ^ IsStatic.GetHashCode();
            hash = (hash * 397) ^ IsPartial.GetHashCode();
            hash = (hash * 397) ^ (NonPartialDiagnosticLocation?.GetHashCode() ?? 0);
            hash = (hash * 397) ^ (EntitySimpleName?.GetHashCode() ?? 0);
            hash = (hash * 397) ^ Convention;
            hash = (hash * 397) ^ PropertyNames.GetHashCode();
            hash = (hash * 397) ^ ContainingTypes.GetHashCode();
            return hash;
        }
    }
}
