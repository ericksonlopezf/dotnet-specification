// Copyright © Erickson Lopez. MIT License.
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Provides automated code fixes for SPEC011 migrating simple <c>Ardalis.Specification</c> classes
/// (<c>Query.Where(...)</c>) to <c>EricksonLopez.Specification</c> (<c>sealed</c> + <c>BuildExpression()</c>).
/// Skips registration when non-domain Ardalis query features (<c>Include</c>, <c>OrderBy</c>, etc.) are present.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ArdalisMigrationCodeFixProvider)), Shared]
public sealed class ArdalisMigrationCodeFixProvider : CodeFixProvider
{
    /// <inheritdoc/>
    public override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.LegacyArdalisSpecificationDetected.Id);

    /// <inheritdoc/>
    public override FixAllProvider GetFixAllProvider() =>
        WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc/>
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return;
        }

        var diagnostic = context.Diagnostics.First();
        var diagnosticSpan = diagnostic.Location.SourceSpan;

        var declaration = root.FindToken(diagnosticSpan.Start).Parent?
            .AncestorsAndSelf()
            .OfType<ClassDeclarationSyntax>()
            .FirstOrDefault();
        if (declaration is null || !CanSafelyMigrateClass(declaration))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Migrate specification to EricksonLopez.Specification",
                createChangedDocument: c => MigrateSpecificationAsync(context.Document, declaration, c),
                equivalenceKey: nameof(ArdalisMigrationCodeFixProvider)),
            diagnostic);
    }

    private static bool CanSafelyMigrateClass(ClassDeclarationSyntax classDecl)
    {
        var constructors = classDecl.Members.OfType<ConstructorDeclarationSyntax>().ToList();
        int ctorsWithQueryWhere = constructors.Count(static ctor =>
            ctor.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(IsArdalisQueryCall));
        if (ctorsWithQueryWhere > 1)
        {
            return false;
        }

        foreach (var invocation in classDecl.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (!IsArdalisQueryCall(invocation))
            {
                continue;
            }

            // Only simple Query.Where(lambda) calls can be migrated cleanly into a pure domain Specification<T>.
            if (!TryExtractQueryWhereLambda(invocation, out _) ||
                invocation.Parent is not ExpressionStatementSyntax)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsArdalisQueryCall(InvocationExpressionSyntax invocation)
    {
        ExpressionSyntax current = invocation.Expression;
        while (current is MemberAccessExpressionSyntax ma)
        {
            if (ma.Expression is IdentifierNameSyntax { Identifier.Text: "Query" })
            {
                return true;
            }

            if (ma.Expression is InvocationExpressionSyntax chainedCall)
            {
                current = chainedCall.Expression;
                continue;
            }

            break;
        }

        return false;
    }

    private static bool TryExtractQueryWhereLambda(InvocationExpressionSyntax invocation, out LambdaExpressionSyntax lambda)
    {
        if (invocation.Expression is MemberAccessExpressionSyntax
            {
                Expression: IdentifierNameSyntax { Identifier.Text: "Query" },
                Name.Identifier.Text: "Where"
            } &&
            invocation.ArgumentList.Arguments.Count == 1 &&
            invocation.ArgumentList.Arguments[0].Expression is LambdaExpressionSyntax extractedLambda)
        {
            lambda = extractedLambda;
            return true;
        }

        lambda = null!;
        return false;
    }

    private static string? TryExtractEntityTypeSyntax(ClassDeclarationSyntax classDecl)
    {
        if (classDecl.BaseList is null)
        {
            return null;
        }

        foreach (var baseType in classDecl.BaseList.Types)
        {
            GenericNameSyntax? genericName = baseType.Type switch
            {
                GenericNameSyntax g when g.Identifier.Text == "Specification" && g.TypeArgumentList.Arguments.Count == 1 => g,
                QualifiedNameSyntax { Right: GenericNameSyntax g } when g.Identifier.Text == "Specification" && g.TypeArgumentList.Arguments.Count == 1 => g,
                _ => null
            };

            if (genericName is not null)
            {
                return genericName.TypeArgumentList.Arguments[0].ToString();
            }
        }

        return null;
    }

    private static async Task<Document> MigrateSpecificationAsync(
        Document document,
        ClassDeclarationSyntax originalClassDecl,
        CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var currentClass = root.DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .First(c => c.Span == originalClassDecl.Span);

        var whereLambdas = new List<LambdaExpressionSyntax>();
        var updatedMembers = new List<MemberDeclarationSyntax>();

        foreach (var member in currentClass.Members)
        {
            if (member is ConstructorDeclarationSyntax ctor && ctor.Body is not null)
            {
                var remainingStatements = new List<StatementSyntax>();
                foreach (var stmt in ctor.Body.Statements)
                {
                    if (stmt is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax inv } &&
                        TryExtractQueryWhereLambda(inv, out var lambda))
                    {
                        whereLambdas.Add(lambda);
                        continue;
                    }

                    remainingStatements.Add(stmt);
                }

                // Drop redundant empty parameterless constructor once Query.Where(...) has been extracted
                if (remainingStatements.Count == 0 &&
                    ctor.ParameterList.Parameters.Count == 0 &&
                    ctor.Initializer is null &&
                    whereLambdas.Count > 0)
                {
                    continue;
                }

                updatedMembers.Add(ctor.WithBody(ctor.Body.WithStatements(SyntaxFactory.List(remainingStatements))));
            }
            else
            {
                updatedMembers.Add(member);
            }
        }

        bool hasBuildExpression = updatedMembers
            .OfType<MethodDeclarationSyntax>()
            .Any(static m => m.Identifier.Text == "BuildExpression");

        string? entityTypeName = TryExtractEntityTypeSyntax(currentClass);
        if (!hasBuildExpression && entityTypeName is not null && whereLambdas.Count > 0)
        {
            string lambdaText = CombinePredicates(whereLambdas);
            var methodSyntax = SyntaxFactory.ParseMemberDeclaration(
                $"    protected override System.Linq.Expressions.Expression<System.Func<{entityTypeName}, bool>> BuildExpression() => {lambdaText};\n");
            if (methodSyntax is not null)
            {
                updatedMembers.Add(methodSyntax);
            }
        }

        var updatedClass = currentClass.WithMembers(SyntaxFactory.List(updatedMembers));
        updatedClass = SpecificationSealedCodeFixProvider.AddSealedModifier(updatedClass);

        var newRoot = root.ReplaceNode(currentClass, updatedClass);
        newRoot = ReplaceArdalisUsing(newRoot);

        return document.WithSyntaxRoot(newRoot);
    }

    private static string CombinePredicates(List<LambdaExpressionSyntax> lambdas)
    {
        if (lambdas.Count == 1)
        {
            return lambdas[0].ToString();
        }

        string paramName = GetLambdaParameterName(lambdas[0]) ?? "x";
        var parts = new List<string>(lambdas.Count);
        foreach (var lambda in lambdas)
        {
            string currentParam = GetLambdaParameterName(lambda) ?? paramName;
            ExpressionSyntax bodyExpr = lambda.Body as ExpressionSyntax
                ?? SyntaxFactory.ParseExpression("true");

            if (currentParam != paramName)
            {
                bodyExpr = RewriteIdentifier(bodyExpr, currentParam, paramName);
            }

            parts.Add($"({bodyExpr})");
        }

        return $"{paramName} => {string.Join(" && ", parts)}";
    }

    private static string? GetLambdaParameterName(LambdaExpressionSyntax lambda) =>
        lambda switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.Text,
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1 } paren => paren.ParameterList.Parameters[0].Identifier.Text,
            _ => null
        };

    private static ExpressionSyntax RewriteIdentifier(ExpressionSyntax expr, string fromName, string toName)
    {
        var tokensToReplace = expr.DescendantTokens()
            .Where(t => t.IsKind(SyntaxKind.IdentifierToken) &&
                        t.Text == fromName &&
                        !(t.Parent is IdentifierNameSyntax idParent &&
                          idParent.Parent is MemberAccessExpressionSyntax ma &&
                          ma.Name == idParent))
            .ToList();

        return expr.ReplaceTokens(tokensToReplace, (orig, _) => SyntaxFactory.Identifier(orig.LeadingTrivia, toName, orig.TrailingTrivia));
    }

    private static SyntaxNode ReplaceArdalisUsing(SyntaxNode root)
    {
        var ardalisUsing = root.DescendantNodes()
            .OfType<UsingDirectiveSyntax>()
            .FirstOrDefault(static u => u.Name?.ToString() == "Ardalis.Specification");

        if (ardalisUsing is null)
        {
            return root;
        }

        bool alreadyHasTargetUsing = root.DescendantNodes()
            .OfType<UsingDirectiveSyntax>()
            .Any(static u => u.Name?.ToString() == "EricksonLopez.Specification");

        if (alreadyHasTargetUsing)
        {
            return root.RemoveNode(ardalisUsing, SyntaxRemoveOptions.KeepNoTrivia) ?? root;
        }

        var newUsing = ardalisUsing.WithName(
            SyntaxFactory.ParseName("EricksonLopez.Specification")
                .WithLeadingTrivia(ardalisUsing.Name!.GetLeadingTrivia())
                .WithTrailingTrivia(ardalisUsing.Name.GetTrailingTrivia()));
        return root.ReplaceNode(ardalisUsing, newUsing);
    }

    private static async Task<Document> MigrateNamespaceAsync(Document document, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        return root is null ? document : document.WithSyntaxRoot(ReplaceArdalisUsing(root));
    }
}
