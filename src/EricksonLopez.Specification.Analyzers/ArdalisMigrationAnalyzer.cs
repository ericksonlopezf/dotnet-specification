// Copyright © Erickson Lopez. MIT License.
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Detects classes inheriting from <c>Ardalis.Specification</c> to facilitate automated migration to <c>EricksonLopez.Specification</c> (SPEC011).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ArdalisMigrationAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected);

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

        var baseType = type.BaseType;
        while (baseType is not null)
        {
            if (baseType.Name == "Specification" &&
                baseType.ContainingNamespace?.ToDisplayString() == "Ardalis.Specification" &&
                type.DeclaringSyntaxReferences.Length > 0)
            {
                var syntax = type.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken);
                var location = syntax is ClassDeclarationSyntax declaration
                    ? declaration.Identifier.GetLocation()
                    : type.Locations[0];

                context.ReportDiagnostic(Diagnostic.Create(
                    SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected,
                    location,
                    type.Name));
                return;
            }

            baseType = baseType.BaseType;
        }
    }
}
