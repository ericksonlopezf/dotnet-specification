// Copyright © Erickson Lopez. MIT License.
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Detects when a concrete class inheriting from <c>Specification&lt;T&gt;</c> is neither sealed nor abstract (SPEC001).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SpecificationSealedAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.SpecificationShouldBeSealedOrAbstract);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
    }

    private static void AnalyzeNamedType(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;

        if (type.TypeKind != TypeKind.Class || type.IsAbstract || type.IsSealed)
        {
            return;
        }

        if (!type.InheritsFromSpecification() || type.DeclaringSyntaxReferences.Length == 0)
        {
            return;
        }

        var syntax = type.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken);
        var location = syntax is ClassDeclarationSyntax declaration
            ? declaration.Identifier.GetLocation()
            : type.Locations[0];

        context.ReportDiagnostic(Diagnostic.Create(
            SpecificationDiagnosticDescriptors.SpecificationShouldBeSealedOrAbstract,
            location,
            type.Name));
    }
}
