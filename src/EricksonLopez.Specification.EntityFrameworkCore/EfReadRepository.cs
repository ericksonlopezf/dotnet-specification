// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace EricksonLopez.Specification.EntityFrameworkCore;

/// <summary>
/// Provides an Entity Framework Core implementation of <see cref="IReadRepository{T}"/> for a specific <typeparamref name="TDbContext"/>.
/// </summary>
/// <typeparam name="TDbContext">The concrete database context type.</typeparam>
/// <typeparam name="TEntity">The entity type.</typeparam>
/// <remarks>
/// All read queries execute with change tracking disabled (<c>AsNoTracking</c>).
/// </remarks>
public class EfReadRepository<
    TDbContext,
    [DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicConstructors |
        DynamicallyAccessedMemberTypes.NonPublicConstructors |
        DynamicallyAccessedMemberTypes.PublicFields |
        DynamicallyAccessedMemberTypes.NonPublicFields |
        DynamicallyAccessedMemberTypes.PublicProperties |
        DynamicallyAccessedMemberTypes.NonPublicProperties |
        DynamicallyAccessedMemberTypes.Interfaces)] TEntity> : IReadRepository<TEntity>
    where TDbContext : DbContext
    where TEntity : class
{
    private readonly TDbContext _dbContext;
    private readonly ISpecificationEvaluator _evaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="EfReadRepository{TDbContext, TEntity}"/> class.
    /// </summary>
    /// <param name="dbContext">The database context.</param>
    /// <param name="evaluator">The optional specification evaluator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="dbContext"/> is <see langword="null"/>.</exception>
    public EfReadRepository(TDbContext dbContext, ISpecificationEvaluator? evaluator = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _evaluator = evaluator ?? EfSpecificationEvaluator.Default;
    }

    /// <summary>
    /// Gets the entity set for <typeparamref name="TEntity"/>.
    /// </summary>
    protected DbSet<TEntity> DbSet => _dbContext.Set<TEntity>();

    /// <summary>
    /// Retrieves an entity by its single-column primary key identifier without change tracking.
    /// </summary>
    /// <typeparam name="TId">The primary key identifier type.</typeparam>
    /// <param name="id">The primary key value of the entity to retrieve.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests during the asynchronous operation.</param>
    /// <returns>
    /// A task representing the asynchronous operation. The task result contains the matching entity, or <see langword="null"/> if not found.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not compatible with the CLR type of the entity's primary key.</exception>
    /// <exception cref="InvalidOperationException"><typeparamref name="TEntity"/> is not registered in <typeparamref name="TDbContext"/> or does not define a primary key.</exception>
    /// <exception cref="NotSupportedException"><typeparamref name="TEntity"/> defines a composite or shadow primary key.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public virtual async Task<TEntity?> GetByIdAsync<TId>(
        TId id,
        CancellationToken cancellationToken = default) where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(id);
        cancellationToken.ThrowIfCancellationRequested();

        var entityType = _dbContext.Model.FindEntityType(typeof(TEntity))
            ?? throw new InvalidOperationException($"Entity type '{typeof(TEntity).Name}' is not registered in '{typeof(TDbContext).Name}'.");

        var primaryKey = entityType.FindPrimaryKey()
            ?? throw new InvalidOperationException($"Entity type '{typeof(TEntity).Name}' does not define a primary key.");

        if (primaryKey.Properties.Count != 1)
        {
            throw new NotSupportedException(
                $"Composite primary keys on '{typeof(TEntity).Name}' are not supported by GetByIdAsync. Use FirstOrDefaultAsync with a QuerySpec instead.");
        }

        var pkProperty = primaryKey.Properties[0];
        if (pkProperty.PropertyInfo is null)
        {
            throw new NotSupportedException(
                $"Shadow primary key '{pkProperty.Name}' on '{typeof(TEntity).Name}' is not supported by AOT-safe GetByIdAsync.");
        }

        var keyClrType = pkProperty.ClrType;
        var underlyingKeyType = Nullable.GetUnderlyingType(keyClrType) ?? keyClrType;
        if (!underlyingKeyType.IsInstanceOfType(id))
        {
            throw new ArgumentException(
                $"Identifier of type '{typeof(TId).Name}' is not compatible with primary key '{pkProperty.Name}' of type '{keyClrType.Name}'.",
                nameof(id));
        }

        var parameter = Expression.Parameter(typeof(TEntity), "e");
        var memberAccess = Expression.Property(parameter, pkProperty.PropertyInfo);
        var idConstant = Expression.Constant(id, keyClrType);
        var equals = Expression.Equal(memberAccess, idConstant);
        var predicate = Expression.Lambda<Func<TEntity, bool>>(equals, parameter);

        return await DbSet.AsNoTracking()
            .FirstOrDefaultAsync(predicate, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<TEntity?> FirstOrDefaultAsync(
        QuerySpec<TEntity> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return await _evaluator.GetQuery(DbSet.AsNoTracking(), specification)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<TEntity>> ListAsync(
        QuerySpec<TEntity> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return ToListNoSyncContextAsync(_evaluator.GetQuery(DbSet.AsNoTracking(), specification), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<int> CountAsync(
        QuerySpec<TEntity> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);
        var criteriaOnly = StripPaginationAndOrdering(specification);
        return await _evaluator.GetQuery(DbSet.AsNoTracking(), criteriaOnly)
            .CountAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> AnyAsync(
        QuerySpec<TEntity> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);
        var criteriaOnly = StripPaginationAndOrdering(specification);
        return await _evaluator.GetQuery(DbSet.AsNoTracking(), criteriaOnly)
            .AnyAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<TEntity?> SingleOrDefaultAsync(
        QuerySpec<TEntity> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return await _evaluator.GetQuery(DbSet.AsNoTracking(), specification)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<TResult>> ListAsync<TResult>(
        QuerySpec<TEntity, TResult> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return ToListNoSyncContextAsync(_evaluator.GetQuery(DbSet.AsNoTracking(), specification), cancellationToken);
    }

    private static async Task<IReadOnlyList<TItem>> ToListNoSyncContextAsync<TItem>(
        IQueryable<TItem> query,
        CancellationToken cancellationToken)
    {
        var results = new List<TItem>();
        await foreach (var item in query.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            results.Add(item);
        }

        return results;
    }

    private static QuerySpec<TEntity> StripPaginationAndOrdering(QuerySpec<TEntity> specification) =>
        specification with
        {
            OrderClauses = [],
            SkipCount = null,
            TakeCount = null,
            Cursor = null
        };
}
