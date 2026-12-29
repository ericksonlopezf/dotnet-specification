// Copyright © Erickson Lopez. MIT License.
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Detects misuse of <c>Specification&lt;T&gt;</c> directly in boolean conditions (<c>if (spec)</c>, <c>while (spec)</c>, <c>spec ? a : b</c>)
/// where <c>operator true</c> always returns <see langword="false"/> (SPEC012).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BooleanContextSpecificationAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.SpecificationInBooleanContext);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeIfStatement, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(AnalyzeWhileStatement, SyntaxKind.WhileStatement);
        context.RegisterSyntaxNodeAction(AnalyzeDoStatement, SyntaxKind.DoStatement);
        context.RegisterSyntaxNodeAction(AnalyzeForStatement, SyntaxKind.ForStatement);
        context.RegisterSyntaxNodeAction(AnalyzeConditionalExpression, SyntaxKind.ConditionalExpression);
    }

    private static void AnalyzeIfStatement(SyntaxNodeAnalysisContext context) =>
        CheckBooleanCondition(((IfStatementSyntax)context.Node).Condition, context);

    private static void AnalyzeWhileStatement(SyntaxNodeAnalysisContext context) =>
        CheckBooleanCondition(((WhileStatementSyntax)context.Node).Condition, context);

    private static void AnalyzeDoStatement(SyntaxNodeAnalysisContext context) =>
        CheckBooleanCondition(((DoStatementSyntax)context.Node).Condition, context);

    private static void AnalyzeForStatement(SyntaxNodeAnalysisContext context)
    {
        var forStmt = (ForStatementSyntax)context.Node;
        if (forStmt.Condition is not null)
        {
            CheckBooleanCondition(forStmt.Condition, context);
        }
    }

    private static void AnalyzeConditionalExpression(SyntaxNodeAnalysisContext context) =>
        CheckBooleanCondition(((ConditionalExpressionSyntax)context.Node).Condition, context);

    private static void CheckBooleanCondition(ExpressionSyntax condition, SyntaxNodeAnalysisContext context)
    {
        ExpressionSyntax unwrapped = condition;
        while (unwrapped is ParenthesizedExpressionSyntax paren)
        {
            unwrapped = paren.Expression;
        }

        var type = context.SemanticModel.GetTypeInfo(unwrapped, context.CancellationToken).Type;
        if (type is not null && type.InheritsFromSpecification())
        {
            context.ReportDiagnostic(Diagnostic.Create(
                SpecificationDiagnosticDescriptors.SpecificationInBooleanContext,
                condition.GetLocation(),
                type.Name));
        }
    }
}
