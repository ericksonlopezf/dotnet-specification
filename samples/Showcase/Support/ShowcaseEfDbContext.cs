// Copyright © Erickson Lopez. MIT License.
using EricksonLopez.Specification.Showcase.Domain;
using Microsoft.EntityFrameworkCore;

namespace EricksonLopez.Specification.Showcase.Support;

/// <summary>
/// Dedicated EF Core DbContext used by Showcase levels to demonstrate real relational and in-memory execution.
/// </summary>
public sealed class ShowcaseEfDbContext : DbContext
{
    /// <summary>
    /// Initializes a new instance of <see cref="ShowcaseEfDbContext"/>.
    /// </summary>
    /// <param name="options">Configured EF Core DbContext options.</param>
    public ShowcaseEfDbContext(DbContextOptions<ShowcaseEfDbContext> options)
        : base(options)
    {
    }

    /// <summary>Gets the customers set.</summary>
    public DbSet<Customer> Customers => Set<Customer>();

    /// <summary>Gets the orders set.</summary>
    public DbSet<Order> Orders => Set<Order>();

    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>(entity =>
        {
            entity.HasKey(static c => c.Id);
            entity.HasMany(static c => c.Orders)
                .WithOne()
                .HasForeignKey(static o => o.CustomerId);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasKey(static o => o.Id);
        });
    }
}
