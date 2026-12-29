// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Detects mutable fields, mutable properties, mutable collections, and mutated primary constructor parameters
/// in Specification subclasses (SPEC002).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SpecificationMutableStateAnalyzer : DiagnosticAnalyzer
{
    private static readonly ImmutableHashSet<string> MutableCollectionTypeNames = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "System.Collections.Generic.List`1",
        "System.Collections.Generic.Dictionary`2",
        "System.Collections.Generic.HashSet`1",
        "System.Collections.Generic.Queue`1",
        "System.Collections.Generic.Stack`1",
        "System.Collections.Generic.LinkedList`1",
        "System.Collections.Generic.SortedDictionary`2",
        "System.Collections.Generic.SortedList`2",
        "System.Collections.Generic.SortedSet`1",
        "System.Collections.Generic.ICollection`1",
        "System.Collections.Generic.IList`1",
        "System.Collections.Generic.IDictionary`2",
        "System.Collections.Generic.ISet`1",
        "System.Collections.Concurrent.ConcurrentDictionary`2",
        "System.Collections.Concurrent.ConcurrentBag`1",
        "System.Collections.Concurrent.ConcurrentQueue`1",
        "System.Collections.Concurrent.ConcurrentStack`1");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.MutableStateInSpecification);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeField, SymbolKind.Field);
        context.RegisterSymbolAction(AnalyzeProperty, SymbolKind.Property);
        context.RegisterSyntaxNodeAction(AnalyzePrimaryConstructorClass, SyntaxKind.ClassDeclaration);
    }

    private static void AnalyzeField(SymbolAnalysisContext context)
    {
        var field = (IFieldSymbol)context.Symbol;
        if (field.IsConst || field.IsImplicitlyDeclared)
        {
            return;
        }

        if (!field.ContainingType.InheritsFromSpecification())
        {
            return;
        }

        if (!field.IsReadOnly || IsMutableCollectionOrArray(field.Type))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                SpecificationDiagnosticDescriptors.MutableStateInSpecification,
                field.Locations[0],
                field.Name,
                field.ContainingType.Name));
        }
    }

    private static void AnalyzeProperty(SymbolAnalysisContext context)
    {
        var property = (IPropertySymbol)context.Symbol;
        if (property.IsAbstract || !property.ContainingType.InheritsFromSpecification())
        {
            return;
        }

        bool hasMutableSetter = property.SetMethod is not null && !property.SetMethod.IsInitOnly;
        bool hasMutableCollectionType = IsMutableCollectionOrArray(property.Type);

        if (hasMutableSetter || hasMutableCollectionType)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                SpecificationDiagnosticDescriptors.MutableStateInSpecification,
                property.Locations[0],
                property.Name,
                property.ContainingType.Name));
        }
    }

    private static void AnalyzePrimaryConstructorClass(SyntaxNodeAnalysisContext context)
    {
        var classDecl = (ClassDeclarationSyntax)context.Node;
        if (classDecl.ParameterList is null || classDecl.ParameterList.Parameters.Count == 0)
        {
            return;
        }

        var classSymbol = context.SemanticModel.GetDeclaredSymbol(classDecl, context.CancellationToken);
        if (classSymbol is null || !classSymbol.InheritsFromSpecification())
        {
            return;
        }

        foreach (var paramSyntax in classDecl.ParameterList.Parameters)
        {
            var paramSymbol = context.SemanticModel.GetDeclaredSymbol(paramSyntax, context.CancellationToken);
            if (paramSymbol is null)
            {
                continue;
            }

            if (IsMutableCollectionOrArray(paramSymbol.Type) ||
                IsParameterMutatedInClass(classDecl, paramSymbol, context.SemanticModel, context.CancellationToken))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    SpecificationDiagnosticDescriptors.MutableStateInSpecification,
                    paramSyntax.Identifier.GetLocation(),
                    paramSymbol.Name,
                    classSymbol.Name));
            }
        }
    }

    private static bool IsParameterMutatedInClass(
        ClassDeclarationSyntax classDecl,
        IParameterSymbol paramSymbol,
        SemanticModel semanticModel,
        System.Threading.CancellationToken cancellationToken)
    {
        foreach (var node in classDecl.DescendantNodes())
        {
            ExpressionSyntax? target = node switch
            {
                AssignmentExpressionSyntax assignment => assignment.Left,
                PrefixUnaryExpressionSyntax prefix when prefix.IsKind(SyntaxKind.PreIncrementExpression) || prefix.IsKind(SyntaxKind.PreDecrementExpression) => prefix.Operand,
                PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.PostIncrementExpression) || postfix.IsKind(SyntaxKind.PostDecrementExpression) => postfix.Operand,
                ArgumentSyntax arg when !arg.RefKindKeyword.IsKind(SyntaxKind.None) => arg.Expression,
                _ => null
            };

            if (target is IdentifierNameSyntax id &&
                SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(id, cancellationToken).Symbol, paramSymbol))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsMutableCollectionOrArray(ITypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Array)
        {
            return true;
        }

        if (type is INamedTypeSymbol named)
        {
            var original = named.OriginalDefinition;
            var metadataName = $"{original.ContainingNamespace?.ToDisplayString()}.{original.MetadataName}";
            return MutableCollectionTypeNames.Contains(metadataName);
        }

        return false;
    }
}
