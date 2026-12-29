// Copyright © Erickson Lopez. MIT License.
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Detects unparenthesized mixed <c>&amp;</c> and <c>|</c> compositions on <c>Specification&lt;T&gt;</c> instances
/// where C# operator precedence (<c>&amp;</c> binds tighter than <c>|</c>) is error-prone (SPEC013).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BitwisePrecedenceSpecificationAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.UnparenthesizedBitwiseSpecificationComposition);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeBitwiseOr, SyntaxKind.BitwiseOrExpression);
    }

    private static void AnalyzeBitwiseOr(SyntaxNodeAnalysisContext context)
    {
        var bitwiseOr = (BinaryExpressionSyntax)context.Node;

        bool hasUnparenthesizedBitwiseAndChild =
            bitwiseOr.Left.IsKind(SyntaxKind.BitwiseAndExpression) ||
            bitwiseOr.Right.IsKind(SyntaxKind.BitwiseAndExpression);

        if (!hasUnparenthesizedBitwiseAndChild)
        {
            return;
        }

        var exprType = context.SemanticModel.GetTypeInfo(bitwiseOr, context.CancellationToken).Type;
        if (exprType is not null && exprType.InheritsFromSpecification())
        {
            context.ReportDiagnostic(Diagnostic.Create(
                SpecificationDiagnosticDescriptors.UnparenthesizedBitwiseSpecificationComposition,
                bitwiseOr.GetLocation()));
        }
    }
}
