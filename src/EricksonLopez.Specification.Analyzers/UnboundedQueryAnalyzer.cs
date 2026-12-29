// Copyright © Erickson Lopez. MIT License.
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Detects <c>QuerySpec&lt;T&gt;</c> chains that define no <c>Take</c>, <c>Page</c>, or cursor limit (SPEC004).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnboundedQueryAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.UnboundedQuery);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeVariableDeclaration, SyntaxKind.LocalDeclarationStatement);
    }

    private static void AnalyzeVariableDeclaration(SyntaxNodeAnalysisContext context)
    {
        var localDecl = (LocalDeclarationStatementSyntax)context.Node;
        foreach (var variable in localDecl.Declaration.Variables)
        {
            if (variable.Initializer?.Value is null)
            {
                continue;
            }

            var typeInfo = context.SemanticModel.GetTypeInfo(variable.Initializer.Value, context.CancellationToken);
            if (!IsQuerySpecType(typeInfo.Type))
            {
                continue;
            }

            if (!AnalyzerExtensions.IsQuerySpecBoundedOrScalarInScope(
                    variable,
                    context.SemanticModel,
                    context.CancellationToken,
                    out _))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    SpecificationDiagnosticDescriptors.UnboundedQuery,
                    variable.Identifier.GetLocation(),
                    GetEntityTypeName(typeInfo.Type)));
            }
        }
    }

    private static bool IsQuerySpecType(ITypeSymbol? type) => type.IsQuerySpecType();

    private static string GetEntityTypeName(ITypeSymbol? type) =>
        type is INamedTypeSymbol { TypeArguments.Length: > 0 } named
            ? named.TypeArguments[0].Name
            : "T";
}
