// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace EricksonLopez.Specification.Analyzers;

/// <summary>
/// Detects infrastructure services (IServiceProvider, DbContext, repositories, HTTP clients, etc.)
/// injected into the constructor of a Specification subclass (SPEC008), while avoiding false positives
/// on pure domain entity types such as <c>Client</c> or <c>Store</c>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class InfrastructureInSpecAnalyzer : DiagnosticAnalyzer
{
    private static readonly ImmutableHashSet<string> KnownInfraTypeNames = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "ILogger",
        "HttpClient",
        "IHttpClientFactory",
        "IDbConnection",
        "DbConnection",
        "IDbTransaction",
        "DbTransaction",
        "DbContext",
        "IMongoCollection",
        "IMongoDatabase",
        "IMongoClient");

    private static readonly ImmutableArray<string> InterfaceInfraSuffixes = ImmutableArray.Create(
        "Repository",
        "Service",
        "Context",
        "Client",
        "Manager",
        "Provider",
        "Factory",
        "Sender",
        "Dispatcher",
        "Bus",
        "Store",
        "Cache",
        "Dao",
        "Gateway");

    // Concrete class suffixes that unambiguously denote services/infrastructure even as compound names.
    // Bare domain entity names ("Client", "Store", "Context") are NOT flagged on concrete domain classes.
    private static readonly ImmutableArray<string> ConcreteCompoundInfraSuffixes = ImmutableArray.Create(
        "Repository",
        "Service",
        "DbContext",
        "HttpClient",
        "ApiClient",
        "GrpcClient",
        "Manager",
        "Provider",
        "Factory",
        "Sender",
        "Dispatcher",
        "EventBus",
        "MessageBus",
        "Cache",
        "Dao");

    private static readonly ImmutableHashSet<string> KnownInfraNamespacePrefixes = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Microsoft.EntityFrameworkCore",
        "Microsoft.Extensions.Logging",
        "Microsoft.Extensions.DependencyInjection",
        "Microsoft.Extensions.Caching",
        "Microsoft.Extensions.Http",
        "System.Data",
        "System.Net.Http",
        "MongoDB.Driver",
        "Dapper");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(SpecificationDiagnosticDescriptors.InfrastructureServiceInSpecification);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
    }

    private static void AnalyzeNamedType(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (!type.InheritsFromSpecification())
        {
            return;
        }

        foreach (var ctor in type.Constructors)
        {
            if (ctor.IsImplicitlyDeclared)
            {
                continue;
            }

            foreach (var parameter in ctor.Parameters)
            {
                if (!IsInfrastructureType(parameter.Type) || parameter.Locations.Length == 0)
                {
                    continue;
                }

                context.ReportDiagnostic(Diagnostic.Create(
                    SpecificationDiagnosticDescriptors.InfrastructureServiceInSpecification,
                    parameter.Locations[0],
                    parameter.Name,
                    parameter.Type.Name,
                    type.Name));
            }
        }
    }

    private static bool IsInfrastructureType(ITypeSymbol typeSymbol)
    {
        if (typeSymbol.SpecialType != SpecialType.None ||
            typeSymbol.TypeKind is TypeKind.Enum or TypeKind.Struct)
        {
            return false;
        }

        var name = typeSymbol.Name;
        if (KnownInfraTypeNames.Contains(name))
        {
            return true;
        }

        var ns = typeSymbol.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        foreach (var infraNs in KnownInfraNamespacePrefixes)
        {
            if (ns.Equals(infraNs, StringComparison.Ordinal) ||
                ns.StartsWith(infraNs + ".", StringComparison.Ordinal))
            {
                return true;
            }
        }

        if (typeSymbol.TypeKind == TypeKind.Interface)
        {
            foreach (var suffix in InterfaceInfraSuffixes)
            {
                if (name.EndsWith(suffix, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }
        else if (typeSymbol.TypeKind == TypeKind.Class)
        {
            foreach (var suffix in ConcreteCompoundInfraSuffixes)
            {
                if (name.EndsWith(suffix, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            // Flag concrete "Client" / "Store" / "Context" ONLY if compound (e.g., "SmtpClient", "UserStore", "BillingContext")
            if ((name.Length > "Client".Length && name.EndsWith("Client", StringComparison.Ordinal)) ||
                (name.Length > "Store".Length && name.EndsWith("Store", StringComparison.Ordinal)) ||
                (name.Length > "Context".Length && name.EndsWith("Context", StringComparison.Ordinal)) ||
                (name.Length > "Bus".Length && name.EndsWith("Bus", StringComparison.Ordinal)))
            {
                return true;
            }
        }

        var current = typeSymbol as INamedTypeSymbol;
        while (current is not null)
        {
            if (current.Name == "DbContext" &&
                current.ContainingNamespace?.ToDisplayString() == "Microsoft.EntityFrameworkCore")
            {
                return true;
            }

            current = current.BaseType;
        }

        return false;
    }
}
