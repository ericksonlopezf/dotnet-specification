// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.DapperExtensions.UnitOfWork;
using EricksonLopez.Specification.Dapper;
using EricksonLopez.Specification.Sql;

namespace EricksonLopez.Specification.DapperExtensions;

/// <summary>
/// Provides extension methods for evaluating <see cref="QuerySpec{T}"/> against canonical
/// <see cref="IUnitOfWork"/> transactions within the <c>EricksonLopez.DapperExtensions</c> ecosystem.
/// </summary>
public static class SpecificationDapperExtensions
{
    /// <summary>
    /// Executes the specification against the connection and transaction managed by the <see cref="IUnitOfWork"/> and returns all matching entities.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="unitOfWork">The active unit of work.</param>
    /// <param name="spec">The query specification.</param>
    /// <param name="translator">The translator for mapping the specification to SQL.</param>
    /// <param name="dialect">The SQL dialect to use for rendering.</param>
    /// <param name="commandTimeout">An optional command timeout in seconds.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation with matching entities.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfWork"/>, <paramref name="spec"/>, <paramref name="translator"/>, or <paramref name="dialect"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The UnitOfWork has no active transaction or associated connection.</exception>
    public static Task<IEnumerable<T>> QueryAsync<T>(
        this IUnitOfWork unitOfWork,
        QuerySpec<T> spec,
        QuerySpecTranslator<T> translator,
        ISqlDialect dialect,
        int? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        var (connection, transaction) = ResolveConnectionAndTransaction(unitOfWork, spec, translator, dialect);
        return connection.QueryAsync(spec, translator, dialect, transaction, commandTimeout, cancellationToken);
    }

    /// <summary>
    /// Executes the specification against the <see cref="IUnitOfWork"/> and returns the first matching entity or default.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="unitOfWork">The active unit of work.</param>
    /// <param name="spec">The query specification.</param>
    /// <param name="translator">The translator for mapping the specification to SQL.</param>
    /// <param name="dialect">The SQL dialect to use for rendering.</param>
    /// <param name="commandTimeout">An optional command timeout in seconds.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation with the entity or default.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfWork"/>, <paramref name="spec"/>, <paramref name="translator"/>, or <paramref name="dialect"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The UnitOfWork has no active transaction or associated connection.</exception>
    public static Task<T?> QueryFirstOrDefaultAsync<T>(
        this IUnitOfWork unitOfWork,
        QuerySpec<T> spec,
        QuerySpecTranslator<T> translator,
        ISqlDialect dialect,
        int? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        var (connection, transaction) = ResolveConnectionAndTransaction(unitOfWork, spec, translator, dialect);
        return connection.QueryFirstOrDefaultAsync(spec, translator, dialect, transaction, commandTimeout, cancellationToken);
    }

    /// <summary>
    /// Executes the specification against the <see cref="IUnitOfWork"/> and returns the single matching entity or default;
    /// throws <see cref="InvalidOperationException"/> if more than one entity matches.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="unitOfWork">The active unit of work.</param>
    /// <param name="spec">The query specification.</param>
    /// <param name="translator">The translator for mapping the specification to SQL.</param>
    /// <param name="dialect">The SQL dialect to use for rendering.</param>
    /// <param name="commandTimeout">An optional command timeout in seconds.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation with the single entity or default.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfWork"/>, <paramref name="spec"/>, <paramref name="translator"/>, or <paramref name="dialect"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The UnitOfWork has no active transaction/connection, or more than one entity matches.</exception>
    public static Task<T?> QuerySingleOrDefaultAsync<T>(
        this IUnitOfWork unitOfWork,
        QuerySpec<T> spec,
        QuerySpecTranslator<T> translator,
        ISqlDialect dialect,
        int? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        var (connection, transaction) = ResolveConnectionAndTransaction(unitOfWork, spec, translator, dialect);
        return connection.QuerySingleOrDefaultAsync(spec, translator, dialect, transaction, commandTimeout, cancellationToken);
    }

    /// <summary>
    /// Counts the number of entities matching the specification using the <see cref="IUnitOfWork"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="unitOfWork">The active unit of work.</param>
    /// <param name="spec">The query specification.</param>
    /// <param name="translator">The translator for mapping the specification to SQL.</param>
    /// <param name="dialect">The SQL dialect to use for rendering.</param>
    /// <param name="commandTimeout">An optional command timeout in seconds.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the count of matching entities.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfWork"/>, <paramref name="spec"/>, <paramref name="translator"/>, or <paramref name="dialect"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The UnitOfWork has no active transaction or associated connection.</exception>
    public static Task<int> CountAsync<T>(
        this IUnitOfWork unitOfWork,
        QuerySpec<T> spec,
        QuerySpecTranslator<T> translator,
        ISqlDialect dialect,
        int? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        var (connection, transaction) = ResolveConnectionAndTransaction(unitOfWork, spec, translator, dialect);
        return connection.CountAsync(spec, translator, dialect, transaction, commandTimeout, cancellationToken);
    }

    /// <summary>
    /// Determines whether any entity matches the specification using the <see cref="IUnitOfWork"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="unitOfWork">The active unit of work.</param>
    /// <param name="spec">The query specification.</param>
    /// <param name="translator">The translator for mapping the specification to SQL.</param>
    /// <param name="dialect">The SQL dialect to use for rendering.</param>
    /// <param name="commandTimeout">An optional command timeout in seconds.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task returning <see langword="true"/> if at least one entity matches; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfWork"/>, <paramref name="spec"/>, <paramref name="translator"/>, or <paramref name="dialect"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The UnitOfWork has no active transaction or associated connection.</exception>
    public static Task<bool> AnyAsync<T>(
        this IUnitOfWork unitOfWork,
        QuerySpec<T> spec,
        QuerySpecTranslator<T> translator,
        ISqlDialect dialect,
        int? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        var (connection, transaction) = ResolveConnectionAndTransaction(unitOfWork, spec, translator, dialect);
        return connection.AnyAsync(spec, translator, dialect, transaction, commandTimeout, cancellationToken);
    }

    private static (IDbConnection Connection, IDbTransaction Transaction) ResolveConnectionAndTransaction<T>(
        IUnitOfWork unitOfWork,
        QuerySpec<T> spec,
        QuerySpecTranslator<T> translator,
        ISqlDialect dialect)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(translator);
        ArgumentNullException.ThrowIfNull(dialect);

        var transaction = unitOfWork.Transaction
            ?? throw new InvalidOperationException("The UnitOfWork has no active transaction.");

        var connection = transaction.Connection
            ?? throw new InvalidOperationException("The UnitOfWork transaction has no associated connection.");

        return (connection, transaction);
    }
}
