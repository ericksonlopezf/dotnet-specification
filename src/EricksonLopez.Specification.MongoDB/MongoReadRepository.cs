// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;

namespace EricksonLopez.Specification.MongoDB;

/// <summary>
/// Provides a specification-driven asynchronous <see cref="IReadRepository{T}"/> implementation for MongoDB collections.
/// </summary>
/// <typeparam name="TDocument">The document type.</typeparam>
public class MongoReadRepository<TDocument> : IReadRepository<TDocument>
    where TDocument : class
{
    private readonly IMongoCollection<TDocument> _collection;

    /// <summary>
    /// Initializes a new instance of the <see cref="MongoReadRepository{TDocument}"/> class.
    /// </summary>
    /// <param name="collection">The Mongo collection instance.</param>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> is <see langword="null"/>.</exception>
    public MongoReadRepository(IMongoCollection<TDocument> collection)
    {
        ArgumentNullException.ThrowIfNull(collection);
        _collection = collection;
    }

    /// <summary>
    /// Retrieves a document by matching its <c>_id</c> field against <paramref name="id"/>.
    /// </summary>
    /// <typeparam name="TId">The identifier type.</typeparam>
    /// <param name="id">The document identifier.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests during the asynchronous operation.</param>
    /// <returns>
    /// A task representing the asynchronous operation. The task result contains the matching document, or <see langword="null"/> if not found.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public virtual async Task<TDocument?> GetByIdAsync<TId>(
        TId id,
        CancellationToken cancellationToken = default) where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(id);
        cancellationToken.ThrowIfCancellationRequested();

        var filter = Builders<TDocument>.Filter.Eq("_id", id);
        return await _collection.Find(filter)
            .Limit(1)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public virtual async Task<IReadOnlyList<TDocument>> ListAsync(
        QuerySpec<TDocument> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return await _collection.FindAsync(specification, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="specification"/> does not define a <see cref="QuerySpec{T, TResult}.Selector"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="specification"/> has <see cref="QuerySpec{T, TResult}.IsDistinct"/> enabled, which is not supported by MongoDB Find pipelines.</exception>
    public virtual async Task<IReadOnlyList<TResult>> ListAsync<TResult>(
        QuerySpec<TDocument, TResult> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);
        if (specification.Selector is null)
        {
            throw new InvalidOperationException("Projected QuerySpec<TDocument, TResult>.Selector must not be null.");
        }

        if (specification.IsDistinct)
        {
            throw new NotSupportedException(
                "Distinct projected queries are not supported by MongoDB Find pipelines. Use IMongoCollection.DistinctAsync or Aggregate instead.");
        }

        var unprojectedSpec = new QuerySpec<TDocument>
        {
            Criteria = specification.Criteria,
            OrderClauses = specification.OrderClauses,
            SkipCount = specification.SkipCount,
            TakeCount = specification.TakeCount,
            Cursor = specification.Cursor,
            Tag = specification.Tag
        };

        var projectedFluent = _collection
            .Find(unprojectedSpec)
            .Project(Builders<TDocument>.Projection.Expression(specification.Selector));

        using var cursor = await projectedFluent.ToCursorAsync(cancellationToken).ConfigureAwait(false);
        return await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public virtual Task<TDocument?> FirstOrDefaultAsync(
        QuerySpec<TDocument> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return _collection.FirstOrDefaultAsync(specification, cancellationToken);
    }

    /// <inheritdoc/>
    public virtual async Task<TDocument?> SingleOrDefaultAsync(
        QuerySpec<TDocument> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);

        var limitedSpec = specification.TakeCount.HasValue && specification.TakeCount.Value <= 2
            ? specification
            : specification.Take(2);

        var matches = await _collection.FindAsync(limitedSpec, cancellationToken).ConfigureAwait(false);
        return matches.Count switch
        {
            0 => null,
            1 => matches[0],
            _ => throw new InvalidOperationException("Sequence contains more than one matching element.")
        };
    }

    /// <inheritdoc/>
    public virtual async Task<int> CountAsync(
        QuerySpec<TDocument> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);
        var count = await _collection.CountDocumentsAsync(specification, cancellationToken).ConfigureAwait(false);
        return checked((int)count);
    }

    /// <summary>
    /// Calculates the 64-bit number of documents matching the specified query specification.
    /// </summary>
    /// <param name="specification">The query specification.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The 64-bit count of matching documents.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    public virtual Task<long> LongCountAsync(
        QuerySpec<TDocument> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return _collection.CountDocumentsAsync(specification, cancellationToken);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="specification"/> has <see cref="QuerySpec{T}.IsDistinct"/> enabled, which is not supported by MongoDB <c>CountDocumentsAsync</c>.</exception>
    public virtual async Task<bool> AnyAsync(
        QuerySpec<TDocument> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);

        if (specification.IsDistinct)
        {
            throw new NotSupportedException(
                "Distinct existence checks are not supported by MongoDB CountDocumentsAsync.");
        }

        var filter = MongoSpecificationEvaluator.GetCriteriaOnlyFilter(specification);
        var options = new CountOptions
        {
            Limit = 1,
            Comment = string.IsNullOrWhiteSpace(specification.Tag) ? null : specification.Tag
        };

        var count = await _collection.CountDocumentsAsync(filter, options, cancellationToken).ConfigureAwait(false);
        return count > 0;
    }
}
