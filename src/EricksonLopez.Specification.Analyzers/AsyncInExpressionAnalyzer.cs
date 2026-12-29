// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Detects async lambdas, await expressions, and sync-over-async blocking calls inside
/// specification expression trees (SPEC009).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AsyncInExpressionAnalyzer : DiagnosticAnalyzer
{
    private const string BuildExpressionName = "BuildExpression";

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.AsyncLambdaInExpression);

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

        if (TryFindAsyncOrBlockingLocation(methodDecl, context.SemanticModel, context.CancellationToken, out var location))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                SpecificationDiagnosticDescriptors.AsyncLambdaInExpression,
                location,
                methodSymbol.ContainingType.Name));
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
                if (TryFindAsyncOrBlockingLocation(lambda, context.SemanticModel, context.CancellationToken, out var location))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        SpecificationDiagnosticDescriptors.AsyncLambdaInExpression,
                        location,
                        ownerName));
                    return;
                }
            }
        }
    }

    private static bool TryFindAsyncOrBlockingLocation(
        SyntaxNode rootNode,
        SemanticModel semanticModel,
        CancellationToken cancellationToken,
        out Location location)
    {
        foreach (var node in rootNode.DescendantNodes())
        {
            switch (node)
            {
                case LambdaExpressionSyntax lambda when lambda.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword):
                    location = lambda.AsyncKeyword.GetLocation();
                    return true;

                case AwaitExpressionSyntax awaitExpr:
                    location = awaitExpr.AwaitKeyword.GetLocation();
                    return true;

                case MemberAccessExpressionSyntax { Name.Identifier.Text: "Result" } memberAccess:
                    if (IsTaskLikeType(semanticModel.GetTypeInfo(memberAccess.Expression, cancellationToken).Type))
                    {
                        location = memberAccess.GetLocation();
                        return true;
                    }

                    break;

                case InvocationExpressionSyntax call when call.Expression is MemberAccessExpressionSyntax ma:
                    if (ma.Name.Identifier.Text == "Wait" &&
                        IsTaskLikeType(semanticModel.GetTypeInfo(ma.Expression, cancellationToken).Type))
                    {
                        location = call.GetLocation();
                        return true;
                    }

                    if (ma.Name.Identifier.Text == "GetResult")
                    {
                        var receiverType = semanticModel.GetTypeInfo(ma.Expression, cancellationToken).Type;
                        if (receiverType?.ContainingNamespace?.ToDisplayString() == "System.Runtime.CompilerServices" &&
                            receiverType.Name.IndexOf("TaskAwaiter", StringComparison.Ordinal) >= 0)
                        {
                            location = call.GetLocation();
                            return true;
                        }
                    }

                    break;
            }
        }

        location = Location.None;
        return false;
    }

    private static bool IsTaskLikeType(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "Task" or "ValueTask" } &&
        type.ContainingNamespace?.ToDisplayString() == "System.Threading.Tasks";
}
