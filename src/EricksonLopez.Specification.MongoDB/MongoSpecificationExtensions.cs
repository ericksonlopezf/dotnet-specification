// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;

namespace EricksonLopez.Specification.MongoDB;

/// <summary>
/// Provides extension methods for executing specifications against MongoDB collections.
/// </summary>
public static class MongoSpecificationExtensions
{
    /// <summary>
    /// Finds documents matching the specified specification asynchronously.
    /// </summary>
    /// <typeparam name="TDocument">The document type.</typeparam>
    /// <param name="collection">The Mongo collection.</param>
    /// <param name="specification">The query specification.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A list of matching documents.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="specification"/> has <see cref="QuerySpec{T}.IsDistinct"/> enabled.</exception>
    public static async Task<List<TDocument>> FindAsync<TDocument>(
        this IMongoCollection<TDocument> collection,
        QuerySpec<TDocument> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(specification);

        var findFluent = collection.Find(specification);

        using var cursor = await findFluent.ToCursorAsync(cancellationToken).ConfigureAwait(false);
        return await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Finds the first document matching the specified specification, or returns default if none match.
    /// </summary>
    /// <typeparam name="TDocument">The document type.</typeparam>
    /// <param name="collection">The Mongo collection.</param>
    /// <param name="specification">The query specification.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The matching document, or <see langword="default"/> if not found.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="specification"/> has <see cref="QuerySpec{T}.IsDistinct"/> enabled.</exception>
    public static async Task<TDocument?> FirstOrDefaultAsync<TDocument>(
        this IMongoCollection<TDocument> collection,
        QuerySpec<TDocument> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(specification);

        var effectiveSpec = specification.TakeCount.HasValue ? specification : specification.Take(1);
        var findFluent = collection.Find(effectiveSpec);

        return await findFluent.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Counts documents matching the specified specification's filter criteria asynchronously.
    /// </summary>
    /// <typeparam name="TDocument">The document type.</typeparam>
    /// <param name="collection">The Mongo collection.</param>
    /// <param name="specification">The query specification.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The total count of matching documents.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException"><paramref name="specification"/> has <see cref="QuerySpec{T}.IsDistinct"/> enabled.</exception>
    public static async Task<long> CountDocumentsAsync<TDocument>(
        this IMongoCollection<TDocument> collection,
        QuerySpec<TDocument> specification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(specification);

        if (specification.IsDistinct)
        {
            throw new NotSupportedException(
                "Distinct document counts are not supported by MongoDB CountDocumentsAsync. Use an aggregation pipeline instead.");
        }

        var filter = MongoSpecificationEvaluator.GetCriteriaOnlyFilter(specification);
        CountOptions? options = string.IsNullOrWhiteSpace(specification.Tag)
            ? null
            : new CountOptions { Comment = specification.Tag };

        return await collection.CountDocumentsAsync(filter, options, cancellationToken).ConfigureAwait(false);
    }
}
