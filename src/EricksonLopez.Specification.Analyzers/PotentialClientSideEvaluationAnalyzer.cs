// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Detects method calls inside specification expression trees (<c>BuildExpression</c>, <c>Spec.For</c>, <c>QuerySpec.Where</c>)
/// that are likely non-translatable by SQL/LINQ providers (SPEC007).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PotentialClientSideEvaluationAnalyzer : DiagnosticAnalyzer
{
    private const string BuildExpressionName = "BuildExpression";

    private static readonly ImmutableHashSet<string> TranslatableSpecificationDslMethods = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "EricksonLopez.Specification.FullTextExtensions.MatchesFullText",
        "EricksonLopez.Specification.BetweenExtensions.Between",
        "EricksonLopez.Specification.RangeExtensions.InRange",
        "EricksonLopez.Specification.RangeExtensions.ContainedByRange");

    private static readonly ImmutableHashSet<string> TranslatableStringMethods = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Contains", "StartsWith", "EndsWith", "ToLower", "ToLowerInvariant", "ToUpper", "ToUpperInvariant",
        "Trim", "TrimStart", "TrimEnd", "IsNullOrEmpty", "IsNullOrWhiteSpace", "Substring", "Replace",
        "IndexOf", "Compare", "Concat");

    private static readonly ImmutableHashSet<string> TranslatableMathMethods = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Abs", "Ceiling", "Floor", "Round", "Pow", "Sqrt", "Min", "Max", "Truncate",
        "Acos", "Asin", "Atan", "Atan2", "Cos", "Sin", "Tan", "Exp", "Log", "Log10", "Sign");

    private static readonly ImmutableHashSet<string> TranslatableCollectionMethods = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Contains", "Any", "All", "Count", "LongCount", "Where", "Select",
        "First", "FirstOrDefault", "Single", "SingleOrDefault", "Min", "Max", "Sum", "Average");

    private static readonly ImmutableHashSet<string> TranslatableDateTimeMethods = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "AddDays", "AddMonths", "AddYears", "AddHours", "AddMinutes", "AddSeconds", "AddMilliseconds",
        "Compare");

    private static readonly ImmutableHashSet<string> TranslatableConvertMethods = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "ToBoolean", "ToByte", "ToDecimal", "ToDouble", "ToInt16", "ToInt32", "ToInt64", "ToSingle", "ToString");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.PotentialClientSideEvaluation);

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

        foreach (var lambda in methodDecl.DescendantNodes().OfType<LambdaExpressionSyntax>())
        {
            if (TryFindUntranslatableCall(lambda, context.SemanticModel, context.CancellationToken, out var invocation, out var methodName))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    SpecificationDiagnosticDescriptors.PotentialClientSideEvaluation,
                    invocation.GetLocation(),
                    methodName));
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
                out _,
                out var lambdas))
        {
            foreach (var lambda in lambdas)
            {
                if (TryFindUntranslatableCall(lambda, context.SemanticModel, context.CancellationToken, out var badCall, out var methodName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        SpecificationDiagnosticDescriptors.PotentialClientSideEvaluation,
                        badCall.GetLocation(),
                        methodName));
                    return;
                }
            }
        }
    }

    private static bool TryFindUntranslatableCall(
        LambdaExpressionSyntax lambda,
        SemanticModel semanticModel,
        CancellationToken cancellationToken,
        out InvocationExpressionSyntax badInvocation,
        out string badMethodName)
    {
        foreach (var invocation in lambda.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (IsEfFunctionsMethod(invocation))
            {
                continue;
            }

            if (semanticModel.GetSymbolInfo(invocation, cancellationToken).Symbol is not IMethodSymbol invokedSymbol)
            {
                continue;
            }

            // Skip SPEC010 (IsSatisfiedBy) and SPEC003 (Expression.Invoke) which have dedicated Error analyzers
            if (invokedSymbol.Name == "IsSatisfiedBy" && invokedSymbol.ContainingType.ImplementsSpecificationInterface())
            {
                continue;
            }

            if (invokedSymbol.Name == "Invoke" &&
                invokedSymbol.ContainingType?.Name == "Expression" &&
                invokedSymbol.ContainingType.ContainingNamespace?.ToDisplayString() == "System.Linq.Expressions")
            {
                continue;
            }

            if (IsKnownTranslatableMethod(invokedSymbol))
            {
                continue;
            }

            badInvocation = invocation;
            badMethodName = invokedSymbol.Name;
            return true;
        }

        badInvocation = null!;
        badMethodName = string.Empty;
        return false;
    }

    private static bool IsKnownTranslatableMethod(IMethodSymbol method)
    {
        var original = method.ReducedFrom ?? method.OriginalDefinition;
        var containingType = original.ContainingType;
        if (containingType is null)
        {
            return false;
        }

        string ns = containingType.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        string fullMethodKey = $"{ns}.{containingType.Name}.{original.Name}";

        if (TranslatableSpecificationDslMethods.Contains(fullMethodKey))
        {
            return true;
        }

        // Universal value equality / comparison methods on primitives, structs, and value objects
        if (original.Name is "Equals" or "CompareTo")
        {
            return true;
        }

        if (containingType.SpecialType == SpecialType.System_String)
        {
            return TranslatableStringMethods.Contains(original.Name);
        }

        if (containingType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T &&
            original.Name == "GetValueOrDefault")
        {
            return true;
        }

        if (ns == "System")
        {
            return containingType.Name switch
            {
                "Math" or "MathF" => TranslatableMathMethods.Contains(original.Name),
                "DateTime" or "DateTimeOffset" or "DateOnly" or "TimeOnly" => TranslatableDateTimeMethods.Contains(original.Name),
                "Convert" => TranslatableConvertMethods.Contains(original.Name),
                "MemoryExtensions" => original.Name == "Contains",
                _ => false
            };
        }

        if (ns is "System.Linq" or "System.Collections.Generic" or "System.Collections.Immutable")
        {
            return TranslatableCollectionMethods.Contains(original.Name);
        }

        if (ns.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal))
        {
            return true;
        }

        return false;
    }

    private static bool IsEfFunctionsMethod(InvocationExpressionSyntax invocation) =>
        invocation.Expression is MemberAccessExpressionSyntax
        {
            Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "Functions" }
        };
}
