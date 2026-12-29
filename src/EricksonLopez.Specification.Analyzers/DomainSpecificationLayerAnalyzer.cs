// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Detects domain <c>Specification&lt;T&gt;</c> subclasses declared in Infrastructure namespaces (SPEC006)
/// using exact dot-delimited namespace segment matching.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DomainSpecificationLayerAnalyzer : DiagnosticAnalyzer
{
    private static readonly ImmutableHashSet<string> InfrastructureNamespaceSegments = ImmutableHashSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "Infrastructure",
        "Persistence",
        "Repository",
        "Repositories",
        "EntityFramework",
        "EntityFrameworkCore",
        "EfCore",
        "SqlServer",
        "PostgreSql",
        "Dapper",
        "MongoDB",
        "Data",
        "DataAccess");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.DomainSpecificationOutsideDomain);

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
        if (!type.InheritsFromSpecification())
        {
            return;
        }

        if (type.ContainingNamespace is null || type.ContainingNamespace.IsGlobalNamespace)
        {
            return;
        }

        var namespaceName = type.ContainingNamespace.ToDisplayString();
        bool hasInfraSegment = namespaceName.Split('.').Any(InfrastructureNamespaceSegments.Contains);

        if (!hasInfraSegment)
        {
            return;
        }

        var declaration = type.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(context.CancellationToken);
        var location = declaration is ClassDeclarationSyntax classDecl
            ? classDecl.Identifier.GetLocation()
            : declaration?.GetLocation() ?? type.Locations[0];

        context.ReportDiagnostic(Diagnostic.Create(
            SpecificationDiagnosticDescriptors.DomainSpecificationOutsideDomain,
            location,
            type.Name,
            namespaceName));
    }
}
