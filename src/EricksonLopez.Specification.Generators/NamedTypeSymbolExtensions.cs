// Copyright © Erickson Lopez. MIT License.
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using EricksonLopez.Specification.Generators.Internal;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EricksonLopez.Specification.Generators;

internal static class NamedTypeSymbolExtensions
{
    internal static bool IsPartialAndChainPartial(this INamedTypeSymbol symbol, CancellationToken cancellationToken)
    {
        INamedTypeSymbol? current = symbol;
        while (current is not null)
        {
            if (!IsSingleTypePartial(current, cancellationToken))
            {
                return false;
            }

            current = current.ContainingType;
        }

        return true;
    }

    internal static bool IsPartial(this INamedTypeSymbol symbol) =>
        IsSingleTypePartial(symbol, CancellationToken.None);

    private static bool IsSingleTypePartial(INamedTypeSymbol symbol, CancellationToken cancellationToken)
    {
        if (symbol.DeclaringSyntaxReferences.Length == 0)
        {
            return false;
        }

        foreach (var reference in symbol.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax(cancellationToken) is TypeDeclarationSyntax typeDecl &&
                typeDecl.Modifiers.Any(static m => m.IsKind(SyntaxKind.PartialKeyword)))
            {
                continue;
            }

            return false;
        }

        return true;
    }

    internal static string GetTypeDeclarationName(this INamedTypeSymbol symbol)
    {
        if (symbol.TypeParameters.Length == 0)
        {
            return symbol.Name;
        }

        var sb = new StringBuilder(symbol.Name.Length + (symbol.TypeParameters.Length * 4));
        sb.Append(symbol.Name).Append('<');
        for (int i = 0; i < symbol.TypeParameters.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            sb.Append(symbol.TypeParameters[i].Name);
        }

        sb.Append('>');
        return sb.ToString();
    }

    internal static EquatableArray<ContainingTypeModel> GetContainingTypes(this INamedTypeSymbol symbol)
    {
        if (symbol.ContainingType is null)
        {
            return EquatableArray<ContainingTypeModel>.Empty;
        }

        var stack = new Stack<ContainingTypeModel>();
        var current = symbol.ContainingType;
        while (current is not null)
        {
            string keyword = current.TypeKind switch
            {
                TypeKind.Struct => current.IsRecord ? "record struct" : "struct",
                TypeKind.Interface => "interface",
                _ => current.IsRecord ? "record" : "class"
            };

            stack.Push(new ContainingTypeModel(keyword, current.GetTypeDeclarationName()));
            current = current.ContainingType;
        }

        var builder = ImmutableArray.CreateBuilder<ContainingTypeModel>(stack.Count);
        while (stack.Count > 0)
        {
            builder.Add(stack.Pop());
        }

        return new EquatableArray<ContainingTypeModel>(builder.ToImmutable());
    }

    internal static string GetCollisionFreeHintPrefix(this INamedTypeSymbol symbol)
    {
        var parts = new Stack<string>();
        INamedTypeSymbol? current = symbol;
        while (current is not null)
        {
            parts.Push(current.Arity > 0 ? $"{current.Name}_{current.Arity}" : current.Name);
            current = current.ContainingType;
        }

        if (!symbol.ContainingNamespace.IsGlobalNamespace)
        {
            parts.Push(symbol.ContainingNamespace.ToDisplayString());
        }

        return string.Join(".", parts);
    }

    internal static EquatableArray<string> GetOrderablePublicProperties(this INamedTypeSymbol entityType)
    {
        // Walk from base to derived so inherited properties appear deterministically before derived properties,
        // while deduplicating overridden/shadowed properties by name.
        var hierarchy = new Stack<INamedTypeSymbol>();
        INamedTypeSymbol? current = entityType;
        while (current is not null && current.SpecialType != SpecialType.System_Object)
        {
            hierarchy.Push(current);
            current = current.BaseType;
        }

        var seen = new HashSet<string>(System.StringComparer.Ordinal);
        var builder = ImmutableArray.CreateBuilder<string>();

        while (hierarchy.Count > 0)
        {
            var type = hierarchy.Pop();
            foreach (var member in type.GetMembers())
            {
                if (member is not IPropertySymbol prop)
                {
                    continue;
                }

                if (prop.IsStatic ||
                    prop.IsIndexer ||
                    prop.Parameters.Length > 0 ||
                    prop.DeclaredAccessibility != Accessibility.Public ||
                    prop.GetMethod is not { DeclaredAccessibility: Accessibility.Public } ||
                    prop.Type.IsRefLikeType ||
                    prop.Type.Kind is SymbolKind.PointerType or SymbolKind.FunctionPointerType)
                {
                    continue;
                }

                if (seen.Add(prop.Name))
                {
                    builder.Add(prop.Name);
                }
            }
        }

        return new EquatableArray<string>(builder.ToImmutable());
    }
}
