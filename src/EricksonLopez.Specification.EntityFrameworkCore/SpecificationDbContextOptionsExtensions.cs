// Copyright © Erickson Lopez. MIT License.
using System;
using EricksonLopez.Specification.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Microsoft.EntityFrameworkCore;

/// <summary>
/// Provides extension methods to enable EricksonLopez.Specification services in EF Core.
/// </summary>
public static class SpecificationDbContextOptionsExtensions
{
    /// <summary>
    /// Configures the <see cref="DbContext"/> to use EricksonLopez.Specification relational services,
    /// enabling SQL translation for <see cref="EricksonLopez.Specification.Spec.FullText"/> and
    /// <see cref="EricksonLopez.Specification.FullTextExtensions.MatchesFullText"/>.
    /// </summary>
    /// <param name="optionsBuilder">The builder being used to configure the context.</param>
    /// <returns>The options builder so that further configuration can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="optionsBuilder"/> is <see langword="null"/>.</exception>
    public static DbContextOptionsBuilder UseSpecification(this DbContextOptionsBuilder optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        var extension = optionsBuilder.Options.FindExtension<SpecificationDbContextOptionsExtension>()
            ?? new SpecificationDbContextOptionsExtension();

        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(extension);

        return optionsBuilder;
    }

    /// <summary>
    /// Configures the <see cref="DbContext"/> to use EricksonLopez.Specification relational services,
    /// enabling SQL translation for <see cref="EricksonLopez.Specification.Spec.FullText"/> and
    /// <see cref="EricksonLopez.Specification.FullTextExtensions.MatchesFullText"/>.
    /// </summary>
    /// <typeparam name="TContext">The context type being configured.</typeparam>
    /// <param name="optionsBuilder">The builder being used to configure the context.</param>
    /// <returns>The options builder so that further configuration can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="optionsBuilder"/> is <see langword="null"/>.</exception>
    public static DbContextOptionsBuilder<TContext> UseSpecification<TContext>(this DbContextOptionsBuilder<TContext> optionsBuilder)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        var extension = optionsBuilder.Options.FindExtension<SpecificationDbContextOptionsExtension>()
            ?? new SpecificationDbContextOptionsExtension();

        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(extension);

        return optionsBuilder;
    }
}
