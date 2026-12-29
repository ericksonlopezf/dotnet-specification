// Copyright © Erickson Lopez. MIT License.
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Detects calls to <c>ISpecification&lt;T&gt;.IsSatisfiedBy</c> inside specification expression trees (SPEC010).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class IsSatisfiedByInExpressionAnalyzer : DiagnosticAnalyzer
{
    private const string BuildExpressionName = "BuildExpression";
    private const string IsSatisfiedByName = "IsSatisfiedBy";

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.IsSatisfiedByInsideBuildExpression);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeMethodDeclaration, SyntaxKind.MethodDeclaration);
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeMethodDeclaration(SyntaxNodeAnalysisContext context)
    {
        var methodDecl = (MethodDeclarationSyntax)context.Node;
        if (methodDecl.Identifier.Text != BuildExpressionName)
        {
            return;
        }

        var methodSymbol = context.SemanticModel.GetDeclaredSymbol(methodDecl, context.CancellationToken);
        if (methodSymbol is null || !methodSymbol.ContainingType.InheritsFromSpecification())
        {
            return;
        }

        foreach (var invocationNode in methodDecl.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (IsSpecificationIsSatisfiedByCall(invocationNode, context.SemanticModel, context.CancellationToken))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    SpecificationDiagnosticDescriptors.IsSatisfiedByInsideBuildExpression,
                    invocationNode.GetLocation(),
                    methodSymbol.ContainingType.Name));
                return;
            }
        }
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var outerInvocation = (InvocationExpressionSyntax)context.Node;
        if (AnalyzerExtensions.TryGetSpecExpressionInvocationOwner(
                outerInvocation,
                context.SemanticModel,
                context.CancellationToken,
                out var ownerName,
                out var lambdas))
        {
            foreach (var lambda in lambdas)
            {
                foreach (var innerCall in lambda.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (IsSpecificationIsSatisfiedByCall(innerCall, context.SemanticModel, context.CancellationToken))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            SpecificationDiagnosticDescriptors.IsSatisfiedByInsideBuildExpression,
                            innerCall.GetLocation(),
                            ownerName));
                        return;
                    }
                }
            }
        }
    }

    private static bool IsSpecificationIsSatisfiedByCall(
        InvocationExpressionSyntax invocationNode,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        var memberName = invocationNode.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.Text,
            IdentifierNameSyntax identifier => identifier.Identifier.Text,
            _ => null
        };

        if (memberName != IsSatisfiedByName)
        {
            return false;
        }

        var symbolInfo = semanticModel.GetSymbolInfo(invocationNode, cancellationToken);
        if (symbolInfo.Symbol is IMethodSymbol methodSymbol)
        {
            return methodSymbol.ContainingType.ImplementsSpecificationInterface();
        }

        foreach (var candidate in symbolInfo.CandidateSymbols)
        {
            if (candidate is IMethodSymbol candidateMethod &&
                candidateMethod.ContainingType.ImplementsSpecificationInterface())
            {
                return true;
            }
        }

        return false;
    }
}
