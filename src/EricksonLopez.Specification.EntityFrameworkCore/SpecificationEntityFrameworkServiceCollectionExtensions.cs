// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics.CodeAnalysis;
using EricksonLopez.Specification;
using EricksonLopez.Specification.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Provides extension methods for registering EF Core specification services and repositories in an <see cref="IServiceCollection"/>.
/// </summary>
public static class SpecificationEntityFrameworkServiceCollectionExtensions
{
    /// <summary>
    /// Registers generic <see cref="IReadRepository{T}"/> mapped to <see cref="EfReadRepository{T}"/>
    /// using <typeparamref name="TDbContext"/> as the default <see cref="DbContext"/>.
    /// </summary>
    /// <typeparam name="TDbContext">The concrete database context type.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The modified service collection.</returns>
    /// <remarks>
    /// Uses <c>TryAdd*</c> semantics so existing registrations are preserved: registers
    /// <see cref="ISpecificationEvaluator"/> as <c>Singleton</c>, and <typeparamref name="TDbContext"/> (mapped as <see cref="DbContext"/>)
    /// plus open generic <see cref="IReadRepository{T}"/> as <c>Scoped</c>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddSpecificationEntityFramework<TDbContext>(this IServiceCollection services)
        where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<ISpecificationEvaluator>(EfSpecificationEvaluator.Default);
        services.TryAddScoped<DbContext>(sp => sp.GetRequiredService<TDbContext>());
        services.TryAddScoped(typeof(IReadRepository<>), typeof(EfReadRepository<>));
        return services;
    }

    /// <summary>
    /// Registers generic <see cref="IReadRepository{T}"/> mapped to <see cref="EfReadRepository{T}"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The modified service collection.</returns>
    /// <remarks>
    /// Uses <c>TryAdd*</c> semantics so existing registrations are preserved: registers
    /// <see cref="ISpecificationEvaluator"/> as <c>Singleton</c> and open generic <see cref="IReadRepository{T}"/> as <c>Scoped</c>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddSpecificationEntityFramework(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<ISpecificationEvaluator>(EfSpecificationEvaluator.Default);
        services.TryAddScoped(typeof(IReadRepository<>), typeof(EfReadRepository<>));
        return services;
    }

    /// <summary>
    /// Registers strongly-typed <see cref="IReadRepository{TEntity}"/> backed by <see cref="EfReadRepository{TDbContext, TEntity}"/>.
    /// Safe for multi-<see cref="DbContext"/> applications because each entity repository binds explicitly to its owning <typeparamref name="TDbContext"/>.
    /// </summary>
    /// <typeparam name="TDbContext">The concrete database context type.</typeparam>
    /// <typeparam name="TEntity">The entity type.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The modified service collection.</returns>
    /// <remarks>
    /// Uses <c>TryAdd*</c> semantics so existing registrations are preserved: registers
    /// <see cref="ISpecificationEvaluator"/> as <c>Singleton</c> and <see cref="IReadRepository{TEntity}"/> as <c>Scoped</c>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddEfReadRepository<
        TDbContext,
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicConstructors |
            DynamicallyAccessedMemberTypes.NonPublicConstructors |
            DynamicallyAccessedMemberTypes.PublicFields |
            DynamicallyAccessedMemberTypes.NonPublicFields |
            DynamicallyAccessedMemberTypes.PublicProperties |
            DynamicallyAccessedMemberTypes.NonPublicProperties |
            DynamicallyAccessedMemberTypes.Interfaces)] TEntity>(this IServiceCollection services)
        where TDbContext : DbContext
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<ISpecificationEvaluator>(EfSpecificationEvaluator.Default);
        services.TryAddScoped<IReadRepository<TEntity>, EfReadRepository<TDbContext, TEntity>>();
        return services;
    }
}
