// Copyright © Erickson Lopez. MIT License.
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Detects <c>Expression.Invoke</c> and captured delegate invocations inside specification expression trees (SPEC003).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ExpressionInvokeAnalyzer : DiagnosticAnalyzer
{
    private const string BuildExpressionName = "BuildExpression";
    private const string ExpressionInvokeName = "Invoke";

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.ExpressionInvokeDetected);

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

        var lambdaParameters = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        foreach (var lambda in methodDecl.DescendantNodes().OfType<LambdaExpressionSyntax>())
        {
            CollectLambdaParameterSymbols(lambda, context.SemanticModel, lambdaParameters, context.CancellationToken);
        }

        foreach (var node in methodDecl.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (IsExpressionInvokeOrCapturedDelegateCall(node, context.SemanticModel, lambdaParameters, context.CancellationToken))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    SpecificationDiagnosticDescriptors.ExpressionInvokeDetected,
                    node.GetLocation(),
                    methodSymbol.ContainingType.Name));
                return;
            }
        }
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (AnalyzerExtensions.TryGetSpecExpressionInvocationOwner(
                invocation,
                context.SemanticModel,
                context.CancellationToken,
                out var ownerName,
                out var lambdas))
        {
            foreach (var lambda in lambdas)
            {
                var lambdaParameters = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
                CollectLambdaParameterSymbols(lambda, context.SemanticModel, lambdaParameters, context.CancellationToken);

                foreach (var innerCall in lambda.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (IsExpressionInvokeOrCapturedDelegateCall(innerCall, context.SemanticModel, lambdaParameters, context.CancellationToken))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            SpecificationDiagnosticDescriptors.ExpressionInvokeDetected,
                            innerCall.GetLocation(),
                            ownerName));
                        return;
                    }
                }
            }
        }
    }

    private static void CollectLambdaParameterSymbols(
        LambdaExpressionSyntax lambda,
        SemanticModel semanticModel,
        HashSet<ISymbol> target,
        CancellationToken cancellationToken)
    {
        switch (lambda)
        {
            case SimpleLambdaExpressionSyntax simple:
                if (semanticModel.GetDeclaredSymbol(simple.Parameter, cancellationToken) is { } p)
                {
                    target.Add(p);
                }

                break;

            case ParenthesizedLambdaExpressionSyntax paren:
                foreach (var param in paren.ParameterList.Parameters)
                {
                    if (semanticModel.GetDeclaredSymbol(param, cancellationToken) is { } pp)
                    {
                        target.Add(pp);
                    }
                }

                break;
        }
    }

    private static bool IsExpressionInvokeOrCapturedDelegateCall(
        InvocationExpressionSyntax node,
        SemanticModel semanticModel,
        HashSet<ISymbol> lambdaParameters,
        CancellationToken cancellationToken)
    {
        if (node.Expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.Text == ExpressionInvokeName)
        {
            var receiverSymbol = semanticModel.GetSymbolInfo(memberAccess.Expression, cancellationToken).Symbol;
            if (receiverSymbol is INamedTypeSymbol { Name: "Expression" } typeSymbol &&
                typeSymbol.ContainingNamespace?.ToDisplayString() == "System.Linq.Expressions")
            {
                return true;
            }

            // Also detect capturedFunc.Invoke(x) inside an expression tree lambda
            var receiverType = semanticModel.GetTypeInfo(memberAccess.Expression, cancellationToken).Type;
            if (receiverType?.TypeKind == TypeKind.Delegate && lambdaParameters.Count > 0)
            {
                return true;
            }
        }

        // Direct captured delegate invocation: x => capturedPredicate(x)
        if (lambdaParameters.Count > 0)
        {
            var exprType = semanticModel.GetTypeInfo(node.Expression, cancellationToken).Type;
            if (exprType?.TypeKind == TypeKind.Delegate)
            {
                return true;
            }
        }

        return false;
    }
}
