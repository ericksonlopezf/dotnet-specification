// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

namespace EricksonLopez.Specification.Showcase.Domain;

/// <summary>
/// Mock implementation of <see cref="IReadRepository{Customer}"/> for showcase execution.
/// </summary>
public sealed class MockCustomerRepository : IReadRepository<Customer>
{
    private static readonly List<Customer> _store =
    [
        new Customer { Name = "Alice",   IsActive = true,  TotalPurchases = 30, CreditLimit = 12_000m },
        new Customer { Name = "Bob",     IsActive = false, TotalPurchases = 2,  CreditLimit = 500m    },
        new Customer { Name = "Charlie", IsActive = true,  TotalPurchases = 15, CreditLimit = 6_000m  },
        new Customer { Name = "Diana",   IsActive = true,  TotalPurchases = 45, CreditLimit = 20_000m },
    ];

    private static IReadOnlyList<Customer> Filter(QuerySpec<Customer> spec)
    {
        return EricksonLopez.Specification.Linq.QuerySpecLinqExtensions.Apply(_store.AsQueryable(), spec).ToList();
    }

    /// <inheritdoc/>
    public Task<Customer?> FirstOrDefaultAsync(QuerySpec<Customer> specification, CancellationToken cancellationToken = default)
    {
        var results = Filter(specification);
        return Task.FromResult(results.Count > 0 ? results[0] : null);
    }

    /// <inheritdoc/>
    public Task<Customer?> SingleOrDefaultAsync(QuerySpec<Customer> specification, CancellationToken cancellationToken = default)
    {
        var results = Filter(specification);
        if (results.Count > 1) throw new InvalidOperationException("Sequence contains more than one element.");
        return Task.FromResult(results.Count > 0 ? results[0] : null);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<Customer>> ListAsync(QuerySpec<Customer> specification, CancellationToken cancellationToken = default)
        => Task.FromResult(Filter(specification));

    /// <inheritdoc/>
    public Task<int> CountAsync(QuerySpec<Customer> specification, CancellationToken cancellationToken = default)
    {
        var countSpec = specification with { OrderClauses = [], SkipCount = null, TakeCount = null };
        return Task.FromResult(Filter(countSpec).Count);
    }

    /// <inheritdoc/>
    public Task<bool> AnyAsync(QuerySpec<Customer> specification, CancellationToken cancellationToken = default)
    {
        var anySpec = specification with { OrderClauses = [], SkipCount = null, TakeCount = 1 };
        return Task.FromResult(Filter(anySpec).Count > 0);
    }

    /// <inheritdoc/>
    public Task<Customer?> GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default) where TId : notnull
    {
        if (id is Guid guidId)
            return Task.FromResult(_store.FirstOrDefault(c => c.Id == guidId));
        return Task.FromResult<Customer?>(null);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<TResult>> ListAsync<TResult>(
        QuerySpec<Customer, TResult> specification,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<TResult> projected = EricksonLopez.Specification.Linq.QuerySpecLinqExtensions.Apply(_store.AsQueryable(), specification).ToList();
        return Task.FromResult(projected);
    }
}
