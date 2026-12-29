// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Result;

namespace EricksonLopez.Specification.Result;

/// <summary>
/// Provides extension methods for <see cref="IReadRepository{T}"/> to execute specifications returning a <see cref="Result{T}"/>.
/// </summary>
public static class ReadRepositoryResultExtensions
{
    private const string SanitizedDatabaseErrorDescription =
        "An unexpected database error occurred while executing the specification.";

    /// <summary>
    /// Retrieves the first entity matching the specification, returning a result.
    /// Maps null results to a standard <c>NotFound</c> error.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="repository">The read repository.</param>
    /// <param name="specification">The query specification.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A result containing the matching entity, or a failure result if not found or an error occurs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repository"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Design", "CA1031:DoNotCatchGeneralExceptionTypes",
        Justification = "Repository boundary converts infrastructure failures into sanitized Database.Error Result failures while rethrowing cancellation, argument, disposal, and unsupported exceptions.")]
    public static async Task<Result<T>> FirstOrDefaultResultAsync<T>(
        this IReadRepository<T> repository,
        QuerySpec<T> specification,
        CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(specification);

        try
        {
            var result = await repository.FirstOrDefaultAsync(specification, cancellationToken).ConfigureAwait(false);
            return result is null
                ? EricksonLopez.Result.Result.Failure<T>(Error.NotFound($"{typeof(T).Name}.NotFound", $"No {typeof(T).Name} found matching the specification."))
                : EricksonLopez.Result.Result.Success(result);
        }
        catch (Exception ex) when (ShouldPropagateException(ex))
        {
            throw;
        }
        catch (Exception)
        {
            return EricksonLopez.Result.Result.Failure<T>(Error.Failure("Database.Error", SanitizedDatabaseErrorDescription));
        }
    }

    /// <summary>
    /// Retrieves all entities matching the specification, returning a result list.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="repository">The read repository.</param>
    /// <param name="specification">The query specification.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A result containing all matching entities, or a failure result if an error occurs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repository"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Design", "CA1031:DoNotCatchGeneralExceptionTypes",
        Justification = "Repository boundary converts infrastructure failures into sanitized Database.Error Result failures while rethrowing cancellation, argument, disposal, and unsupported exceptions.")]
    public static async Task<Result<IReadOnlyList<T>>> ListResultAsync<T>(
        this IReadRepository<T> repository,
        QuerySpec<T> specification,
        CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(specification);

        try
        {
            var result = await repository.ListAsync(specification, cancellationToken).ConfigureAwait(false);
            return EricksonLopez.Result.Result.Success(result);
        }
        catch (Exception ex) when (ShouldPropagateException(ex))
        {
            throw;
        }
        catch (Exception)
        {
            return EricksonLopez.Result.Result.Failure<IReadOnlyList<T>>(Error.Failure("Database.Error", SanitizedDatabaseErrorDescription));
        }
    }

    /// <summary>
    /// Retrieves all projected values matching the specification, returning a result list.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="repository">The read repository.</param>
    /// <param name="specification">The projected query specification.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A result containing all matching projected items, or a failure result if an error occurs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repository"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Design", "CA1031:DoNotCatchGeneralExceptionTypes",
        Justification = "Repository boundary converts infrastructure failures into sanitized Database.Error Result failures while rethrowing cancellation, argument, disposal, and unsupported exceptions.")]
    public static async Task<Result<IReadOnlyList<TResult>>> ListResultAsync<T, TResult>(
        this IReadRepository<T> repository,
        QuerySpec<T, TResult> specification,
        CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(specification);

        try
        {
            var result = await repository.ListAsync(specification, cancellationToken).ConfigureAwait(false);
            return EricksonLopez.Result.Result.Success(result);
        }
        catch (Exception ex) when (ShouldPropagateException(ex))
        {
            throw;
        }
        catch (Exception)
        {
            return EricksonLopez.Result.Result.Failure<IReadOnlyList<TResult>>(Error.Failure("Database.Error", SanitizedDatabaseErrorDescription));
        }
    }

    /// <summary>
    /// Retrieves the single entity matching the specification, returning a result.
    /// Maps zero matches to <c>NotFound</c>, and more than one match deterministically to a <c>Conflict</c> error
    /// without misclassifying general <see cref="InvalidOperationException"/> infrastructure failures.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="repository">The read repository.</param>
    /// <param name="specification">The query specification.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A result containing the matching entity, or a failure result if not found, multiple entities match, or an error occurs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repository"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Design", "CA1031:DoNotCatchGeneralExceptionTypes",
        Justification = "Repository boundary converts infrastructure failures into sanitized Database.Error Result failures while rethrowing cancellation, argument, disposal, and unsupported exceptions.")]
    public static async Task<Result<T>> SingleOrDefaultResultAsync<T>(
        this IReadRepository<T> repository,
        QuerySpec<T> specification,
        CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(specification);

        var probeSpec = specification.TakeCount.HasValue && specification.TakeCount.Value <= 2
            ? specification
            : specification.Take(2);

        try
        {
            var items = await repository.ListAsync(probeSpec, cancellationToken).ConfigureAwait(false);
            return items.Count switch
            {
                0 => EricksonLopez.Result.Result.Failure<T>(Error.NotFound($"{typeof(T).Name}.NotFound", $"No {typeof(T).Name} found matching the specification.")),
                1 => EricksonLopez.Result.Result.Success(items[0]),
                _ => EricksonLopez.Result.Result.Failure<T>(Error.Conflict("Database.MultipleMatches", "Multiple entities found matching the specification."))
            };
        }
        catch (Exception ex) when (ShouldPropagateException(ex))
        {
            throw;
        }
        catch (Exception)
        {
            return EricksonLopez.Result.Result.Failure<T>(Error.Failure("Database.Error", SanitizedDatabaseErrorDescription));
        }
    }

    /// <summary>
    /// Retrieves an entity by its identifier, returning a result.
    /// Maps null results to a standard <c>NotFound</c> error.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <typeparam name="TId">The type of the identifier.</typeparam>
    /// <param name="repository">The read repository.</param>
    /// <param name="id">The entity identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A result containing the entity with the specified identifier, or a failure result if not found or an error occurs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repository"/> or <paramref name="id"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Design", "CA1031:DoNotCatchGeneralExceptionTypes",
        Justification = "Repository boundary converts infrastructure failures into sanitized Database.Error Result failures while rethrowing cancellation, argument, disposal, and unsupported exceptions.")]
    public static async Task<Result<T>> GetByIdResultAsync<T, TId>(
        this IReadRepository<T> repository,
        TId id,
        CancellationToken cancellationToken = default)
        where T : class
        where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(id);

        try
        {
            var result = await repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
            return result is null
                ? EricksonLopez.Result.Result.Failure<T>(Error.NotFound($"{typeof(T).Name}.NotFound", $"No {typeof(T).Name} found with ID {id}."))
                : EricksonLopez.Result.Result.Success(result);
        }
        catch (Exception ex) when (ShouldPropagateException(ex))
        {
            throw;
        }
        catch (Exception)
        {
            return EricksonLopez.Result.Result.Failure<T>(Error.Failure("Database.Error", SanitizedDatabaseErrorDescription));
        }
    }

    /// <summary>
    /// Counts the entities matching the specification, returning a result.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="repository">The read repository.</param>
    /// <param name="specification">The query specification.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A result containing the count of matching entities, or a failure result if an error occurs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repository"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Design", "CA1031:DoNotCatchGeneralExceptionTypes",
        Justification = "Repository boundary converts infrastructure failures into sanitized Database.Error Result failures while rethrowing cancellation, argument, disposal, and unsupported exceptions.")]
    public static async Task<Result<int>> CountResultAsync<T>(
        this IReadRepository<T> repository,
        QuerySpec<T> specification,
        CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(specification);

        try
        {
            var count = await repository.CountAsync(specification, cancellationToken).ConfigureAwait(false);
            return EricksonLopez.Result.Result.Success(count);
        }
        catch (Exception ex) when (ShouldPropagateException(ex))
        {
            throw;
        }
        catch (Exception)
        {
            return EricksonLopez.Result.Result.Failure<int>(Error.Failure("Database.Error", SanitizedDatabaseErrorDescription));
        }
    }

    /// <summary>
    /// Determines whether any entity matches the specification, returning a result.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="repository">The read repository.</param>
    /// <param name="specification">The query specification.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A result containing <see langword="true"/> if at least one entity matches; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repository"/> or <paramref name="specification"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Design", "CA1031:DoNotCatchGeneralExceptionTypes",
        Justification = "Repository boundary converts infrastructure failures into sanitized Database.Error Result failures while rethrowing cancellation, argument, disposal, and unsupported exceptions.")]
    public static async Task<Result<bool>> AnyResultAsync<T>(
        this IReadRepository<T> repository,
        QuerySpec<T> specification,
        CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(specification);

        try
        {
            var exists = await repository.AnyAsync(specification, cancellationToken).ConfigureAwait(false);
            return EricksonLopez.Result.Result.Success(exists);
        }
        catch (Exception ex) when (ShouldPropagateException(ex))
        {
            throw;
        }
        catch (Exception)
        {
            return EricksonLopez.Result.Result.Failure<bool>(Error.Failure("Database.Error", SanitizedDatabaseErrorDescription));
        }
    }

    private static bool ShouldPropagateException(Exception ex) =>
        ex is OperationCanceledException or ArgumentException or NotSupportedException or ObjectDisposedException;
}
