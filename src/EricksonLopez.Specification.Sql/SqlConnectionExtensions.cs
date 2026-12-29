// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace EricksonLopez.Specification.Sql;

/// <summary>
/// Provides 100% Native AOT-safe ADO.NET execution extensions for <see cref="QuerySpec{T}"/>
/// using explicit <see cref="DbDataReader"/> materializer delegates without runtime reflection or IL generation.
/// </summary>
public static class SqlConnectionExtensions
{
    /// <summary>
    /// Executes the specification against a <see cref="DbConnection"/> and materializes matching rows via <paramref name="map"/>.
    /// </summary>
    /// <typeparam name="T">The entity or projection type.</typeparam>
    /// <param name="connection">The open database connection.</param>
    /// <param name="spec">The query specification to translate and execute.</param>
    /// <param name="translator">The SQL translator for <typeparamref name="T"/>.</param>
    /// <param name="dialect">The target SQL dialect.</param>
    /// <param name="map">The AOT-safe row materializer delegate.</param>
    /// <param name="transaction">An optional transaction to enlist the command in.</param>
    /// <param name="commandTimeout">An optional command timeout in seconds.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>A task containing the materialized list of matching rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/>, <paramref name="spec"/>, <paramref name="translator"/>, <paramref name="dialect"/>, or <paramref name="map"/> is <see langword="null"/>.</exception>
    public static async Task<IReadOnlyList<T>> QueryAsync<T>(
        this DbConnection connection,
        QuerySpec<T> spec,
        QuerySpecTranslator<T> translator,
        ISqlDialect dialect,
        Func<DbDataReader, T> map,
        DbTransaction? transaction = null,
        int? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(translator);
        ArgumentNullException.ThrowIfNull(dialect);
        ArgumentNullException.ThrowIfNull(map);

        var model = translator.Translate(spec);
        var query = dialect.Render(model);

        var command = CreateCommand(connection, query, transaction, commandTimeout);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                var results = new List<T>();
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    results.Add(map(reader));
                }

                return results;
            }
        }
    }

    /// <summary>
    /// Executes the specification against a <see cref="DbConnection"/> and materializes the first matching row, or default.
    /// </summary>
    /// <typeparam name="T">The entity or projection type.</typeparam>
    /// <param name="connection">The open database connection.</param>
    /// <param name="spec">The query specification to translate and execute.</param>
    /// <param name="translator">The SQL translator for <typeparamref name="T"/>.</param>
    /// <param name="dialect">The target SQL dialect.</param>
    /// <param name="map">The AOT-safe row materializer delegate.</param>
    /// <param name="transaction">An optional transaction to enlist the command in.</param>
    /// <param name="commandTimeout">An optional command timeout in seconds.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>A task containing the first matching row, or <see langword="default"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/>, <paramref name="spec"/>, <paramref name="translator"/>, <paramref name="dialect"/>, or <paramref name="map"/> is <see langword="null"/>.</exception>
    public static async Task<T?> QueryFirstOrDefaultAsync<T>(
        this DbConnection connection,
        QuerySpec<T> spec,
        QuerySpecTranslator<T> translator,
        ISqlDialect dialect,
        Func<DbDataReader, T> map,
        DbTransaction? transaction = null,
        int? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(translator);
        ArgumentNullException.ThrowIfNull(dialect);
        ArgumentNullException.ThrowIfNull(map);

        var limitedSpec = spec.TakeCount.HasValue ? spec : spec.Take(1);
        var model = translator.Translate(limitedSpec);
        var query = dialect.Render(model);

        var command = CreateCommand(connection, query, transaction, commandTimeout);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    return map(reader);
                }

                return default;
            }
        }
    }

    /// <summary>
    /// Executes a parameterized <c>COUNT</c> query for the specification against a <see cref="DbConnection"/> without reflection.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="connection">The open database connection.</param>
    /// <param name="spec">The query specification whose filter criteria are counted.</param>
    /// <param name="translator">The SQL translator for <typeparamref name="T"/>.</param>
    /// <param name="dialect">The target SQL dialect.</param>
    /// <param name="transaction">An optional transaction to enlist the command in.</param>
    /// <param name="commandTimeout">An optional command timeout in seconds.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>A task containing the total matching row count.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/>, <paramref name="spec"/>, <paramref name="translator"/>, or <paramref name="dialect"/> is <see langword="null"/>.</exception>
    public static async Task<int> CountAsync<T>(
        this DbConnection connection,
        QuerySpec<T> spec,
        QuerySpecTranslator<T> translator,
        ISqlDialect dialect,
        DbTransaction? transaction = null,
        int? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(translator);
        ArgumentNullException.ThrowIfNull(dialect);

        var countSpec = spec with
        {
            OrderClauses = [],
            SkipCount = null,
            TakeCount = null
        };

        var model = translator.Translate(countSpec) with { QueryType = SqlQueryType.Count };
        var query = dialect.Render(model);

        var command = CreateCommand(connection, query, transaction, commandTimeout);
        await using (command.ConfigureAwait(false))
        {
            var scalar = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return scalar is null or DBNull ? 0 : Convert.ToInt32(scalar, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Executes a parameterized existence check for the specification against a <see cref="DbConnection"/> without reflection.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="connection">The open database connection.</param>
    /// <param name="spec">The query specification whose filter criteria are evaluated.</param>
    /// <param name="translator">The SQL translator for <typeparamref name="T"/>.</param>
    /// <param name="dialect">The target SQL dialect.</param>
    /// <param name="transaction">An optional transaction to enlist the command in.</param>
    /// <param name="commandTimeout">An optional command timeout in seconds.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>A task returning <see langword="true"/> when at least one row matches; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/>, <paramref name="spec"/>, <paramref name="translator"/>, or <paramref name="dialect"/> is <see langword="null"/>.</exception>
    public static async Task<bool> AnyAsync<T>(
        this DbConnection connection,
        QuerySpec<T> spec,
        QuerySpecTranslator<T> translator,
        ISqlDialect dialect,
        DbTransaction? transaction = null,
        int? commandTimeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(translator);
        ArgumentNullException.ThrowIfNull(dialect);

        var existsSpec = spec with
        {
            OrderClauses = [],
            SkipCount = null,
            TakeCount = 1
        };

        var model = translator.Translate(existsSpec) with { QueryType = SqlQueryType.Exists };
        var query = dialect.Render(model);

        var command = CreateCommand(connection, query, transaction, commandTimeout);
        await using (command.ConfigureAwait(false))
        {
            var scalar = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return scalar is not (null or DBNull);
        }
    }

    private static DbCommand CreateCommand(
        DbConnection connection,
        SqlQuery query,
        DbTransaction? transaction,
        int? commandTimeout)
    {
        var command = connection.CreateCommand();
        command.CommandText = query.Sql;
        command.Transaction = transaction;
        if (commandTimeout.HasValue)
        {
            command.CommandTimeout = commandTimeout.Value;
        }

        foreach (var kvp in query.Parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = kvp.Key;
            parameter.Value = kvp.Value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }

        return command;
    }
}
