// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EricksonLopez.Specification.Analyzers;

internal static class AnalyzerExtensions
{
    public static bool InheritsFromSpecification(this ITypeSymbol? type)
    {
        var baseType = type?.BaseType;
        while (baseType is not null)
        {
            if (baseType.Name == "Specification" &&
                baseType.TypeArguments.Length == 1 &&
                baseType.ContainingNamespace?.ToDisplayString() == "EricksonLopez.Specification")
            {
                return true;
            }

            baseType = baseType.BaseType;
        }

        return false;
    }

    public static bool ImplementsSpecificationInterface(this ITypeSymbol type)
    {
        if (IsSpecificationContract(type))
        {
            return true;
        }

        if (type.InheritsFromSpecification())
        {
            return true;
        }

        foreach (var iface in type.AllInterfaces)
        {
            if (IsSpecificationContract(iface))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSpecificationContract(ITypeSymbol type) =>
        (type.Name is "ISpecification" or "IExpressionSpecification" or "Specification") &&
        type is INamedTypeSymbol { TypeArguments.Length: 1 } &&
        type.ContainingNamespace?.ToDisplayString() == "EricksonLopez.Specification";

    public static bool IsQuerySpecType(this ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "QuerySpec", TypeArguments.Length: 1 or 2 } &&
        type.ContainingNamespace?.ToDisplayString() == "EricksonLopez.Specification";

    public static bool TryGetSpecExpressionInvocationOwner(
        InvocationExpressionSyntax invocation,
        SemanticModel semanticModel,
        CancellationToken cancellationToken,
        out string ownerDisplayName,
        out IReadOnlyList<LambdaExpressionSyntax> expressionLambdas)
    {
        // Avoid double-reporting inside BuildExpression() of Specification<T> subclasses (handled by method analyzer)
        var enclosingMethod = invocation.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        bool insideBuildExpression = enclosingMethod is not null &&
            enclosingMethod.Identifier.Text == "BuildExpression" &&
            semanticModel.GetDeclaredSymbol(enclosingMethod, cancellationToken)?.ContainingType.InheritsFromSpecification() == true;

        if (!insideBuildExpression &&
            semanticModel.GetSymbolInfo(invocation, cancellationToken).Symbol is IMethodSymbol methodSymbol &&
            methodSymbol.ContainingType is { Name: "Spec" or "QuerySpec" } containingType &&
            containingType.ContainingNamespace?.ToDisplayString() == "EricksonLopez.Specification")
        {
            var lambdas = new List<LambdaExpressionSyntax>();
            for (int i = 0; i < invocation.ArgumentList.Arguments.Count; i++)
            {
                var argExpr = invocation.ArgumentList.Arguments[i].Expression;
                if (argExpr is LambdaExpressionSyntax lambda)
                {
                    int paramIdx = Math.Min(i, methodSymbol.Parameters.Length - 1);
                    if (paramIdx >= 0 && IsExpressionTreeParameter(methodSymbol.Parameters[paramIdx].Type))
                    {
                        lambdas.Add(lambda);
                    }
                }
            }

            if (lambdas.Count > 0)
            {
                ownerDisplayName = $"{containingType.Name}.{methodSymbol.Name}";
                expressionLambdas = lambdas;
                return true;
            }
        }

        ownerDisplayName = null!;
        expressionLambdas = null!;
        return false;
    }

    private static bool IsExpressionTreeParameter(ITypeSymbol parameterType) =>
        parameterType is INamedTypeSymbol { Name: "Expression" } &&
        parameterType.ContainingNamespace?.ToDisplayString() == "System.Linq.Expressions";

    public static bool IsQuerySpecBoundedOrScalarInScope(
        VariableDeclaratorSyntax variable,
        SemanticModel semanticModel,
        CancellationToken cancellationToken,
        out bool hasOrderingInScope)
    {
        hasOrderingInScope = variable.Initializer?.Value is { } initOrderExpr && HasOrderingCall(initOrderExpr);
        if (variable.Initializer?.Value is { } initPageExpr && HasPaginationCall(initPageExpr))
        {
            return true;
        }

        var localSymbol = semanticModel.GetDeclaredSymbol(variable, cancellationToken);
        var scopeBlock = variable.Ancestors().OfType<BlockSyntax>().FirstOrDefault();
        if (localSymbol is null || scopeBlock is null)
        {
            return false;
        }

        bool passedToNonScalarConsumer = false;
        bool passedToScalarConsumer = false;

        foreach (var node in scopeBlock.DescendantNodes())
        {
            if (node.SpanStart <= variable.Span.End)
            {
                continue;
            }

            if (node is AssignmentExpressionSyntax assignment &&
                IsSymbolReference(assignment.Left, localSymbol, semanticModel, cancellationToken))
            {
                if (HasOrderingCall(assignment.Right))
                {
                    hasOrderingInScope = true;
                }

                if (HasPaginationCall(assignment.Right))
                {
                    return true;
                }
            }
            else if (node is ArgumentSyntax argument &&
                     IsSymbolReference(argument.Expression, localSymbol, semanticModel, cancellationToken) &&
                     argument.Parent?.Parent is InvocationExpressionSyntax consumerInvocation)
            {
                var methodName = GetInvokedMethodName(consumerInvocation);
                if (IsBoundedOrScalarTerminalMethod(methodName))
                {
                    passedToScalarConsumer = true;
                }
                else
                {
                    passedToNonScalarConsumer = true;
                }
            }
        }

        return passedToScalarConsumer && !passedToNonScalarConsumer;
    }

    private static bool IsSymbolReference(
        ExpressionSyntax expr,
        ISymbol targetSymbol,
        SemanticModel semanticModel,
        CancellationToken cancellationToken) =>
        expr is IdentifierNameSyntax id &&
        SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(id, cancellationToken).Symbol, targetSymbol);

    private static string? GetInvokedMethodName(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            MemberAccessExpressionSyntax ma => ma.Name.Identifier.Text,
            IdentifierNameSyntax id => id.Identifier.Text,
            _ => null
        };

    private static bool IsBoundedOrScalarTerminalMethod(string? methodName) =>
        methodName is
            "Count" or "CountAsync" or "CountResultAsync" or "CountDocumentsAsync" or "LongCountAsync" or
            "Any" or "AnyAsync" or "AnyResultAsync" or
            "FirstOrDefault" or "FirstOrDefaultAsync" or "FirstOrDefaultResultAsync" or "QueryFirstOrDefaultAsync" or
            "SingleOrDefault" or "SingleOrDefaultAsync" or "SingleOrDefaultResultAsync" or "QuerySingleOrDefaultAsync";

    public static bool HasPaginationCall(ExpressionSyntax expression)
    {
        foreach (var invocation in expression.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is MemberAccessExpressionSyntax ma &&
                ma.Name.Identifier.Text is "Take" or "Page" or "SeekAfter" or "SeekBefore" or "WithCursor")
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasOrderingCall(ExpressionSyntax expression)
    {
        foreach (var invocation in expression.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is MemberAccessExpressionSyntax ma &&
                ma.Name.Identifier.Text is "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending" or
                    "ResetOrderBy" or "ResetOrderByDescending")
            {
                return true;
            }
        }

        return false;
    }
}
