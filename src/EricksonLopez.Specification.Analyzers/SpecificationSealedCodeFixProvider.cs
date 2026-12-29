// Copyright © Erickson Lopez. MIT License.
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
/// Provides a code fix for SPEC001: seals concrete specification classes while preserving trivia and <c>partial</c> ordering.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(SpecificationSealedCodeFixProvider)), Shared]
public sealed class SpecificationSealedCodeFixProvider : CodeFixProvider
{
    /// <inheritdoc/>
    public override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.SpecificationShouldBeSealedOrAbstract.Id);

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
        if (declaration is null)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Make specification sealed",
                createChangedDocument: c => MakeSealedAsync(context.Document, declaration, c),
                equivalenceKey: nameof(SpecificationSealedCodeFixProvider)),
            diagnostic);
    }

    internal static ClassDeclarationSyntax AddSealedModifier(ClassDeclarationSyntax classDeclaration)
    {
        if (classDeclaration.Modifiers.Any(static m => m.IsKind(SyntaxKind.SealedKeyword) || m.IsKind(SyntaxKind.AbstractKeyword)))
        {
            return classDeclaration;
        }

        if (classDeclaration.Modifiers.Count == 0)
        {
            var leadingTrivia = classDeclaration.Keyword.LeadingTrivia;
            var sealedToken = SyntaxFactory.Token(leadingTrivia, SyntaxKind.SealedKeyword, SyntaxFactory.TriviaList(SyntaxFactory.Space));
            var cleanKeyword = classDeclaration.Keyword.WithLeadingTrivia(SyntaxTriviaList.Empty);
            return classDeclaration
                .WithKeyword(cleanKeyword)
                .WithModifiers(SyntaxFactory.TokenList(sealedToken));
        }

        int partialIndex = -1;
        for (int i = 0; i < classDeclaration.Modifiers.Count; i++)
        {
            if (classDeclaration.Modifiers[i].IsKind(SyntaxKind.PartialKeyword))
            {
                partialIndex = i;
                break;
            }
        }

        if (partialIndex > 0)
        {
            var sealedToken = SyntaxFactory.Token(SyntaxTriviaList.Empty, SyntaxKind.SealedKeyword, SyntaxFactory.TriviaList(SyntaxFactory.Space));
            return classDeclaration.WithModifiers(classDeclaration.Modifiers.Insert(partialIndex, sealedToken));
        }

        if (partialIndex == 0)
        {
            var firstModifier = classDeclaration.Modifiers[0];
            var sealedToken = SyntaxFactory.Token(firstModifier.LeadingTrivia, SyntaxKind.SealedKeyword, SyntaxFactory.TriviaList(SyntaxFactory.Space));
            var updatedFirst = firstModifier.WithLeadingTrivia(SyntaxTriviaList.Empty);
            var updatedModifiers = classDeclaration.Modifiers.Replace(firstModifier, updatedFirst).Insert(0, sealedToken);
            return classDeclaration.WithModifiers(updatedModifiers);
        }

        var appendedSealed = SyntaxFactory.Token(SyntaxTriviaList.Empty, SyntaxKind.SealedKeyword, SyntaxFactory.TriviaList(SyntaxFactory.Space));
        return classDeclaration.WithModifiers(classDeclaration.Modifiers.Add(appendedSealed));
    }

    private static async Task<Document> MakeSealedAsync(
        Document document,
        ClassDeclarationSyntax classDeclaration,
        CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var newClassDeclaration = AddSealedModifier(classDeclaration);
        var newRoot = root.ReplaceNode(classDeclaration, newClassDeclaration);
        return document.WithSyntaxRoot(newRoot);
    }
}
