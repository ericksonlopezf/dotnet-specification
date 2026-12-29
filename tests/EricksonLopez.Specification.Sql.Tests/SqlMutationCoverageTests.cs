// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Xunit;

namespace EricksonLopez.Specification.Sql.Tests;

public sealed class SqlMutationCoverageTests
{
    public enum SampleStatus
    {
        None = 0,
        Active = 1
    }

    public readonly struct CustomConvertValue(int raw)
    {
        public int Raw { get; } = raw;

        public static implicit operator int(CustomConvertValue value) => value.Raw;
    }

    public struct DefaultableStruct
    {
        public int Value { get; set; }
    }

    public sealed class SqlEntity
    {
        public int Id { get; set; }
        public int OtherId { get; set; }
        public long BigId { get; set; }
        public short SmallId { get; set; }
        public byte TinyId { get; set; }
        public decimal Price { get; set; }
        public double Weight { get; set; }
        public float Ratio { get; set; }
        public Guid ExternalId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? NullableName { get; set; }
        public bool IsActive { get; set; }
        public bool? NullableActive { get; set; }
        public int? NullableInt { get; set; }
        public SampleStatus Status { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTimeOffset CreatedOffset { get; set; }
        public TimeSpan Duration { get; set; }
        public DateOnly BirthDate { get; set; }
        public TimeOnly AlarmTime { get; set; }
    }

    private sealed class Holder
    {
        public static string StaticField = "static_field";
        public static string StaticProp => "static_prop";
        public static int StaticInt1 = 1;
        public static int StaticInt2 = 2;
        public static string StaticPlain = "plain";
        public static string StaticPlain2 = "plain";
        public static string? StaticNull = null;
        public static string StaticWild1 = "a%b";
        public static string StaticWild2 = "a_b";
        public static string StaticWild3 = "a\\b";
        public static string StaticWildStart = "%abc";
        public static int[] StaticArr1 = [1, 2];
        public static int[] StaticArr2 = [3, 4, 5];
        public static List<int> StaticList1 = [1, 2];
        public static List<int> StaticList2 = [3, 4, 5];
        public static bool StaticBoolTrue = true;
        public static Holder? StaticNullHolder = null;
        public static Holder StaticNonNullHolder = new() { Value = "nonnull" };
        public static string StaticThrowingProp => throw new InvalidOperationException("boom");
        public string? Value;
        public string InstanceProp => Value ?? "inst_prop";
        public string ThrowingProp => throw new InvalidOperationException("boom");
        public bool ThrowingBoolProp => throw new InvalidOperationException("boom");
    }

    private sealed class UpperColumnResolver : IColumnNameResolver
    {
        public string Resolve(string propertyName) => propertyName.ToUpperInvariant();
    }

    private static int Foo(int a, int b) => a + b;
    private static int Bar(int a, int b) => a + b;
    private static int CallWithLambda(int a, Func<int, int> f) => f(a);

    private sealed record DummyPredicateNode : SqlPredicateNode;

    private sealed class TestDialect : SqlDialectBase
    {
        public override string DialectName => "Test";

        public override string QuoteIdentifier(string identifier)
        {
            RejectNullCharacters(identifier, nameof(identifier));
            return $"\"{identifier}\"";
        }

        public string CallQuoteTableIdentifier(QueryModel model) => QuoteTableIdentifier(model);
        public Dictionary<string, IReadOnlyList<string>> CallBuildInExpansions(QueryModel m, Dictionary<string, object?> p) => BuildInExpansions(m, p);
        public void CallRenderSelectClause(StringBuilder s, QueryModel m, Dictionary<string, object?> p) => RenderSelectClause(s, m, p);
        public void CallRenderProjectionColumns(StringBuilder s, QueryModel m) => RenderProjectionColumns(s, m);
        public void CallRenderFromClause(StringBuilder s, QueryModel m) => RenderFromClause(s, m);
        public void CallRenderWhereClause(StringBuilder s, QueryModel m, Dictionary<string, IReadOnlyList<string>> e) => RenderWhereClause(s, m, e);
        public void CallRenderOrderByClause(StringBuilder s, QueryModel m) => RenderOrderByClause(s, m);
        public void CallRenderPagination(StringBuilder s, QueryModel m, Dictionary<string, object?> p) => RenderPagination(s, m, p);
        public void CallRenderPredicate(StringBuilder s, SqlPredicateNode n, Dictionary<string, IReadOnlyList<string>> e) => RenderPredicate(s, n, e);
        public void CallRenderBinaryPredicate(StringBuilder s, BinaryPredicateNode b) => RenderBinaryPredicate(s, b);
        public void CallRenderColumnComparisonPredicate(StringBuilder s, ColumnComparisonPredicateNode c) => RenderColumnComparisonPredicate(s, c);
        public void CallRenderInPredicate(StringBuilder s, InPredicateNode n, Dictionary<string, IReadOnlyList<string>> e) => RenderInPredicate(s, n, e);
        public void CallRenderBetweenPredicate(StringBuilder s, BetweenPredicateNode b) => RenderBetweenPredicate(s, b);
        public void CallRenderFullTextPredicate(StringBuilder s, FullTextPredicateNode f) => RenderFullTextPredicate(s, f);
        public void CallRenderRangePredicate(StringBuilder s, RangePredicateNode r) => RenderRangePredicate(s, r);
        public string CallRenderOperator(SqlBinaryOperator op, string paramName) => RenderOperator(op, paramName);
        public static void CallRejectNullCharacters(string val, string name) => RejectNullCharacters(val, name);
    }

    private sealed class RecordingSynchronizationContext : SynchronizationContext
    {
        public int PostCount { get; private set; }

        public override void Post(SendOrPostCallback d, object? state)
        {
            PostCount++;
            base.Post(d, state);
        }
    }

    private sealed class FakeDbParameter : DbParameter
    {
        public override DbType DbType { get; set; }
        public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;
        public override bool IsNullable { get; set; }
        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;
        public override int Size { get; set; }
        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;
        public override bool SourceColumnNullMapping { get; set; }
        public override object? Value { get; set; }
        public override void ResetDbType() { }
    }

    private sealed class FakeDbParameterCollection : DbParameterCollection
    {
        private readonly List<DbParameter> _items = [];
        public override int Count => _items.Count;
        public override object SyncRoot => _items;
        public override int Add(object value) { _items.Add((DbParameter)value); return _items.Count - 1; }
        public override void AddRange(Array values) { foreach (var v in values) _items.Add((DbParameter)v); }
        public override void Clear() => _items.Clear();
        public override bool Contains(object value) => _items.Contains((DbParameter)value);
        public override bool Contains(string value) => _items.Any(p => p.ParameterName == value);
        public override void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
        public override IEnumerator GetEnumerator() => _items.GetEnumerator();
        public override int IndexOf(object value) => _items.IndexOf((DbParameter)value);
        public override int IndexOf(string parameterName) => _items.FindIndex(p => p.ParameterName == parameterName);
        public override void Insert(int index, object value) => _items.Insert(index, (DbParameter)value);
        public override void Remove(object value) => _items.Remove((DbParameter)value);
        public override void RemoveAt(int index) => _items.RemoveAt(index);
        public override void RemoveAt(string parameterName) { var i = IndexOf(parameterName); if (i >= 0) _items.RemoveAt(i); }
        protected override DbParameter GetParameter(int index) => _items[index];
        protected override DbParameter GetParameter(string parameterName) => _items[IndexOf(parameterName)];
        protected override void SetParameter(int index, DbParameter value) => _items[index] = value;
        protected override void SetParameter(string parameterName, DbParameter value) => _items[IndexOf(parameterName)] = value;
    }

    private sealed class FakeDbDataReader(IReadOnlyList<object[]> rows, Func<ValueTask>? delayDisposeAsync = null, Func<Task<bool>>? delayReadAsync = null) : DbDataReader
    {
        private int _index = -1;
        public bool DisposedAsync { get; private set; }

        public override int FieldCount => rows.Count > 0 ? rows[0].Length : 0;
        public override bool HasRows => rows.Count > 0;
        public override bool IsClosed => false;
        public override int RecordsAffected => 0;
        public override int Depth => 0;
        public override object this[int ordinal] => rows[_index][ordinal];
        public override object this[string name] => rows[_index][0];

        public override bool Read() => ++_index < rows.Count;
        public override async Task<bool> ReadAsync(CancellationToken cancellationToken)
        {
            if (delayReadAsync is not null)
            {
                return await delayReadAsync().ConfigureAwait(false);
            }

            await Task.Delay(1).ConfigureAwait(false);
            return ++_index < rows.Count;
        }

        public override async ValueTask DisposeAsync()
        {
            if (delayDisposeAsync is not null)
            {
                await delayDisposeAsync().ConfigureAwait(false);
            }
            else
            {
                await Task.Delay(1).ConfigureAwait(false);
            }

            DisposedAsync = true;
            await base.DisposeAsync().ConfigureAwait(false);
        }

        public override bool GetBoolean(int ordinal) => (bool)rows[_index][ordinal];
        public override byte GetByte(int ordinal) => (byte)rows[_index][ordinal];
        public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => 0;
        public override char GetChar(int ordinal) => (char)rows[_index][ordinal];
        public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => 0;
        public override string GetDataTypeName(int ordinal) => "int";
        public override DateTime GetDateTime(int ordinal) => (DateTime)rows[_index][ordinal];
        public override decimal GetDecimal(int ordinal) => (decimal)rows[_index][ordinal];
        public override double GetDouble(int ordinal) => (double)rows[_index][ordinal];
        public override IEnumerator GetEnumerator() => rows.GetEnumerator();
        public override Type GetFieldType(int ordinal) => typeof(int);
        public override float GetFloat(int ordinal) => (float)rows[_index][ordinal];
        public override Guid GetGuid(int ordinal) => (Guid)rows[_index][ordinal];
        public override short GetInt16(int ordinal) => (short)rows[_index][ordinal];
        public override int GetInt32(int ordinal) => (int)rows[_index][ordinal];
        public override long GetInt64(int ordinal) => (long)rows[_index][ordinal];
        public override string GetName(int ordinal) => $"c{ordinal}";
        public override int GetOrdinal(string name) => 0;
        public override string GetString(int ordinal) => (string)rows[_index][ordinal];
        public override object GetValue(int ordinal) => rows[_index][ordinal];
        public override int GetValues(object[] values) => 0;
        public override bool IsDBNull(int ordinal) => rows[_index][ordinal] == DBNull.Value;
        public override bool NextResult() => false;
    }

    private sealed class FakeDbTransaction(DbConnection conn) : DbTransaction
    {
        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
        protected override DbConnection DbConnection => conn;
        public override void Commit() { }
        public override void Rollback() { }
    }

    private sealed class FakeDbCommand(
        IReadOnlyList<object[]> rows,
        object? scalarResult,
        Action<FakeDbCommand>? onCreate = null) : DbCommand
    {
        private readonly FakeDbParameterCollection _params = new();
        public FakeDbDataReader? LastReader { get; private set; }
        public bool DisposedAsync { get; private set; }

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; } = 30;
        public override CommandType CommandType { get; set; } = CommandType.Text;
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; }
        protected override DbParameterCollection DbParameterCollection => _params;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }
        public override int ExecuteNonQuery() => 0;
        public override object? ExecuteScalar() => scalarResult;
        public override async Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken)
        {
            await Task.Delay(1).ConfigureAwait(false);
            return scalarResult;
        }
        public override void Prepare() { }
        protected override DbParameter CreateDbParameter() => new FakeDbParameter();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
            => LastReader = new FakeDbDataReader(rows);
        protected override async Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken)
        {
            await Task.Delay(1).ConfigureAwait(false);
            return LastReader = new FakeDbDataReader(rows);
        }

        public override async ValueTask DisposeAsync()
        {
            await Task.Delay(1).ConfigureAwait(false);
            DisposedAsync = true;
            onCreate?.Invoke(this);
            await base.DisposeAsync().ConfigureAwait(false);
        }
    }

    private sealed class FakeDbConnection : DbConnection
    {
        public List<FakeDbCommand> Commands { get; } = [];
        public IReadOnlyList<object[]> Rows { get; set; } = [];
        public object? ScalarResult { get; set; }

        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "Fake";
        public override string DataSource => "Fake";
        public override string ServerVersion => "1.0";
        public override ConnectionState State => ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }
        public override void Close() { }
        public override void Open() { }
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => new FakeDbTransaction(this);
        protected override DbCommand CreateDbCommand()
        {
            var cmd = new FakeDbCommand(Rows, ScalarResult);
            Commands.Add(cmd);
            return cmd;
        }
    }

    private sealed class ThrowingDialect : ISqlDialect
    {
        private readonly object? _paramValue;
        public ThrowingDialect(object? paramValue) => _paramValue = paramValue;
        public string DialectName => "Throwing";
        public string ParameterPrefix => "@";
        public string QuoteIdentifier(string identifier) => identifier;
        public SqlQuery Render(QueryModel model) => new()
        {
            Sql = "SELECT 1",
            Parameters = new Dictionary<string, object?> { ["pNull"] = _paramValue }
        };
    }

    private sealed class SyncControlFakeConnection : DbConnection
    {
        public IReadOnlyList<object[]> Rows { get; set; } = [[1]];
        public object? ScalarResult { get; set; } = 1;
        public Func<Task<DbDataReader>>? ExecReader { get; set; }
        public Func<Task<object?>>? ExecScalar { get; set; }
        public Func<Task<bool>>? ReadAsyncFunc { get; set; }
        public Func<ValueTask>? ReaderDisposeFunc { get; set; }
        public Func<ValueTask>? CmdDisposeFunc { get; set; }
        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "Fake";
        public override string DataSource => "Fake";
        public override string ServerVersion => "1.0";
        public override ConnectionState State => ConnectionState.Open;
        public override void ChangeDatabase(string databaseName) { }
        public override void Close() { }
        public override void Open() { }
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => new FakeDbTransaction(this);
        protected override DbCommand CreateDbCommand() => new SyncControlCommand(this);

        private sealed class SyncControlCommand(SyncControlFakeConnection owner) : DbCommand
        {
            private readonly FakeDbParameterCollection _params = new();
            [AllowNull]
            public override string CommandText { get; set; } = string.Empty;
            public override int CommandTimeout { get; set; } = 30;
            public override CommandType CommandType { get; set; } = CommandType.Text;
            public override bool DesignTimeVisible { get; set; }
            public override UpdateRowSource UpdatedRowSource { get; set; }
            protected override DbConnection? DbConnection { get; set; }
            protected override DbParameterCollection DbParameterCollection => _params;
            protected override DbTransaction? DbTransaction { get; set; }
            public override void Cancel() { }
            public override int ExecuteNonQuery() => 0;
            public override object? ExecuteScalar() => owner.ScalarResult;
            public override Task<object?> ExecuteScalarAsync(CancellationToken ct)
                => owner.ExecScalar is not null ? owner.ExecScalar() : Task.FromResult(owner.ScalarResult);
            public override void Prepare() { }
            protected override DbParameter CreateDbParameter() => new FakeDbParameter();
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
                => new FakeDbDataReader(owner.Rows, owner.ReaderDisposeFunc, owner.ReadAsyncFunc);
            protected override Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken ct)
                => owner.ExecReader is not null ? owner.ExecReader() : Task.FromResult<DbDataReader>(new FakeDbDataReader(owner.Rows, owner.ReaderDisposeFunc, owner.ReadAsyncFunc));
            public override async ValueTask DisposeAsync()
            {
                if (owner.CmdDisposeFunc is not null)
                {
                    await owner.CmdDisposeFunc().ConfigureAwait(false);
                }

                await base.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    [Fact]
    public async Task SqlConnectionExtensions_AllMethodsAndGuards_ConfigureCommandAndAwaitFalse()
    {
        var conn = new FakeDbConnection();
        var tx = conn.BeginTransaction();
        var translator = new QuerySpecTranslator<SqlEntity>("sql_entities");
        var dialect = new TestDialect();
        var spec = QuerySpec<SqlEntity>.Empty.Where(e => e.Id > 5).OrderBy(e => e.Id).Skip(2);

        // Null guards
        await Assert.ThrowsAsync<ArgumentNullException>(() => SqlConnectionExtensions.QueryAsync<SqlEntity>(null!, spec, translator, dialect, _ => new SqlEntity()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.QueryAsync<SqlEntity>(null!, translator, dialect, _ => new SqlEntity()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.QueryAsync<SqlEntity>(spec, null!, dialect, _ => new SqlEntity()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.QueryAsync<SqlEntity>(spec, translator, null!, _ => new SqlEntity()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.QueryAsync<SqlEntity>(spec, translator, dialect, null!));

        await Assert.ThrowsAsync<ArgumentNullException>(() => SqlConnectionExtensions.QueryFirstOrDefaultAsync<SqlEntity>(null!, spec, translator, dialect, _ => new SqlEntity()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.QueryFirstOrDefaultAsync<SqlEntity>(null!, translator, dialect, _ => new SqlEntity()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.QueryFirstOrDefaultAsync<SqlEntity>(spec, null!, dialect, _ => new SqlEntity()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.QueryFirstOrDefaultAsync<SqlEntity>(spec, translator, null!, _ => new SqlEntity()));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.QueryFirstOrDefaultAsync<SqlEntity>(spec, translator, dialect, null!));

        await Assert.ThrowsAsync<ArgumentNullException>(() => SqlConnectionExtensions.CountAsync<SqlEntity>(null!, spec, translator, dialect));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.CountAsync<SqlEntity>(null!, translator, dialect));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.CountAsync<SqlEntity>(spec, null!, dialect));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.CountAsync<SqlEntity>(spec, translator, null!));

        await Assert.ThrowsAsync<ArgumentNullException>(() => SqlConnectionExtensions.AnyAsync<SqlEntity>(null!, spec, translator, dialect));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.AnyAsync<SqlEntity>(null!, translator, dialect));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.AnyAsync<SqlEntity>(spec, null!, dialect));
        await Assert.ThrowsAsync<ArgumentNullException>(() => conn.AnyAsync<SqlEntity>(spec, translator, null!));

        // Synchronized context verification across all 4 async methods
        var prevSync = SynchronizationContext.Current;
        var recorder = new RecordingSynchronizationContext();
        try
        {
            conn.Rows = [[10], [20]];
            SynchronizationContext.SetSynchronizationContext(recorder);
            var tList = conn.QueryAsync(spec, translator, dialect, r => new SqlEntity { Id = r.GetInt32(0) }, tx, commandTimeout: 45);
            SynchronizationContext.SetSynchronizationContext(prevSync);
            var list = await tList;
            list.Select(x => x.Id).Should().Equal(10, 20);
            conn.Commands[0].CommandTimeout.Should().Be(45);
            conn.Commands[0].Transaction.Should().BeSameAs(tx);
            conn.Commands[0].Parameters.Count.Should().Be(2);
            conn.Commands[0].DisposedAsync.Should().BeTrue();
            conn.Commands[0].LastReader!.DisposedAsync.Should().BeTrue();

            // Null parameter -> DBNull.Value, commandTimeout: null leaves default 30
            await conn.QueryAsync(spec, translator, new ThrowingDialect(null), _ => new SqlEntity(), commandTimeout: null);
            conn.Commands[1].CommandTimeout.Should().Be(30);
            ((DbParameter)conn.Commands[1].Parameters[0]).Value.Should().Be(DBNull.Value);

            // QueryFirstOrDefaultAsync: without Take adds LIMIT 1, with Take keeps Take, empty reader returns default
            SynchronizationContext.SetSynchronizationContext(recorder);
            var tFirst = conn.QueryFirstOrDefaultAsync(spec, translator, dialect, r => new SqlEntity { Id = r.GetInt32(0) });
            SynchronizationContext.SetSynchronizationContext(prevSync);
            var firstHit = await tFirst;
            firstHit!.Id.Should().Be(10);
            conn.Commands[2].CommandText.Should().Contain("LIMIT @_take");
            ((DbParameter)conn.Commands[2].Parameters["_take"]).Value.Should().Be(1);

            conn.Rows = [];
            var firstMiss = await conn.QueryFirstOrDefaultAsync(spec.Take(4), translator, dialect, r => new SqlEntity { Id = r.GetInt32(0) });
            firstMiss.Should().BeNull();
            ((DbParameter)conn.Commands[3].Parameters["_take"]).Value.Should().Be(4);

            // CountAsync: null, DBNull, scalar
            conn.ScalarResult = null;
            (await conn.CountAsync(spec.Take(3), translator, dialect)).Should().Be(0);
            conn.ScalarResult = DBNull.Value;
            (await conn.CountAsync(spec.Take(3), translator, dialect)).Should().Be(0);
            conn.ScalarResult = 7L;
            SynchronizationContext.SetSynchronizationContext(recorder);
            var tCount = conn.CountAsync(spec.Take(3), translator, dialect);
            SynchronizationContext.SetSynchronizationContext(prevSync);
            var countVal = await tCount;
            countVal.Should().Be(7);
            conn.Commands[6].CommandText.Should().NotContain("ORDER BY").And.NotContain("LIMIT").And.NotContain("OFFSET");

            // AnyAsync: null, DBNull, scalar
            conn.ScalarResult = null;
            (await conn.AnyAsync(spec.Take(3), translator, dialect)).Should().BeFalse();
            conn.ScalarResult = DBNull.Value;
            (await conn.AnyAsync(spec.Take(3), translator, dialect)).Should().BeFalse();
            conn.ScalarResult = 1;
            SynchronizationContext.SetSynchronizationContext(recorder);
            var tAny = conn.AnyAsync(spec.Take(3), translator, dialect);
            SynchronizationContext.SetSynchronizationContext(prevSync);
            var anyVal = await tAny;
            anyVal.Should().BeTrue();
            conn.Commands[9].CommandText.Should().Contain("SELECT 1").And.NotContain("ORDER BY").And.NotContain("OFFSET");
            ((DbParameter)conn.Commands[9].Parameters["_take"]).Value.Should().Be(1);

            recorder.PostCount.Should().Be(0);

            // Synchronous-prefix ladder so EVERY inner ConfigureAwait(false) (ReadAsync, reader.DisposeAsync,
            // command.DisposeAsync) executes while SynchronizationContext.Current == recorder!
            static async Task VerifyAsyncSuspensionDoesNotPost(Func<SyncControlFakeConnection, Task> action)
            {
                var stepRecorder = new RecordingSynchronizationContext();
                var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var c = new SyncControlFakeConnection();
                var tcsDone = false;

                // 1. Async ReadAsync only
                c.ReadAsyncFunc = async () => { await tcs.Task.ConfigureAwait(false); if (!tcsDone) { tcsDone = true; return true; } return false; };
                c.ReaderDisposeFunc = () => ValueTask.CompletedTask;
                c.CmdDisposeFunc = () => ValueTask.CompletedTask;
                var prev = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(stepRecorder);
                var pending1 = action(c);
                SynchronizationContext.SetSynchronizationContext(prev);
                tcs.SetResult(true);
                await pending1;

                // 2. Async reader.DisposeAsync only
                var tcs2 = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var readToggle = false;
                c.ReadAsyncFunc = () => { readToggle = !readToggle; return Task.FromResult(readToggle); };
                c.ReaderDisposeFunc = async () => await tcs2.Task.ConfigureAwait(false);
                SynchronizationContext.SetSynchronizationContext(stepRecorder);
                var pending2 = action(c);
                SynchronizationContext.SetSynchronizationContext(prev);
                tcs2.SetResult(true);
                await pending2;

                // 3. Async command.DisposeAsync only
                var tcs3 = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                readToggle = false;
                c.ReaderDisposeFunc = () => ValueTask.CompletedTask;
                c.CmdDisposeFunc = async () => await tcs3.Task.ConfigureAwait(false);
                SynchronizationContext.SetSynchronizationContext(stepRecorder);
                var pending3 = action(c);
                SynchronizationContext.SetSynchronizationContext(prev);
                tcs3.SetResult(true);
                await pending3;

                stepRecorder.PostCount.Should().Be(0);
            }

            await VerifyAsyncSuspensionDoesNotPost(c => c.QueryAsync(spec, translator, dialect, _ => new SqlEntity { Id = 1 }));
            await VerifyAsyncSuspensionDoesNotPost(c => c.QueryFirstOrDefaultAsync(spec, translator, dialect, _ => new SqlEntity { Id = 1 }));
            await VerifyAsyncSuspensionDoesNotPost(c => c.CountAsync(spec, translator, dialect));
            await VerifyAsyncSuspensionDoesNotPost(c => c.AnyAsync(spec, translator, dialect));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(prevSync);
        }
    }

    [Fact]
    public void FullTextPredicateNodeAndQueryModel_DefaultArraysAndValidation_KillAllMutants()
    {
        var ftDefault = new FullTextPredicateNode("body", "p1");
        ftDefault.Language.Should().Be("english");

        var ftUnder = new FullTextPredicateNode("body", "p1", "_fr_1") { Language = "_de_2" };
        ftUnder.Language.Should().Be("_de_2");

        Assert.Throws<ArgumentException>(() => new FullTextPredicateNode(" ", "p1"));
        Assert.Throws<ArgumentException>(() => new FullTextPredicateNode("body", " "));
        Assert.Throws<ArgumentException>(() => new FullTextPredicateNode("body", "p1", " "));
        Assert.Throws<ArgumentException>(() => new FullTextPredicateNode("body", "p1", "1english")).Message.Should().Contain("1english");
        Assert.Throws<ArgumentException>(() => new FullTextPredicateNode("body", "p1", "en-us")).Message.Should().Contain("en-us");
        Assert.Throws<ArgumentException>(() => new FullTextPredicateNode("body", "p1") { Language = "1bad" });
        Assert.Throws<ArgumentNullException>(() => FullTextPredicateNode.ValidateLanguageIdentifier(null!));
        Assert.Throws<ArgumentException>(() => FullTextPredicateNode.ValidateLanguageIdentifier(" "));

        var model = new QueryModel
        {
            TableName = "items",
            Filters = default,
            Orders = default,
            Projections = default,
            Parameters = default
        };
        model.Filters.IsDefault.Should().BeFalse();
        model.Filters.Length.Should().Be(0);
        model.Orders.IsDefault.Should().BeFalse();
        model.Orders.Length.Should().Be(0);
        model.Projections.IsDefault.Should().BeFalse();
        model.Projections.Length.Should().Be(0);
        model.Parameters.IsDefault.Should().BeFalse();
        model.Parameters.Length.Should().Be(0);

#pragma warning disable SYSLIB0050
        var uninit = (QueryModel)RuntimeHelpers.GetUninitializedObject(typeof(QueryModel));
#pragma warning restore SYSLIB0050
        uninit.Filters.IsDefault.Should().BeFalse();
        uninit.Orders.IsDefault.Should().BeFalse();
        uninit.Projections.IsDefault.Should().BeFalse();
        uninit.Parameters.IsDefault.Should().BeFalse();

        ((ImmutableArray<SqlPredicateNode>)typeof(QueryModel).GetField("_filters", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(model)!).IsDefault.Should().BeFalse();
        ((ImmutableArray<SqlOrderNode>)typeof(QueryModel).GetField("_orders", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(model)!).IsDefault.Should().BeFalse();
        ((ImmutableArray<string>)typeof(QueryModel).GetField("_projections", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(model)!).IsDefault.Should().BeFalse();
        ((ImmutableArray<SqlParameter>)typeof(QueryModel).GetField("_parameters", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(model)!).IsDefault.Should().BeFalse();
    }

    [Fact]
    public void SqlDialectBase_AllBranchesAndGuards_KillAllMutants()
    {
        var dialect = new TestDialect();

        // RejectNullCharacters + QuoteTableIdentifier
        Assert.Throws<ArgumentNullException>(() => TestDialect.CallRejectNullCharacters(null!, "p"));
        var exNul = Assert.Throws<ArgumentException>(() => TestDialect.CallRejectNullCharacters("a\0b", "customParam"));
        exNul.ParamName.Should().Be("customParam");
        exNul.Message.Should().Contain("Null characters");

        Assert.Throws<ArgumentNullException>(() => dialect.CallQuoteTableIdentifier(null!));
        Assert.Throws<ArgumentException>(() => dialect.CallQuoteTableIdentifier(new QueryModel { TableName = "t\0" })).ParamName.Should().Be("model");
        Assert.Throws<ArgumentException>(() => dialect.CallQuoteTableIdentifier(new QueryModel { TableName = "t", SchemaName = "s\0" })).ParamName.Should().Be("model");
        Assert.Throws<ArgumentException>(() => dialect.CallQuoteTableIdentifier(new QueryModel { TableName = "dbo..t" })).Message.Should().Contain("dbo..t");
        dialect.CallQuoteTableIdentifier(new QueryModel { TableName = "dbo.t" }).Should().Be("\"dbo\".\"t\"");
        dialect.CallQuoteTableIdentifier(new QueryModel { TableName = "t", SchemaName = "sales" }).Should().Be("\"sales\".\"t\"");

        // Render QueryTypes, Distinct, Projections, Tag, Orders, Pagination
        var countDistinct = dialect.Render(new QueryModel
        {
            TableName = "t",
            QueryType = SqlQueryType.Count,
            IsDistinct = true,
            Projections = ["a", "b"],
            Filters = [new BooleanConstantPredicateNode(true)],
            Tag = "l1\r\nl2\rl3\nl4"
        });
        countDistinct.Sql.Should().Contain("-- l1\n-- l2\n-- l3\n-- l4\nSELECT COUNT(*) FROM (SELECT DISTINCT \"a\", \"b\" FROM \"t\" WHERE 1 = 1) \"_distinct_count\"");

        var countPlain = dialect.Render(new QueryModel { TableName = "t", QueryType = SqlQueryType.Count, IsDistinct = false });
        countPlain.Sql.Should().Be("SELECT COUNT(*) FROM \"t\"");

        var existsQ = dialect.Render(new QueryModel { TableName = "t", QueryType = SqlQueryType.Exists });
        existsQ.Sql.Should().Be("SELECT 1 FROM \"t\"");

        var distinctSelect = dialect.Render(new QueryModel
        {
            TableName = "t",
            IsDistinct = true,
            Skip = 5,
            Take = 10,
            Filters = [new BooleanConstantPredicateNode(false)]
        });
        distinctSelect.Sql.Should().Be("SELECT DISTINCT * FROM \"t\" WHERE 1 = 0 LIMIT @_take OFFSET @_skip");
        distinctSelect.Parameters["_take"].Should().Be(10);
        distinctSelect.Parameters["_skip"].Should().Be(5);

        Assert.Throws<ArgumentException>(() => dialect.Render(new QueryModel { TableName = "t", Tag = "bad\0" })).ParamName.Should().Be("model");
        Assert.Throws<ArgumentException>(() => dialect.Render(new QueryModel { TableName = "t", TableAlias = "a\0" })).ParamName.Should().Be("model");
        Assert.Throws<ArgumentException>(() => dialect.Render(new QueryModel { TableName = "t", Projections = ["c\0"] })).ParamName.Should().Be("model");
        Assert.Throws<ArgumentException>(() => dialect.Render(new QueryModel { TableName = "t", Orders = [new SqlOrderNode("o\0", OrderDirection.Ascending)] })).ParamName.Should().Be("model");

        // Predicates: ColumnComparison, Like escape, In empty/negated, Between, Range, FullText, Unknown
        var ops = new[]
        {
            (SqlBinaryOperator.Equal, " = "),
            (SqlBinaryOperator.NotEqual, " <> "),
            (SqlBinaryOperator.GreaterThan, " > "),
            (SqlBinaryOperator.GreaterThanOrEqual, " >= "),
            (SqlBinaryOperator.LessThan, " < "),
            (SqlBinaryOperator.LessThanOrEqual, " <= "),
        };
        foreach (var (op, expected) in ops)
        {
            var sb = new StringBuilder();
            dialect.CallRenderColumnComparisonPredicate(sb, new ColumnComparisonPredicateNode("a", op, "b"));
            sb.ToString().Should().Be($"\"a\"{expected}\"b\"");
        }

        var sbViaRenderPred = new StringBuilder();
        dialect.CallRenderPredicate(sbViaRenderPred, new ColumnComparisonPredicateNode("a", SqlBinaryOperator.Equal, "b"), new Dictionary<string, IReadOnlyList<string>>());
        sbViaRenderPred.ToString().Should().Be("\"a\" = \"b\"");

        Assert.Throws<NotSupportedException>(() => dialect.CallRenderColumnComparisonPredicate(new StringBuilder(), new ColumnComparisonPredicateNode("a", SqlBinaryOperator.Like, "b"))).Message.Should().Contain("Test");
        Assert.Throws<ArgumentException>(() => dialect.CallRenderColumnComparisonPredicate(new StringBuilder(), new ColumnComparisonPredicateNode("a\0", SqlBinaryOperator.Equal, "b"))).ParamName.Should().Be("comparison");
        Assert.Throws<ArgumentException>(() => dialect.CallRenderColumnComparisonPredicate(new StringBuilder(), new ColumnComparisonPredicateNode("a", SqlBinaryOperator.Equal, "b\0"))).ParamName.Should().Be("comparison");

        // LIKE operators with EscapeWildcards + non-LIKE ignores EscapeWildcards + NotLike SQL text
        foreach (var likeOp in new[] { SqlBinaryOperator.Like, SqlBinaryOperator.LikeStartsWith, SqlBinaryOperator.LikeEndsWith, SqlBinaryOperator.NotLike })
        {
            var sb = new StringBuilder();
            dialect.CallRenderBinaryPredicate(sb, new BinaryPredicateNode("col", likeOp, "p1") { EscapeWildcards = true });
            sb.ToString().Should().EndWith(" ESCAPE '\\'");
        }

        var sbNotLike = new StringBuilder();
        dialect.CallRenderBinaryPredicate(sbNotLike, new BinaryPredicateNode("col", SqlBinaryOperator.NotLike, "p1") { EscapeWildcards = false });
        sbNotLike.ToString().Should().Be("\"col\" NOT LIKE @p1");

        var sbEqEscape = new StringBuilder();
        dialect.CallRenderBinaryPredicate(sbEqEscape, new BinaryPredicateNode("col", SqlBinaryOperator.Equal, "p1") { EscapeWildcards = true });
        sbEqEscape.ToString().Should().Be("\"col\" = @p1");

        var sbNullOp = new StringBuilder();
        dialect.CallRenderBinaryPredicate(sbNullOp, new BinaryPredicateNode("col", SqlBinaryOperator.IsNull, "p1"));
        sbNullOp.ToString().Should().Be("\"col\" IS NULL");
        var sbNotNullOp = new StringBuilder();
        dialect.CallRenderBinaryPredicate(sbNotNullOp, new BinaryPredicateNode("col", SqlBinaryOperator.IsNotNull, "p1"));
        sbNotNullOp.ToString().Should().Be("\"col\" IS NOT NULL");
        Assert.Throws<NotSupportedException>(() => dialect.CallRenderOperator((SqlBinaryOperator)999, "p1")).Message.Should().Contain("Test");
        Assert.Throws<ArgumentException>(() => dialect.CallRenderBinaryPredicate(new StringBuilder(), new BinaryPredicateNode("c\0", SqlBinaryOperator.Equal, "p1"))).ParamName.Should().Be("binary");

        // Between, Range (inclusive vs exclusive), FullText, In, Unknown
        var sbBtw = new StringBuilder();
        dialect.CallRenderBetweenPredicate(sbBtw, new BetweenPredicateNode("x", "p1", "p2", Negated: true));
        sbBtw.ToString().Should().Be("\"x\" NOT BETWEEN @p1 AND @p2");
        Assert.Throws<ArgumentException>(() => dialect.CallRenderBetweenPredicate(new StringBuilder(), new BetweenPredicateNode("x\0", "p1", "p2"))).ParamName.Should().Be("between");

        var sbRangeInc = new StringBuilder();
        dialect.CallRenderRangePredicate(sbRangeInc, new RangePredicateNode("x", "p1", "p2", Inclusive: true));
        sbRangeInc.ToString().Should().Be("(\"x\" >= @p1 AND \"x\" <= @p2)");
        var sbRangeExc = new StringBuilder();
        dialect.CallRenderRangePredicate(sbRangeExc, new RangePredicateNode("x", "p1", "p2", Inclusive: false));
        sbRangeExc.ToString().Should().Be("(\"x\" > @p1 AND \"x\" < @p2)");
        Assert.Throws<ArgumentException>(() => dialect.CallRenderRangePredicate(new StringBuilder(), new RangePredicateNode("x\0", "p1", "p2"))).ParamName.Should().Be("range");

        var sbFt = new StringBuilder();
        dialect.CallRenderFullTextPredicate(sbFt, new FullTextPredicateNode("body", "p1"));
        sbFt.ToString().Should().Be("\"body\" LIKE '%' || REPLACE(REPLACE(REPLACE(@p1, '\\', '\\\\'), '%', '\\%'), '_', '\\_') || '%' ESCAPE '\\'");
        Assert.Throws<ArgumentException>(() => dialect.CallRenderFullTextPredicate(new StringBuilder(), new FullTextPredicateNode("x\0", "p1"))).ParamName.Should().Be("fullText");

        var sbInEmpty = new StringBuilder();
        dialect.CallRenderInPredicate(sbInEmpty, new InPredicateNode("x", "p1", Negated: false), new Dictionary<string, IReadOnlyList<string>>());
        sbInEmpty.ToString().Should().Be("1 = 0");
        var sbNotInEmpty = new StringBuilder();
        dialect.CallRenderInPredicate(sbNotInEmpty, new InPredicateNode("x", "p1", Negated: true), new Dictionary<string, IReadOnlyList<string>>());
        sbNotInEmpty.ToString().Should().Be("1 = 1");
        var sbNotInNonEmpty = new StringBuilder();
        dialect.CallRenderInPredicate(sbNotInNonEmpty, new InPredicateNode("x", "p1", Negated: true), new Dictionary<string, IReadOnlyList<string>> { ["p1"] = ["p1_0", "p1_1"] });
        sbNotInNonEmpty.ToString().Should().Be("\"x\" NOT IN (@p1_0, @p1_1)");
        Assert.Throws<ArgumentException>(() => dialect.CallRenderInPredicate(new StringBuilder(), new InPredicateNode("x\0", "p1"), new Dictionary<string, IReadOnlyList<string>>())).ParamName.Should().Be("inNode");

        Assert.Throws<NotSupportedException>(() => dialect.CallRenderPredicate(new StringBuilder(), new DummyPredicateNode(), new Dictionary<string, IReadOnlyList<string>>())).Message.Should().Contain("DummyPredicateNode");

        // Protected null guards
        var qm = new QueryModel { TableName = "t" };
        var d = new Dictionary<string, object?>();
        var e = new Dictionary<string, IReadOnlyList<string>>();
        Assert.Throws<ArgumentNullException>(() => dialect.CallBuildInExpansions(null!, d));
        Assert.Throws<ArgumentNullException>(() => dialect.CallBuildInExpansions(qm, null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderSelectClause(null!, qm, d));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderSelectClause(new StringBuilder(), null!, d));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderSelectClause(new StringBuilder(), qm, null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderProjectionColumns(null!, qm));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderProjectionColumns(new StringBuilder(), null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderFromClause(null!, qm));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderFromClause(new StringBuilder(), null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderWhereClause(null!, qm, e));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderWhereClause(new StringBuilder(), null!, e));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderWhereClause(new StringBuilder(), qm, null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderOrderByClause(null!, qm));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderOrderByClause(new StringBuilder(), null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderPagination(null!, qm, d));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderPagination(new StringBuilder(), null!, d));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderPagination(new StringBuilder(), qm, null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderPredicate(null!, new BooleanConstantPredicateNode(true), e));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderPredicate(new StringBuilder(), null!, e));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderPredicate(new StringBuilder(), new BooleanConstantPredicateNode(true), null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderBinaryPredicate(null!, new BinaryPredicateNode("c", SqlBinaryOperator.Equal, "p")));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderBinaryPredicate(new StringBuilder(), null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderColumnComparisonPredicate(null!, new ColumnComparisonPredicateNode("a", SqlBinaryOperator.Equal, "b")));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderColumnComparisonPredicate(new StringBuilder(), null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderInPredicate(null!, new InPredicateNode("c", "p"), e));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderInPredicate(new StringBuilder(), null!, e));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderInPredicate(new StringBuilder(), new InPredicateNode("c", "p"), null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderBetweenPredicate(null!, new BetweenPredicateNode("c", "p1", "p2")));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderBetweenPredicate(new StringBuilder(), null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderFullTextPredicate(null!, new FullTextPredicateNode("c", "p1")));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderFullTextPredicate(new StringBuilder(), null!));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderRangePredicate(null!, new RangePredicateNode("c", "p1", "p2")));
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderRangePredicate(new StringBuilder(), null!));
    }

    [Fact]
    public void QueryPlanCache_CacheKeyAndCapacityAndEmptyCriteria_KillAllMutants()
    {
        QueryPlanCache.Clear();
        int origCap = QueryPlanCache.Capacity;
        try
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => QueryPlanCache.Capacity = 0);
            Assert.Throws<ArgumentNullException>(() => QueryPlanCache.SetPlan(null!, "t", new QueryModel { TableName = "t" }));
            Assert.Throws<ArgumentNullException>(() => QueryPlanCache.SetPlan(Expression.Constant(true), null!, new QueryModel { TableName = "t" }));
            Assert.Throws<ArgumentNullException>(() => QueryPlanCache.SetPlan(Expression.Constant(true), "t", null!, new QueryModel { TableName = "t" }));
            Assert.Throws<ArgumentNullException>(() => QueryPlanCache.SetPlan(Expression.Constant(true), "t", SnakeCaseColumnNameResolver.Default, null!));

            QueryPlanCache.TryGetCriteriaPlan<SqlEntity>(default, "t", SnakeCaseColumnNameResolver.Default, out _).Should().BeFalse();
            QueryPlanCache.SetCriteriaPlan<SqlEntity>(default, "t", SnakeCaseColumnNameResolver.Default, new QueryModel { TableName = "t" });

            Expression<Func<SqlEntity, bool>> e1 = e => e.Id == Holder.StaticInt1;
            Expression<Func<SqlEntity, bool>> e2 = e => e.Id == Holder.StaticInt2;
            Expression<Func<SqlEntity, bool>> eDiff = e => e.Name == "a";

            Assert.Throws<ArgumentNullException>(() => QueryPlanCache.TryGetPlan(e1, "t", null!, out _));

            var k1 = new QueryPlanCache.CacheKey(e1, "t1");
            var k1Same = new QueryPlanCache.CacheKey(e2, "t1", SnakeCaseColumnNameResolver.Default);
            var kDiffTable = new QueryPlanCache.CacheKey(e1, "t2");
            var kDiffRes = new QueryPlanCache.CacheKey(e1, "t1", new UpperColumnResolver());
            var kDiffLen = new QueryPlanCache.CacheKey([e1, e2], "t1", SnakeCaseColumnNameResolver.Default);
            var kDiffShape = new QueryPlanCache.CacheKey(eDiff, "t1");

            k1.Equals(k1Same).Should().BeTrue();
            k1.Equals((object)k1Same).Should().BeTrue();
            k1.Equals("not a key").Should().BeFalse();
            k1.GetHashCode().Should().Be(k1Same.GetHashCode());
            k1.GetHashCode().Should().NotBe(kDiffTable.GetHashCode());
            k1.GetHashCode().Should().NotBe(kDiffRes.GetHashCode());
            k1.GetHashCode().Should().NotBe(kDiffLen.GetHashCode());
            k1.GetHashCode().Should().NotBe(kDiffShape.GetHashCode());
            k1.Equals(kDiffTable).Should().BeFalse();
            k1.Equals(kDiffRes).Should().BeFalse();
            k1.Equals(kDiffLen).Should().BeFalse();
            k1.Equals(kDiffShape).Should().BeFalse();

            QueryPlanCache.SetPlan(e1, "t1", new QueryModel { TableName = "t1", Tag = "first" });
            QueryPlanCache.SetPlan(eDiff, "t1", new QueryModel { TableName = "t1", Tag = "second" });
            QueryPlanCache.Capacity = 1;
            QueryPlanCache.Count.Should().Be(1);
        }
        finally
        {
            QueryPlanCache.Clear();
            QueryPlanCache.Capacity = origCap;
        }
    }

    [Fact]
    public void SqlShapeExpressionComparer_StructuralEqualityHashingAndSlots_KillAllMutants()
    {
        var cmp = SqlShapeExpressionComparer.Default;

        cmp.Equals(null, null).Should().BeTrue();
        cmp.Equals(null, Expression.Constant(1)).Should().BeFalse();
        cmp.Equals(Expression.Constant(1), null).Should().BeFalse();
        cmp.GetHashCode(null).Should().Be(0);

        // Boolean literal structural distinction
        cmp.Equals(Expression.Constant(true), Expression.Constant(true)).Should().BeTrue();
        cmp.Equals(Expression.Constant(true), Expression.Constant(false)).Should().BeFalse();
        cmp.GetHashCode(Expression.Constant(true)).Should().NotBe(cmp.GetHashCode(Expression.Constant(false)));

        // Unbound ParameterExpression
        var u1 = Expression.Parameter(typeof(int), "x");
        var u2 = Expression.Parameter(typeof(int), "x");
        var u3 = Expression.Parameter(typeof(int), "y");
        cmp.Equals(u1, u2).Should().BeTrue();
        cmp.Equals(u1, u3).Should().BeFalse();
        cmp.GetHashCode(u1).Should().Be(cmp.GetHashCode(u2));
        cmp.GetHashCode(u1).Should().NotBe(cmp.GetHashCode(u3));

        // Bound vs Unbound, mismatched lambda arity & parameter types, shadowing index
        Expression<Func<int, int, int>> l1 = (a, b) => a + b;
        Expression<Func<int, int, int>> l2 = (x, y) => x + y;
        Expression<Func<int, int, int>> lSwap = (x, y) => y + x;
        Expression<Func<int, int>> lShort = x => x;
        Expression<Func<long, int, long>> lLong = (x, y) => x + y;
        cmp.Equals(l1, l2).Should().BeTrue();
        cmp.GetHashCode(l1).Should().Be(cmp.GetHashCode(l2));
        cmp.Equals(l1, lSwap).Should().BeFalse();
        cmp.Equals(l1, lShort).Should().BeFalse();
        cmp.Equals(l1, lLong).Should().BeFalse();

        // MethodCallExpression structural differences
        Expression<Func<int, int>> mc1 = x => Foo(x, 1);
        Expression<Func<int, int>> mc2 = y => Bar(y, 1);
        Expression<Func<string, bool>> mc3 = s => s.StartsWith("a");
        Expression<Func<string, bool>> mc4 = s => s.StartsWith("a", StringComparison.Ordinal);
        cmp.Equals(mc1, mc2).Should().BeFalse();
        cmp.Equals(mc3, mc4).Should().BeFalse();
        cmp.GetHashCode(mc1).Should().NotBe(cmp.GetHashCode(mc2));
        cmp.GetHashCode(mc3).Should().NotBe(cmp.GetHashCode(mc4));

        // Binary, Unary, Member (static vs instance), Fallback Default/New
        Expression<Func<SqlEntity, int>> mem1 = e => e.Id;
        Expression<Func<SqlEntity, string>> memStatic = e => Holder.StaticProp;
        Expression<Func<SqlEntity, int>> memOther = e => e.OtherId;
        cmp.Equals(mem1, memOther).Should().BeFalse();
        cmp.Equals(mem1, memStatic).Should().BeFalse();
        cmp.GetHashCode(memStatic);

        var p = Expression.Parameter(typeof(int), "z");
        var cond1 = Expression.Condition(Expression.Constant(true), p, Expression.Constant(0));
        var cond2 = Expression.Condition(Expression.Constant(true), p, Expression.Constant(1));
        cmp.Equals(cond1, cond2).Should().BeFalse();
        cmp.GetHashCode(cond1).Should().NotBe(cmp.GetHashCode(cond2));

        // Slot classification via static roots (m.Expression == null reaches TryEvaluateSimpleSlot):
        // nullability, wildcards (%, _, \), Span op_Implicit, nested chain, throwing getter
        Expression<Func<SqlEntity, bool>> sPlain = e => e.Name == Holder.StaticPlain;
        Expression<Func<SqlEntity, bool>> sPlain2 = e => e.Name == Holder.StaticPlain2;
        Expression<Func<SqlEntity, bool>> sNull = e => e.Name == Holder.StaticNull;
        Expression<Func<SqlEntity, bool>> sWild1 = e => e.Name == Holder.StaticWild1;
        Expression<Func<SqlEntity, bool>> sWild2 = e => e.Name == Holder.StaticWild2;
        Expression<Func<SqlEntity, bool>> sWild3 = e => e.Name == Holder.StaticWild3;
        Expression<Func<SqlEntity, bool>> sThrowing = e => e.Name == Holder.StaticThrowingProp;
        Expression<Func<SqlEntity, bool>> sNullTarget = e => e.Name == Holder.StaticNullHolder!.Value;

        cmp.Equals(sPlain, sPlain2).Should().BeTrue();
        cmp.GetHashCode(sPlain).Should().Be(cmp.GetHashCode(sPlain2));
        cmp.Equals(sPlain, sNull).Should().BeFalse();
        cmp.GetHashCode(sPlain).Should().NotBe(cmp.GetHashCode(sNull));
        cmp.Equals(sPlain, sWild1).Should().BeFalse();
        cmp.Equals(sPlain, sWild2).Should().BeFalse();
        cmp.Equals(sPlain, sWild3).Should().BeFalse();
        Expression<Func<SqlEntity, bool>> sWildStart = e => e.Name == Holder.StaticWildStart;
        cmp.Equals(sPlain, sWildStart).Should().BeFalse();
        cmp.GetHashCode(sPlain).Should().NotBe(cmp.GetHashCode(sWildStart));
        cmp.GetHashCode(sPlain).Should().NotBe(cmp.GetHashCode(sWild1));
        cmp.Equals(sThrowing, sThrowing).Should().BeTrue();
        cmp.Equals(sNullTarget, sNullTarget).Should().BeTrue();

        // Span/ReadOnlySpan slot classification + bool literal in predicate + bound vs unbound + hash sensitivity
        Expression<Func<SqlEntity, bool>> spanExpr1 = e => MemoryExtensions.Contains((ReadOnlySpan<int>)Holder.StaticArr1, e.Id);
        Expression<Func<SqlEntity, bool>> spanExpr2 = e => MemoryExtensions.Contains((ReadOnlySpan<int>)Holder.StaticArr2, e.Id);
        cmp.Equals(spanExpr1, spanExpr2).Should().BeTrue();
        cmp.GetHashCode(spanExpr1).Should().Be(cmp.GetHashCode(spanExpr2));

        Expression<Func<SqlEntity, bool>> spanMut1 = e => MemoryExtensions.Contains((Span<int>)Holder.StaticArr1, e.Id);
        Expression<Func<SqlEntity, bool>> spanMut2 = e => MemoryExtensions.Contains((Span<int>)Holder.StaticArr2, e.Id);
        cmp.Equals(spanMut1, spanMut2).Should().BeTrue();
        cmp.GetHashCode(spanMut1).Should().Be(cmp.GetHashCode(spanMut2));

        Expression<Func<SqlEntity, bool>> boolTrue = e => e.IsActive == true;
        Expression<Func<SqlEntity, bool>> boolFalse = e => e.IsActive == false;
        Expression<Func<SqlEntity, bool>> boolStatic = e => e.IsActive == Holder.StaticBoolTrue;
        cmp.Equals(boolTrue, boolFalse).Should().BeFalse();
        cmp.GetHashCode(boolTrue).Should().NotBe(cmp.GetHashCode(boolFalse));
        cmp.Equals(boolTrue, boolStatic).Should().BeFalse();

        cmp.GetHashCode(l1).Should().NotBe(cmp.GetHashCode(lSwap));
        cmp.GetHashCode(mem1).Should().NotBe(cmp.GetHashCode(memOther));
        cmp.Equals(Expression.UnaryPlus(p), Expression.Negate(p)).Should().BeFalse();
        cmp.GetHashCode(Expression.UnaryPlus(p)).Should().NotBe(cmp.GetHashCode(Expression.Negate(p)));
        cmp.GetHashCode(Expression.MakeBinary(ExpressionType.Add, p, Expression.Constant(1))).Should().NotBe(cmp.GetHashCode(Expression.MakeBinary(ExpressionType.Subtract, p, Expression.Constant(1))));

        // Asymmetric bound parameter placement (left-only, right-only, arg-only, target-only)
        Expression<Func<SqlEntity, bool>> asymL1 = e => (e.Id + 1) == Holder.StaticInt1;
        Expression<Func<SqlEntity, bool>> asymL2 = e => (e.Id + 1) == Holder.StaticInt2;
        Expression<Func<SqlEntity, bool>> asymR1 = e => (1 + e.Id) == Holder.StaticInt1;
        Expression<Func<SqlEntity, bool>> asymR2 = e => (1 + e.Id) == Holder.StaticInt2;
        Expression<Func<SqlEntity, bool>> asymArg1 = e => Foo(1, e.Id) == Holder.StaticInt1;
        Expression<Func<SqlEntity, bool>> asymArg2 = e => Foo(1, e.Id) == Holder.StaticInt2;
        Expression<Func<SqlEntity, bool>> asymTarget1 = e => e.Name.Contains(Holder.StaticPlain);
        Expression<Func<SqlEntity, bool>> asymTarget2 = e => e.Name.Contains(Holder.StaticPlain2);
        cmp.Equals(asymL1, asymL2).Should().BeTrue();
        cmp.Equals(asymR1, asymR2).Should().BeTrue();
        cmp.Equals(asymArg1, asymArg2).Should().BeTrue();
        cmp.Equals(asymTarget1, asymTarget2).Should().BeTrue();
        cmp.Equals(asymL1, asymR1).Should().BeFalse();

        // Depth limit: 512 succeeds, 513 throws (> MaxDepth)
        Expression depthOk = p;
        for (int i = 0; i < 512; i++)
        {
            depthOk = Expression.UnaryPlus(depthOk);
        }

        cmp.Equals(depthOk, depthOk).Should().BeTrue();
        _ = cmp.GetHashCode(depthOk);

        Expression deep = Expression.UnaryPlus(depthOk);
        Assert.Throws<InvalidOperationException>(() => cmp.Equals(deep, deep)).Message.Should().Contain("512");
        Assert.Throws<InvalidOperationException>(() => cmp.GetHashCode(deep)).Message.Should().Contain("512");
    }

    private static QuerySpec<SqlEntity> BuildCapturedParamSpec(int idVal, string tag) =>
        QuerySpec<SqlEntity>.Empty
            .Where(e => e.Id == idVal && !e.IsActive && !(e.Name == "x") && e.Id == e.OtherId && e.Name.Contains("foo") && e.Id.Between(1, 5) && e.Name.MatchesFullText("search") && e.IsActive)
            .TagWith(tag);

    [Fact]
    public void QuerySpecTranslator_TelemetryCachingConstantsErrorsAndOperators_KillAllMutants()
    {
        QueryPlanCache.Clear();

        var recordedActivities = new List<string>();
        var recordedCounters = 0;
        var recordedDurations = 0;

        using var activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == Diagnostics.SpecificationDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStarted = a => recordedActivities.Add(a.OperationName)
        };
        ActivitySource.AddActivityListener(activityListener);

        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (inst, listener) =>
        {
            if (inst.Meter.Name == Diagnostics.SpecificationDiagnostics.MeterName)
            {
                listener.EnableMeasurementEvents(inst);
            }
        };
        meterListener.SetMeasurementEventCallback<long>((_, _, _, _) => recordedCounters++);
        meterListener.SetMeasurementEventCallback<double>((_, _, _, _) => recordedDurations++);
        meterListener.Start();

        // Constructor guards
        Assert.Throws<ArgumentException>(() => new QuerySpecTranslator<SqlEntity>("bad\0table")).ParamName.Should().Be("tableName");
        Assert.Throws<ArgumentException>(() => new QuerySpecTranslator<SqlEntity>("t", schemaName: " "));
        Assert.Throws<ArgumentException>(() => new QuerySpecTranslator<SqlEntity>("t", schemaName: "bad\0schema")).ParamName.Should().Be("schemaName");

        var translator = new QuerySpecTranslator<SqlEntity>("sql_entities", schemaName: "dbo");
        var translatorAltSchema = new QuerySpecTranslator<SqlEntity>("sql_entities", schemaName: "sales");

        // Zero-parameter cache hit + Tag mutation + schema miss
        var trueSpec1 = QuerySpec<SqlEntity>.Empty.Where(e => true).TagWith("t1");
        var trueSpec2 = QuerySpec<SqlEntity>.Empty.Where(e => true).TagWith("t2");
        var mTrue1 = translator.Translate(trueSpec1);
        var mTrue1Again = translator.Translate(trueSpec1);
        var mTrue2 = translator.Translate(trueSpec2);
        var mTrueAlt = translatorAltSchema.Translate(trueSpec1);
        mTrue1Again.Should().BeSameAs(mTrue1);
        mTrue2.Tag.Should().Be("t2");
        mTrueAlt.SchemaName.Should().Be("sales");

        // Parameterized cache hit: same scalar values, different values, tag change, bounded derived hit
        var paramScalar = BuildCapturedParamSpec(10, "p1");
        var paramScalar2 = BuildCapturedParamSpec(20, "p1");
        var paramSpecDiffTag = paramScalar2.TagWith("p2");
        var paramSpecBounded = paramScalar2.OrderBy(e => e.Id).Skip(2).Take(5).Distinct();
        var paramSpecCursor = paramScalar2.OrderBy(e => e.Id).Distinct().WithCursor(e => e.Id, 5, CursorDirection.After, 5);

        var r1 = translator.Translate(paramScalar);
        var r1Same = translator.Translate(paramScalar);
        var r2 = translator.Translate(paramScalar2);
        var r2Tag = translator.Translate(paramSpecDiffTag);
        var rBounded = translator.Translate(paramSpecBounded);
        var rBoundedCursor = translator.Translate(paramSpecCursor);

        r1Same.Should().BeSameAs(r1);
        r2.Parameters.Should().NotBeEquivalentTo(r1.Parameters);
        r2Tag.Tag.Should().Be("p2");
        rBounded.Skip.Should().Be(2);
        rBounded.IsDistinct.Should().BeTrue();
        rBounded.Orders.Length.Should().Be(1);
        rBoundedCursor.Skip.Should().BeNull();
        rBoundedCursor.Take.Should().Be(5);
        rBoundedCursor.Orders.Length.Should().Be(1);

        var paramIn1 = QuerySpec<SqlEntity>.Empty.Where(e => new[] { 1, 2 }.Contains(e.Id));
        var paramIn2 = QuerySpec<SqlEntity>.Empty.Where(e => new[] { 3, 4 }.Contains(e.Id));
        translator.Translate(paramIn1).Parameters.Should().NotBeEquivalentTo(translator.Translate(paramIn2).Parameters);

        // Cursor Before auto-order + ascending flip + null cursor value
        var curBeforeNoOrder = translator.Translate(QuerySpec<SqlEntity>.Empty.WithCursor(e => e.Id, 50, CursorDirection.Before, 5));
        curBeforeNoOrder.Orders.Single().Direction.Should().Be(OrderDirection.Descending);

        var curBeforeAscFlip = translator.Translate(QuerySpec<SqlEntity>.Empty.OrderBy(e => e.Id).WithCursor(e => e.Id, 50, CursorDirection.Before, 5));
        curBeforeAscFlip.Orders.Single().Direction.Should().Be(OrderDirection.Descending);

        var nullCursorSpec = QuerySpec<SqlEntity>.Empty with { Cursor = new CursorClause<SqlEntity>(e => e.Id, null, CursorDirection.After) };
        Assert.Throws<InvalidOperationException>(() => translator.Translate(nullCursorSpec));

        // Swapped constants + null comparisons + captured bool + Nullable.Value / HasValue
        bool capturedFlag = false;
        int? nullableVal = 42;
        int? nullableNull = null;
        var opsModel = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e => 10 < e.Id && 10 <= e.Id && 20 > e.Id && 20 >= e.Id)
            .Where(e => e.NullableName == null && e.NullableName != null && e.NullableInt < nullableNull)
            .Where(e => !capturedFlag && capturedFlag && e.NullableInt!.Value == nullableVal!.Value && nullableVal.HasValue && !nullableNull.HasValue));
        opsModel.Filters.Length.Should().Be(3);

        // String wildcards & char Contains + errors
        var wildcardModel = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e => e.Name.Contains("%_\\") && e.Name.Contains('k')));
        wildcardModel.Parameters.Select(p => p.Value).Should().Contain("%\\%\\_\\\\%").And.Contain("%k%");

        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.Contains("a", StringComparison.Ordinal))));
        string? nullPhrase = null;
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.Contains(nullPhrase!))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.StartsWith(nullPhrase!))));

        // Contains error paths
        int[]? nullCollection = null;
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => nullCollection!.Contains(e.Id))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => new[] { 1, 2 }.Contains(e.Id + 1))));
        var customCmp = EqualityComparer<int>.Default;
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => MemoryExtensions.Contains((ReadOnlySpan<int>)new[] { 1 }, e.Id, customCmp))));

        // Nullable.HasValue entity column rejected & unsupported expression node (Conditional)
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.NullableInt.HasValue)));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => (e.Id > 0 ? e.Name : "x") == "y")));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.Length > 0)));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.OrderBy(e => e.Id + 1)));

        // Exhaustive TryExtractConstantValue coverage
        int iv = 10;
        long lv = 100L;
        decimal mv = 12.5m;
        double dv = 4.5;
        float fv = 2.5f;
        short sv = 3;
        var g = Guid.NewGuid();
        var gStr = g.ToString();
        var customConv = new CustomConvertValue(77);
        int? maybeNull = null;
        var holder = new Holder { Value = "ok" };
        Holder? nullHolder = null;
        object boxedNum = 2;

        var constSpec = QuerySpec<SqlEntity>.Empty
            .Where(e =>
                e.Id == (int)customConv &&
                e.Status == (SampleStatus)boxedNum &&
                e.Id == default(int) &&
                e.NullableName == default(string) &&
                e.Id == -iv &&
                e.Id == +iv &&
                e.BigId == -lv &&
                e.Price == -mv &&
                e.Weight == -dv &&
                e.Ratio == -fv &&
                e.Name == Holder.StaticField &&
                e.Name == Holder.StaticProp &&
                e.Name == holder.Value &&
                e.Id == new DefaultableStruct().Value &&
                e.CreatedAt == new DateTime(2025, 1, 2) &&
                e.Id == checked(iv + 2) &&
                e.Id == checked(iv - 2) &&
                e.Id == checked(iv * 2) &&
                e.Id == iv / 2 &&
                e.Id == iv % 3 &&
                e.IsActive == (iv > 1) && e.IsActive == (iv >= 10) && e.IsActive == (iv < 20) && e.IsActive == (iv <= 10) && e.IsActive == (iv == 10) && e.IsActive == (iv != 9) &&
                e.BigId == (lv + 2L - 1L) * 2L / 2L % 7L &&
                e.IsActive == (lv == 100L) && e.IsActive == (lv != 99L) &&
                e.Price == (mv + 1.5m - 0.5m) * 2m / 2m % 5m &&
                e.IsActive == (mv == 12.5m) && e.IsActive == (mv != 1m) &&
                e.Weight == (dv + 1.5 - 0.5) * 2.0 / 2.0 % 3.0 &&
                e.Id == (maybeNull ?? 9) &&
                e.IsActive == (maybeNull == null) && e.IsActive == (maybeNull != 1) &&
                e.Id == Math.Abs(-5) &&
                e.CreatedOffset == DateTimeOffset.UnixEpoch &&
                e.Duration == TimeSpan.FromSeconds(5) &&
                e.BirthDate == DateOnly.FromDayNumber(10) &&
                e.AlarmTime == TimeOnly.MinValue &&
                e.ExternalId == Guid.Parse(gStr) &&
                e.Price == decimal.Round(1.23m, 1) &&
                e.Id == Convert.ToInt32("12"))
            .Where(e =>
                new[] { 1, 2 }.Contains(e.Id) &&
                new[] { 1L, 2L }.Contains(e.BigId) &&
                new[] { "a", "b" }.Contains(e.Name) &&
                new[] { g }.Contains(e.ExternalId) &&
                new[] { 1m, 2m }.Contains(e.Price) &&
                new[] { (short)1, (short)2 }.Contains(e.SmallId) &&
                new[] { (byte)1, (byte)2 }.Contains(e.TinyId) &&
                Enumerable.Empty<int>().Contains(e.Id) &&
                Array.Empty<int>().Contains(e.Id));

        var constModel = translator.Translate(constSpec);
        constModel.Parameters.Length.Should().BeGreaterThan(20);

        // Checked overflow & TargetInvocationException unwrap & null ref & unsupported unary
        var eParam = Expression.Parameter(typeof(SqlEntity), "e");
        var shortNegateExpr = Expression.Lambda<Func<SqlEntity, bool>>(
            Expression.Equal(Expression.Property(eParam, nameof(SqlEntity.SmallId)), Expression.Negate(Expression.Constant(sv))),
            eParam);
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(shortNegateExpr)));

        int intMin = int.MinValue;
        Assert.Throws<OverflowException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == checked(-intMin))));

        int zero = 0;
        Assert.Throws<InvalidOperationException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == maybeNull!.Value)));
        Assert.Throws<InvalidOperationException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name == nullHolder!.Value)));
        string? nullStr = null;
        Assert.Throws<InvalidOperationException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name == nullStr!.Trim())));
        Assert.Throws<FormatException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == Convert.ToInt32("not-an-int"))));
        _ = zero;

        recordedActivities.Should().NotBeEmpty();
        recordedCounters.Should().BeGreaterThan(0);
        recordedDurations.Should().BeGreaterThan(0);
    }

    [Fact]
    public void QuerySpecTranslator_ExactAstValuesArithmeticAndCacheMutation_KillAllMutants()
    {
        QueryPlanCache.Clear();
        var translator = new QuerySpecTranslator<SqlEntity>("sql_entities", schemaName: "dbo");

        // Verify exact operators and flipped column-on-right binary predicates (separate Where clauses => direct BinaryPredicateNode list)
        var flipped = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e => 10 < e.Id)
            .Where(e => 20 <= e.Id)
            .Where(e => 30 > e.Id)
            .Where(e => 40 >= e.Id)
            .Where(e => 50 == e.Id)
            .Where(e => 60 != e.Id));
        var binNodes = flipped.Filters.OfType<BinaryPredicateNode>().ToList();
        binNodes.Select(b => (b.ColumnName, b.Operator)).Should().Equal(
            ("id", SqlBinaryOperator.GreaterThan),
            ("id", SqlBinaryOperator.GreaterThanOrEqual),
            ("id", SqlBinaryOperator.LessThan),
            ("id", SqlBinaryOperator.LessThanOrEqual),
            ("id", SqlBinaryOperator.Equal),
            ("id", SqlBinaryOperator.NotEqual));
        flipped.Parameters.Select(p => p.Value).Should().Equal(10, 20, 30, 40, 50, 60);

        // Verify Nullable<bool> and negated bool / captured bool exact nodes
        bool capTrue = true;
        bool capFalse = false;
        var boolModel = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e => e.IsActive)
            .Where(e => !e.IsActive)
            .Where(e => e.NullableActive == true)
            .Where(e => !capTrue)
            .Where(e => !capFalse)
            .Where(e => capTrue));
        var boolFilters = boolModel.Filters;
        boolFilters.OfType<BinaryPredicateNode>().Select(b => (b.ColumnName, b.Operator)).Should().Equal(
            ("is_active", SqlBinaryOperator.Equal),
            ("is_active", SqlBinaryOperator.Equal),
            ("nullable_active", SqlBinaryOperator.Equal));
        boolFilters.OfType<BooleanConstantPredicateNode>().Select(b => b.Value).Should().Equal(false, true, true);
        boolModel.Parameters.Select(p => p.Value).Should().Equal(true, false, true);

        // Verify exact LIKE escaping & char Contains parameter names/values
        var likeModel = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e => e.Name.Contains('x'))
            .Where(e => e.Name.StartsWith("p_"))
            .Where(e => e.Name.EndsWith("%q")));
        likeModel.Filters.OfType<BinaryPredicateNode>().Select(b => b.EscapeWildcards).Should().Equal(false, true, true);
        likeModel.Parameters.Select(p => p.Value).Should().Equal("%x%", "p\\_%", "%\\%q");

        // Cache hit on literal/static slots ONLY (no display-class closure): triggers TryGetCriteriaPlan -> ExtractNodeParametersOnly!
        var hitNullBool1 = QuerySpec<SqlEntity>.Empty
            .Where(e => !e.IsActive)
            .Where(e => Holder.StaticInt1 < e.Id)
            .Where(e => Holder.StaticArr1.Contains(e.Id))
            .Where(e => Holder.StaticList1.Contains(e.Id))
            .Where(e => e.Name.Contains(Holder.StaticPlain))
            .TagWith("tagA");
        var hitSameParamDiffTag = QuerySpec<SqlEntity>.Empty
            .Where(e => !e.IsActive)
            .Where(e => Holder.StaticInt1 < e.Id)
            .Where(e => Holder.StaticArr1.Contains(e.Id))
            .Where(e => Holder.StaticList1.Contains(e.Id))
            .Where(e => e.Name.Contains(Holder.StaticPlain))
            .TagWith("tagB");
        var hitDiffParamSameTag = QuerySpec<SqlEntity>.Empty
            .Where(e => !e.IsActive)
            .Where(e => Holder.StaticInt2 < e.Id)
            .Where(e => Holder.StaticArr2.Contains(e.Id))
            .Where(e => Holder.StaticList2.Contains(e.Id))
            .Where(e => e.Name.Contains(Holder.StaticPlain2))
            .TagWith("tagB");

        var rHit1 = translator.Translate(hitNullBool1);
        var rHit1Exact = translator.Translate(hitNullBool1);
        var rHitTag = translator.Translate(hitSameParamDiffTag);
        var rHitDiffP = translator.Translate(hitDiffParamSameTag);
        rHit1Exact.Should().BeSameAs(rHit1);
        rHitTag.Tag.Should().Be("tagB");
        rHitTag.Parameters.Select(p => p.Value).Should().Equal(rHit1.Parameters.Select(p => p.Value));
        rHitDiffP.Tag.Should().Be("tagB");
        rHitDiffP.Parameters.Select(p => p.Value).Should().Equal(false, 2, Holder.StaticArr2, Holder.StaticList2, "%plain%");

        // Verify exact computed arithmetic values across int, long, decimal, double, unary negate
        int i = 10;
        long l = 20L;
        decimal m = 12.5m;
        double d = 8.0;
        var arith = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e =>
                e.Id == (i + 3) && e.Id == (i - 3) && e.Id == (i * 3) && e.Id == (i / 2) && e.Id == (i % 4) &&
                e.IsActive == (i == 10) && e.IsActive == (i != 10) && e.IsActive == (i > 9) && e.IsActive == (i >= 10) && e.IsActive == (i < 11) && e.IsActive == (i <= 10) &&
                e.BigId == (l + 5L) && e.BigId == (l - 5L) && e.BigId == (l * 2L) && e.BigId == (l / 4L) && e.BigId == (l % 6L) &&
                e.IsActive == (l == 20L) && e.IsActive == (l != 20L) &&
                e.Price == (m + 2.5m) && e.Price == (m - 2.5m) && e.Price == (m * 2m) && e.Price == (m / 5m) && e.Price == (m % 5m) &&
                e.IsActive == (m == 12.5m) && e.IsActive == (m != 12.5m) &&
                e.Weight == (d + 2.0) && e.Weight == (d - 2.0) && e.Weight == (d * 2.0) && e.Weight == (d / 4.0) && e.Weight == (d % 3.0) &&
                e.Id == -i && e.BigId == -l && e.Price == -m && e.Weight == -d));

        arith.Parameters.Select(p => p.Value).Should().Equal(
            13, 7, 30, 5, 2,
            true, false, true, true, true, true,
            25L, 15L, 40L, 5L, 2L,
            true, false,
            15.0m, 10.0m, 25.0m, 2.5m, 2.5m,
            true, false,
            10.0, 6.0, 16.0, 2.0, 2.0,
            -10, -20L, -12.5m, -8.0);

        // Verify parameterized cache hit preserves param values from SECOND query + updates Tag independently
        var cached1 = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == 111 && e.Name == "aaa").TagWith("first"));
        var cached2 = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == 222 && e.Name == "bbb").TagWith("second"));
        var cached3 = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == 222 && e.Name == "bbb").TagWith("third"));
        cached1.Tag.Should().Be("first");
        cached1.Parameters.Select(p => p.Value).Should().Equal(111, "aaa");
        cached2.Tag.Should().Be("second");
        cached2.Parameters.Select(p => p.Value).Should().Equal(222, "bbb");
        cached3.Tag.Should().Be("third");
        cached3.Parameters.Select(p => p.Value).Should().Equal(222, "bbb");
    }

    [Fact]
    public void SqlShapeExpressionComparer_DirectEqualsAndHashCode_KillAllMutants()
    {
        var cmp = SqlShapeExpressionComparer.Default;

        // Null checks & GetHashCode(null)
        cmp.Equals(null, null).Should().BeTrue();
        cmp.Equals(null, Expression.Constant(1)).Should().BeFalse();
        cmp.Equals(Expression.Constant(1), null).Should().BeFalse();
        cmp.GetHashCode(null).Should().Be(0);

        // MaxDepth (512 allowed vs 513 throws InvalidOperationException) in both Equals and GetHashCode
        Expression BuildUnaryChain(int depth)
        {
            Expression node = Expression.Parameter(typeof(int), "p");
            for (int i = 0; i < depth; i++)
            {
                node = Expression.Negate(node);
            }

            return node;
        }

        var depth512a = BuildUnaryChain(512);
        var depth512b = BuildUnaryChain(512);
        cmp.Equals(depth512a, depth512b).Should().BeTrue();
        cmp.GetHashCode(depth512a).Should().Be(cmp.GetHashCode(depth512b));

        var depth513 = BuildUnaryChain(513);
        Action actEqOver = () => cmp.Equals(depth513, depth513);
        Action actHashOver = () => cmp.GetHashCode(depth513);
        actEqOver.Should().Throw<InvalidOperationException>();
        actHashOver.Should().Throw<InvalidOperationException>();

        // Deep Binary / Member / MethodCall / Lambda chains at boundary 512 vs 513
        Expression BuildDeepBinary(int depth)
        {
            var p = Expression.Parameter(typeof(int), "x");
            Expression e = p;
            for (int i = 0; i < depth; i++)
            {
                e = Expression.Add(e, Expression.Constant(1));
            }

            return e;
        }

        cmp.GetHashCode(BuildDeepBinary(511)).Should().NotBe(0);
        Action deepBinOver = () => cmp.Equals(BuildDeepBinary(513), BuildDeepBinary(513));
        deepBinOver.Should().Throw<InvalidOperationException>();

        // Bool literals vs static-field parameter slots
        var trueConst = Expression.Constant(true);
        var falseConst = Expression.Constant(false);
        var staticBoolMember = Expression.Field(null, typeof(Holder), nameof(Holder.StaticBoolTrue));
        cmp.Equals(trueConst, trueConst).Should().BeTrue();
        cmp.Equals(trueConst, falseConst).Should().BeFalse();
        cmp.GetHashCode(trueConst).Should().NotBe(cmp.GetHashCode(falseConst));
        cmp.Equals(trueConst, staticBoolMember).Should().BeFalse();
        cmp.Equals(staticBoolMember, Expression.Field(null, typeof(Holder), nameof(Holder.StaticBoolTrue))).Should().BeTrue();

        // Bound vs Unbound ParameterExpressions and LambdaExpression arity/types/scoping
        Expression<Func<int, int, int>> lFirst = (a, b) => a;
        Expression<Func<int, int, int>> lFirstOther = (x, y) => x;
        Expression<Func<int, int, int>> lSecond = (x, y) => y;
        Expression<Func<int, int>> lOneArg = a => a;
        Expression<Func<long, long>> lLongArg = a => a;

        cmp.Equals(lFirst, lFirstOther).Should().BeTrue();
        cmp.GetHashCode(lFirst).Should().Be(cmp.GetHashCode(lFirstOther));
        cmp.Equals(lFirst, lSecond).Should().BeFalse();
        cmp.GetHashCode(lFirst).Should().NotBe(cmp.GetHashCode(lSecond));
        cmp.Equals(lOneArg, lFirst).Should().BeFalse();
        cmp.GetHashCode(lOneArg).Should().NotBe(cmp.GetHashCode(lFirst));
        cmp.Equals(lOneArg, lLongArg).Should().BeFalse();
        cmp.GetHashCode(lOneArg).Should().NotBe(cmp.GetHashCode(lLongArg));

        // Nested lambda parameter shadowing & RemoveRange restoration after exiting inner lambda
        var callWithLambda = typeof(SqlMutationCoverageTests).GetMethod(nameof(CallWithLambda), BindingFlags.NonPublic | BindingFlags.Static)!;
        var outerA = Expression.Parameter(typeof(int), "a");
        var innerB = Expression.Parameter(typeof(int), "b");
        var outerX = Expression.Parameter(typeof(int), "x");
        var innerY = Expression.Parameter(typeof(int), "y");
        var nested1 = Expression.Lambda(
            Expression.Add(
                Expression.Call(callWithLambda, outerA, Expression.Lambda<Func<int, int>>(Expression.Add(outerA, innerB), innerB)),
                outerA),
            outerA);
        var nested2 = Expression.Lambda(
            Expression.Add(
                Expression.Call(callWithLambda, outerX, Expression.Lambda<Func<int, int>>(Expression.Add(outerX, innerY), innerY)),
                outerX),
            outerX);
        var nestedDiffAfterPop = Expression.Lambda(
            Expression.Add(
                Expression.Call(callWithLambda, outerX, Expression.Lambda<Func<int, int>>(Expression.Add(outerX, innerY), innerY)),
                innerY),
            outerX);
        cmp.Equals(nested1, nested2).Should().BeTrue();
        cmp.GetHashCode(nested1).Should().Be(cmp.GetHashCode(nested2));
        cmp.Equals(nested1, nestedDiffAfterPop).Should().BeFalse();
        cmp.GetHashCode(nested1).Should().NotBe(cmp.GetHashCode(nestedDiffAfterPop));

        // Unbound ParameterExpression equality & HashCode
        var ub1 = Expression.Parameter(typeof(int), "u1");
        var ub1b = Expression.Parameter(typeof(int), "u1");
        var ub2 = Expression.Parameter(typeof(int), "u2");
        var ubLong = Expression.Parameter(typeof(long), "u1");
        cmp.Equals(ub1, ub1b).Should().BeTrue();
        cmp.GetHashCode(ub1).Should().Be(cmp.GetHashCode(ub1b));
        cmp.Equals(ub1, ub2).Should().BeFalse();
        cmp.GetHashCode(ub1).Should().NotBe(cmp.GetHashCode(ub2));
        cmp.Equals(ub1, ubLong).Should().BeFalse();
        cmp.Equals(
            Expression.Lambda(Expression.Add(outerA, ub1), outerA),
            Expression.Lambda(Expression.Add(outerX, outerX), outerX)).Should().BeFalse();

        // Binary, Unary, Member, MethodCall, Default (Conditional) structural inequality & hashes
        var pe = Expression.Parameter(typeof(SqlEntity), "e");
        var addExpr = Expression.Add(Expression.Property(pe, nameof(SqlEntity.Id)), Expression.Property(pe, nameof(SqlEntity.OtherId)));
        var subExpr = Expression.Subtract(Expression.Property(pe, nameof(SqlEntity.Id)), Expression.Property(pe, nameof(SqlEntity.OtherId)));
        var addDiffRight = Expression.Add(Expression.Property(pe, nameof(SqlEntity.Id)), Expression.Property(pe, nameof(SqlEntity.Id)));
        cmp.Equals(addExpr, subExpr).Should().BeFalse();
        cmp.GetHashCode(addExpr).Should().NotBe(cmp.GetHashCode(subExpr));
        cmp.Equals(addExpr, addDiffRight).Should().BeFalse();
        cmp.GetHashCode(addExpr).Should().NotBe(cmp.GetHashCode(addDiffRight));

        // Custom method BinaryExpression & UnaryExpression
        var customLeft = Expression.Constant(new CustomConvertValue(1));
        var convMethod = typeof(CustomConvertValue).GetMethod("op_Implicit", [typeof(CustomConvertValue)])!;
        var uCustom = Expression.Convert(Expression.Property(pe, nameof(SqlEntity.Name)), typeof(string));
        var uNeg1 = Expression.Negate(Expression.Property(pe, nameof(SqlEntity.Id)));
        var uNeg2 = Expression.Negate(Expression.Property(pe, nameof(SqlEntity.OtherId)));
        cmp.Equals(uNeg1, uNeg2).Should().BeFalse();
        cmp.GetHashCode(uNeg1).Should().NotBe(cmp.GetHashCode(uNeg2));
        cmp.GetHashCode(Expression.MakeUnary(ExpressionType.Convert, customLeft, typeof(int), convMethod)).Should().NotBe(0);

        // MemberExpression with bound/unbound Expression.Parameter vs static MemberExpression
        var mId = Expression.Property(pe, nameof(SqlEntity.Id));
        var mOther = Expression.Property(pe, nameof(SqlEntity.OtherId));
        var mUnbound = Expression.Property(Expression.Parameter(typeof(SqlEntity), "ub"), nameof(SqlEntity.Id));
        cmp.Equals(mId, mOther).Should().BeFalse();
        cmp.GetHashCode(mId).Should().NotBe(cmp.GetHashCode(mOther));
        cmp.Equals(Expression.Lambda(mId, pe), Expression.Lambda(mUnbound, pe)).Should().BeFalse();
        cmp.GetHashCode(mUnbound).Should().NotBe(0);
        cmp.Equals(
            Expression.Property(null, typeof(Holder), nameof(Holder.StaticThrowingProp)),
            Expression.Property(null, typeof(Holder), nameof(Holder.StaticProp))).Should().BeFalse();

        // MethodCallExpression mismatches (method, arg count, object, arg[i])
        var fooMethod = typeof(SqlMutationCoverageTests).GetMethod(nameof(Foo), BindingFlags.NonPublic | BindingFlags.Static)!;
        var barMethod = typeof(SqlMutationCoverageTests).GetMethod(nameof(Bar), BindingFlags.NonPublic | BindingFlags.Static)!;
        var mcFoo = Expression.Call(fooMethod, mId, mOther);
        var mcBar = Expression.Call(barMethod, mId, mOther);
        var mcFooSwap = Expression.Call(fooMethod, mOther, mId);
        var trimMethod = typeof(string).GetMethod(nameof(string.Trim), Type.EmptyTypes)!;
        var padMethod = typeof(string).GetMethod(nameof(string.PadLeft), [typeof(int)])!;
        var mcStr1 = Expression.Call(Expression.Property(pe, nameof(SqlEntity.Name)), trimMethod);
        var mcStr2 = Expression.Call(Expression.Property(pe, nameof(SqlEntity.NullableName)), trimMethod);
        var mcStrPad = Expression.Call(Expression.Property(pe, nameof(SqlEntity.Name)), padMethod, mId);
        cmp.Equals(mcFoo, mcBar).Should().BeFalse();
        cmp.GetHashCode(mcFoo).Should().NotBe(cmp.GetHashCode(mcBar));
        cmp.Equals(mcFoo, mcFooSwap).Should().BeFalse();
        cmp.GetHashCode(mcFoo).Should().NotBe(cmp.GetHashCode(mcFooSwap));
        cmp.Equals(mcStr1, mcStr2).Should().BeFalse();
        cmp.GetHashCode(mcStr1).Should().NotBe(cmp.GetHashCode(mcStr2));
        cmp.Equals(mcStr1, mcStrPad).Should().BeFalse();

        // Default fallback (ConditionalExpression)
        var cond1 = Expression.Condition(Expression.Property(pe, nameof(SqlEntity.IsActive)), Expression.Constant(1), Expression.Constant(2));
        var cond2 = Expression.Condition(Expression.Property(pe, nameof(SqlEntity.IsActive)), Expression.Constant(1), Expression.Constant(3));
        cmp.Equals(cond1, cond1).Should().BeTrue();
        cmp.Equals(cond1, cond2).Should().BeFalse();
        cmp.GetHashCode(cond1).Should().NotBe(cmp.GetHashCode(cond2));

        // Wildcards, nullability, Span<T>/ReadOnlySpan<T> implicit slot classification, and throwing property slot
        var fPlain = Expression.Field(null, typeof(Holder), nameof(Holder.StaticPlain));
        var fWild1 = Expression.Field(null, typeof(Holder), nameof(Holder.StaticWild1));
        var fWild2 = Expression.Field(null, typeof(Holder), nameof(Holder.StaticWild2));
        var fWild3 = Expression.Field(null, typeof(Holder), nameof(Holder.StaticWild3));
        var fNull = Expression.Field(null, typeof(Holder), nameof(Holder.StaticNull));
        var fThrow = Expression.Property(null, typeof(Holder), nameof(Holder.StaticThrowingProp));
        var fNullHolderMember = Expression.Field(Expression.Field(null, typeof(Holder), nameof(Holder.StaticNullHolder)), nameof(Holder.Value));

        cmp.Equals(fPlain, fWild1).Should().BeFalse();
        cmp.GetHashCode(fPlain).Should().NotBe(cmp.GetHashCode(fWild1));
        cmp.Equals(fWild1, fWild2).Should().BeTrue();
        cmp.Equals(fWild1, fWild3).Should().BeTrue();
        cmp.Equals(fPlain, fNull).Should().BeFalse();
        cmp.GetHashCode(fPlain).Should().NotBe(cmp.GetHashCode(fNull));
        cmp.Equals(fThrow, fPlain).Should().BeFalse();
        cmp.GetHashCode(fThrow).Should().NotBe(0);
        cmp.Equals(fNullHolderMember, fPlain).Should().BeFalse();
        cmp.GetHashCode(fNullHolderMember).Should().NotBe(0);

        // Span<int> / ReadOnlySpan<int> op_Implicit slot shapes
        var roSpanImplicit = typeof(ReadOnlySpan<int>).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == "op_Implicit" && m.GetParameters()[0].ParameterType == typeof(int[]));
        var rwSpanImplicit = typeof(Span<int>).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == "op_Implicit" && m.GetParameters()[0].ParameterType == typeof(int[]));
        var fArr1 = Expression.Field(null, typeof(Holder), nameof(Holder.StaticArr1));
        var fArr2 = Expression.Field(null, typeof(Holder), nameof(Holder.StaticArr2));
        var spanRo1 = Expression.Call(roSpanImplicit, fArr1);
        var spanRo2 = Expression.Call(roSpanImplicit, fArr2);
        var spanRw1 = Expression.Call(rwSpanImplicit, fArr1);
        var spanRw2 = Expression.Call(rwSpanImplicit, fArr2);
        cmp.Equals(spanRo1, spanRo2).Should().BeTrue();
        cmp.GetHashCode(spanRo1).Should().Be(cmp.GetHashCode(spanRo2));
        cmp.Equals(spanRw1, spanRw2).Should().BeTrue();
        cmp.GetHashCode(spanRw1).Should().Be(cmp.GetHashCode(spanRw2));

        // Compound parameter-referencing trees (not classified as slots)
        Expression<Func<SqlEntity, bool>> compound1 = e => (-e.Id + 1) > 0 && e.Name.Trim().Length > 0 && (e.IsActive ? 1 : 2) > 0;
        Expression<Func<SqlEntity, bool>> compound2 = e => (-e.Id + 1) > 0 && e.Name.Trim().Length > 0 && (e.IsActive ? 1 : 2) > 0;
        cmp.Equals(compound1, compound2).Should().BeTrue();
        cmp.GetHashCode(compound1).Should().Be(cmp.GetHashCode(compound2));
    }

    [Fact]
    public void QuerySpecTranslator_TelemetryErrorsNullableUnaryAndSpan_KillAllMutants()
    {
        QueryPlanCache.Clear();

        var durations = new List<double>();
        long translationCount = 0;
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == Diagnostics.SpecificationDiagnostics.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<double>((inst, value, _, _) =>
        {
            if (inst.Name == Diagnostics.SpecificationDiagnostics.SqlTranslationDuration.Name)
            {
                durations.Add(value);
            }
        });
        meterListener.SetMeasurementEventCallback<long>((inst, value, _, _) =>
        {
            if (inst.Name == Diagnostics.SpecificationDiagnostics.SqlTranslations.Name)
            {
                translationCount += value;
            }
        });
        meterListener.Start();

        var activityStatuses = new List<(ActivityStatusCode Status, string? Desc)>();
        using var activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == Diagnostics.SpecificationDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => activityStatuses.Add((activity.Status, activity.StatusDescription))
        };
        ActivitySource.AddActivityListener(activityListener);

        // NUL char argument guards with exact messages
        Action nullTable = () => _ = new QuerySpecTranslator<SqlEntity>("tbl\0x");
        Action nullSchema = () => _ = new QuerySpecTranslator<SqlEntity>("tbl", schemaName: "sch\0x");
        nullTable.Should().Throw<ArgumentException>().WithMessage("*Table name cannot contain null characters*");
        nullSchema.Should().Throw<ArgumentException>().WithMessage("*Schema name cannot contain null characters*");

        var translator = new QuerySpecTranslator<SqlEntity>("sql_entities", schemaName: "dbo");

        // RecordMetrics across: (1) empty spec miss, (2) empty spec hit, (3) criteria miss, (4) criteria hit, (5) full query with order/skip
        _ = translator.Translate(QuerySpec<SqlEntity>.Empty);
        _ = translator.Translate(QuerySpec<SqlEntity>.Empty);
        _ = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == 10));
        _ = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == 20));
        _ = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == 30).OrderBy(e => e.Id).Take(5));
        translationCount.Should().Be(5);
        durations.Should().HaveCount(5);
        durations.Should().OnlyContain(d => d >= 0 && d < 60_000.0);

        // Error telemetry status when translation fails (e.g. cursor null or unsupported predicate)
        Action failNullCursor = () => translator.Translate(QuerySpec<SqlEntity>.Empty with { Cursor = new CursorClause<SqlEntity>(e => e.NullableName!, null, CursorDirection.After) });
        failNullCursor.Should().Throw<InvalidOperationException>().WithMessage("*Cursor value cannot be null*");
        activityStatuses.Last().Status.Should().Be(ActivityStatusCode.Error);

        // Cursor Before auto-direction Descending vs After Ascending + NullableHasValue failure
        var beforeAuto = translator.Translate(QuerySpec<SqlEntity>.Empty.WithCursor(e => e.Id, 50, CursorDirection.Before, 5));
        beforeAuto.Orders.Should().ContainSingle().Which.Direction.Should().Be(OrderDirection.Descending);
        var afterAuto = translator.Translate(QuerySpec<SqlEntity>.Empty.WithCursor(e => e.Id, 50, CursorDirection.After, 5));
        afterAuto.Orders.Should().ContainSingle().Which.Direction.Should().Be(OrderDirection.Ascending);

        Action hasValFail = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.NullableInt!.HasValue == true));
        hasValFail.Should().Throw<NotSupportedException>();

        // Non-direct boolean member NOT on entity & Convert(bool) failure
        Action nonDirectBoolFail = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => !(e.Name.Length > 0 && e.IsActive) && !e.Name.Equals("a")));
        _ = nonDirectBoolFail;
        Action boolMemberOnSub = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => !e.NullableActive!.Value));
        boolMemberOnSub.Should().NotThrow();

        // Constant AST folding: Default(DefaultableStruct), checked unary negate long/int overflow, decimal binary via MakeBinary/Method, null binary Coalesce/Equal/NotEqual
        var p = Expression.Parameter(typeof(SqlEntity), "e");
        long lVal = 5L;
        decimal decVal = 4m;
        float fltVal = 2.5f;
        var ast = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e => e.BigId == -lVal)
            .Where(e => e.Price == -decVal)
            .Where(e => e.Ratio == -fltVal)
            .Where(e => e.NullableName == ((string?)null ?? "fallback"))
            .Where(e => e.IsActive == ((string?)null == (string?)null))
            .Where(e => e.IsActive == ((string?)null != "x"))
            .Where(e => e.IsActive == ((string?)null != (string?)null))
            .Where(e => e.Status == (SampleStatus)1));
        ast.Parameters.Select(x => x.Value).Should().Equal(-5L, -4m, -2.5f, "fallback", true, true, false, 1);

        // Checked negate overflow on long.MinValue & int.MinValue
        var minLong = long.MinValue;
        var minInt = int.MinValue;
        Action checkedNegLong = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(p, nameof(SqlEntity.BigId)), Expression.NegateChecked(Expression.Constant(minLong))),
                p)));
        Action checkedNegInt = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(p, nameof(SqlEntity.Id)), Expression.NegateChecked(Expression.Constant(minInt))),
                p)));
        checkedNegLong.Should().Throw<OverflowException>();
        checkedNegInt.Should().Throw<OverflowException>();

        // Checked binary overflow (AddChecked, SubtractChecked, MultiplyChecked) + > vs >= and < vs <= boundary checks
        Action addOverflow = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(p, nameof(SqlEntity.Id)), Expression.AddChecked(Expression.Constant(int.MaxValue), Expression.Constant(1))),
                p)));
        Action subOverflow = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(p, nameof(SqlEntity.Id)), Expression.SubtractChecked(Expression.Constant(int.MinValue), Expression.Constant(1))),
                p)));
        Action mulOverflow = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(p, nameof(SqlEntity.Id)), Expression.MultiplyChecked(Expression.Constant(int.MaxValue), Expression.Constant(2))),
                p)));
        addOverflow.Should().Throw<OverflowException>();
        subOverflow.Should().Throw<OverflowException>();
        mulOverflow.Should().Throw<OverflowException>();

        var cmpBoundary = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e => e.IsActive == (Holder.StaticInt1 > 1))
            .Where(e => e.IsActive == (Holder.StaticInt1 < 1))
            .Where(e => e.BigId == (Holder.StaticInt1 + 5L))
            .Where(e => e.BigId == (10L + 5L)));
        cmpBoundary.Parameters.Select(x => x.Value).Should().Equal(false, false, 6L, 15L);

        // Nullable<int>.HasValue (null vs value) and Nullable<int>.Value (null throws, value extracts)
        int? nullCap = null;
        int? someCap = 42;
        var nullableCapRes = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e => e.IsActive == nullCap.HasValue)
            .Where(e => e.IsActive == someCap.HasValue)
            .Where(e => e.Id == someCap.Value));
        nullableCapRes.Parameters.Select(x => x.Value).Should().Equal(false, true, 42);

        Action nullValFail = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == nullCap!.Value));
        nullValFail.Should().Throw<InvalidOperationException>().WithMessage("*Nullable captured value is null*");

        // Constant extraction failures (untranslatable constant expression message & Null target method call)
        Action nonConstParam = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(p, nameof(SqlEntity.Id)), Expression.Constant(1).Type == typeof(int) ? Expression.Block(Expression.Constant(1)) : Expression.Constant(1)),
                p)));
        nonConstParam.Should().Throw<NotSupportedException>().WithMessage("*cannot be evaluated to a SQL parameter constant*");

        Action nullTargetCall = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            e => e.Name == Holder.StaticNull!.Trim()));
        nullTargetCall.Should().Throw<InvalidOperationException>().WithMessage("*Null target while evaluating constant method*");

        // MemoryExtensions.Contains 3-arg (.NET 10+) & Enumerable.Contains 3-arg with EqualityComparer<int>.Default throw NotSupportedException
        var memContains3Def = typeof(MemoryExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .FirstOrDefault(m => m.IsGenericMethodDefinition && m.Name == nameof(MemoryExtensions.Contains) && m.GetParameters().Length == 3);
        var roSpanImplicit = typeof(ReadOnlySpan<int>).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == "op_Implicit" && m.GetParameters()[0].ParameterType == typeof(int[]));
        if (memContains3Def is not null)
        {
            var span3Call = Expression.Call(
                memContains3Def.MakeGenericMethod(typeof(int)),
                Expression.Call(roSpanImplicit, Expression.Field(null, typeof(Holder), nameof(Holder.StaticArr1))),
                Expression.Property(p, nameof(SqlEntity.Id)),
                Expression.Constant(EqualityComparer<int>.Default));
            Action span3Act = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(Expression.Lambda<Func<SqlEntity, bool>>(span3Call, p)));
            span3Act.Should().Throw<NotSupportedException>().WithMessage("*Contains() with a custom IEqualityComparer*");
        }
        else
        {
            Action enum3Act = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => Holder.StaticArr1.Contains(e.Id, EqualityComparer<int>.Default)));
            enum3Act.Should().Throw<NotSupportedException>();
        }

        // Span<int> implicit conversion inside Contains
        var rwSpanImplicit = typeof(Span<int>).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == "op_Implicit" && m.GetParameters()[0].ParameterType == typeof(int[]));
        var memContains2 = typeof(MemoryExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.IsGenericMethodDefinition && m.Name == nameof(MemoryExtensions.Contains) && m.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(int));
        var span2Call = Expression.Call(
            memContains2,
            Expression.Call(rwSpanImplicit, Expression.Field(null, typeof(Holder), nameof(Holder.StaticArr1))),
            Expression.Property(p, nameof(SqlEntity.Id)));
        var span2Res = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(Expression.Lambda<Func<SqlEntity, bool>>(span2Call, p)));
        span2Res.Filters.Should().ContainSingle().Which.Should().BeOfType<InPredicateNode>();

        // Byte[] NewArrayInit & DateTimeOffset / TimeOnly / Enumerable.Empty safe constant methods & Convert(enum/int)
        var arrAndSafe = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e => new byte[] { 7, 8 }.Contains(e.TinyId))
            .Where(e => Enumerable.Empty<int>().Contains(e.Id))
            .Where(e => e.CreatedOffset == DateTimeOffset.Parse("2026-01-01T00:00:00Z"))
            .Where(e => e.AlarmTime == TimeOnly.Parse("12:30:00")));
        arrAndSafe.Parameters.Should().HaveCount(4);

        // QuerySpecTranslator Between/Range/FullText null bound checks
        var ftNode = new FullTextPredicateNode("col", "p1");
        ftNode.ColumnName.Should().Be("col");
        ftNode.ParameterName.Should().Be("p1");

        Action betweenNullLower = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.NullableName!.Between(null!, "z")));
        Action betweenNullUpper = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.NullableName!.Between("a", null!)));
        Action ftNullPhrase = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.MatchesFullText(null!)));
        Action rangeNullLower = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.NullableName!.InRange(null!, "z")));
        Action rangeNullUpper = () => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.NullableName!.InRange("a", null!)));
        betweenNullLower.Should().Throw<NotSupportedException>();
        betweenNullUpper.Should().Throw<NotSupportedException>();
        ftNullPhrase.Should().Throw<NotSupportedException>();
        rangeNullLower.Should().Throw<NotSupportedException>();
        rangeNullUpper.Should().Throw<NotSupportedException>();

        // Static field & static property extraction + Default(DefaultableStruct)
        var staticAndDefault = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e => e.Name == Holder.StaticField)
            .Where(e => e.Name == Holder.StaticProp));
        staticAndDefault.Parameters.Select(x => x.Value).Should().Equal("static_field", "static_prop");

        // Direct Expression.Default(typeof(DefaultableStruct)) inside specification expression
        var defExpr = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(
                    Expression.Property(p, nameof(SqlEntity.Id)),
                    Expression.Property(Expression.Default(typeof(DefaultableStruct)), nameof(DefaultableStruct.Value))),
                p)));
        defExpr.Parameters.Select(x => x.Value).Should().Equal(0);
    }

    [Fact]
    public void Sql_RemainingComparerAndTranslator_KillAllMutants()
    {
        var cmp = SqlShapeExpressionComparer.Default;

        // 1. Depth 512 ok vs 513 throws across Binary, Member, MethodCall, Lambda
        var pInt = Expression.Parameter(typeof(int), "x");
        var pEnt = Expression.Parameter(typeof(SqlEntity), "e");
        Expression BuildMemberWrap(int levels)
        {
            // Uses string.Empty? Needs MemberExpression depth: chain Nullable<Holder> or DummyNode? Use Binary/MethodCall/Unary/Lambda!
            Expression cur = pInt;
            for (int i = 0; i < levels; i++) cur = Expression.Add(cur, pInt);
            return cur;
        }

        cmp.Equals(BuildMemberWrap(512), BuildMemberWrap(512)).Should().BeTrue();
        cmp.GetHashCode(BuildMemberWrap(512)).Should().NotBe(0);
        Assert.Throws<InvalidOperationException>(() => cmp.Equals(BuildMemberWrap(513), BuildMemberWrap(513)));
        Assert.Throws<InvalidOperationException>(() => cmp.GetHashCode(BuildMemberWrap(513)));

        var absMethod = typeof(Math).GetMethod(nameof(Math.Abs), [typeof(int)])!;
        Expression BuildCallWrap(int levels)
        {
            Expression cur = pInt;
            for (int i = 0; i < levels; i++) cur = Expression.Call(absMethod, cur);
            return cur;
        }

        cmp.Equals(BuildCallWrap(512), BuildCallWrap(512)).Should().BeTrue();
        cmp.GetHashCode(BuildCallWrap(512)).Should().NotBe(0);
        Assert.Throws<InvalidOperationException>(() => cmp.Equals(BuildCallWrap(513), BuildCallWrap(513)));
        Assert.Throws<InvalidOperationException>(() => cmp.GetHashCode(BuildCallWrap(513)));

        var boxType = typeof(SqlMutationCoverageTests).GetMethod(nameof(IdentityStr), BindingFlags.NonPublic | BindingFlags.Static)!;
        var pStr = Expression.Parameter(typeof(string), "s");
        Expression BuildMemberPropertyWrap(int levels)
        {
            Expression cur = pEnt;
            // Chain MemberExpression via Self on NestedHolder? Wait: Binary depth + 1 trailing MemberExpression at depth 512!
            return cur;
        }

        _ = boxType;
        _ = pStr;
        _ = BuildMemberPropertyWrap(0);

        // Trailing Member / MethodCall / Lambda right AT depth 512 vs 513
        var memberAt512 = Expression.Property(pEnt, nameof(SqlEntity.Id));
        var memberAt511Left = BuildMemberWrap(511);
        var binPlusMemberOk = Expression.Add(memberAt511Left, memberAt512);
        cmp.Equals(binPlusMemberOk, binPlusMemberOk).Should().BeTrue();
        var binPlusMemberOver = Expression.Add(BuildMemberWrap(512), memberAt512);
        Assert.Throws<InvalidOperationException>(() => cmp.Equals(binPlusMemberOver, binPlusMemberOver));
        Assert.Throws<InvalidOperationException>(() => cmp.GetHashCode(binPlusMemberOver));

        // 2. Multi-parameter (bindings.Count == 2) inside ContainsParam / EqualsParameter / ReferencesBoundParameter
        Expression<Func<int, int, int>> fnAB = (a, b) => Foo(a, b);
        Expression<Func<int, int, int>> fnXY = (x, y) => Foo(x, y);
        Expression<Func<int, int, int>> fnA1 = (x, y) => Foo(x, 1);
        Expression<Func<int, int, int>> fn1B = (x, y) => Foo(1, y);
        Expression<Func<int, int, int>> fnYX = (x, y) => Foo(y, x);
        cmp.Equals(fnAB, fnXY).Should().BeTrue();
        cmp.GetHashCode(fnAB).Should().Be(cmp.GetHashCode(fnXY));
        cmp.Equals(fnAB, fnA1).Should().BeFalse();
        cmp.GetHashCode(fnAB).Should().NotBe(cmp.GetHashCode(fnA1));
        cmp.Equals(fnAB, fn1B).Should().BeFalse();
        cmp.GetHashCode(fnAB).Should().NotBe(cmp.GetHashCode(fn1B));
        cmp.Equals(fnAB, fnYX).Should().BeFalse();
        cmp.GetHashCode(fnAB).Should().NotBe(cmp.GetHashCode(fnYX));

        // Bound-parameter subtrees MUST NOT match same-typed Constants
        Expression<Func<SqlEntity, bool>> paramBin = e => e.Id == (e.Id + 1);
        Expression<Func<SqlEntity, bool>> constBin = e => e.Id == 1;
        Expression<Func<SqlEntity, bool>> paramUnary = e => e.Id == -e.Id;
        Expression<Func<SqlEntity, bool>> paramCond = e => e.Id == (e.IsActive ? e.Id : 1);
        Expression<Func<SqlEntity, bool>> paramCall = e => e.Id == Bar(1, e.Id);
        cmp.Equals(paramBin, constBin).Should().BeFalse();
        cmp.GetHashCode(paramBin).Should().NotBe(cmp.GetHashCode(constBin));
        cmp.Equals(paramUnary, constBin).Should().BeFalse();
        cmp.GetHashCode(paramUnary).Should().NotBe(cmp.GetHashCode(constBin));
        cmp.Equals(paramCond, constBin).Should().BeFalse();
        cmp.GetHashCode(paramCond).Should().NotBe(cmp.GetHashCode(constBin));
        cmp.Equals(paramCall, constBin).Should().BeFalse();
        cmp.GetHashCode(paramCall).Should().NotBe(cmp.GetHashCode(constBin));

        // 3. Hash differentiation for node.Type, unbound -1, b.Method, u.Method
        cmp.GetHashCode(Expression.Constant(1)).Should().NotBe(cmp.GetHashCode(Expression.Constant(1L)));
        cmp.GetHashCode(Expression.Constant(null, typeof(string))).Should().NotBe(cmp.GetHashCode(Expression.Constant(null, typeof(int?))));
        cmp.GetHashCode(Expression.Parameter(typeof(int), "p")).Should().NotBe(cmp.GetHashCode(Expression.Parameter(typeof(long), "p")));
        var anonP = Expression.Parameter(typeof(int));
        cmp.GetHashCode(anonP).Should().NotBe(cmp.GetHashCode(Expression.Lambda(pInt, pInt).Body));
        var mAddFoo = typeof(SqlMutationCoverageTests).GetMethod(nameof(Foo), BindingFlags.NonPublic | BindingFlags.Static)!;
        var mAddBar = typeof(SqlMutationCoverageTests).GetMethod(nameof(Bar), BindingFlags.NonPublic | BindingFlags.Static)!;
        cmp.Equals(
            Expression.MakeBinary(ExpressionType.Add, pInt, pInt, false, mAddFoo),
            Expression.MakeBinary(ExpressionType.Add, pInt, pInt, false, mAddBar)).Should().BeFalse();
        cmp.GetHashCode(Expression.MakeBinary(ExpressionType.Add, pInt, pInt, false, mAddFoo))
            .Should().NotBe(cmp.GetHashCode(Expression.MakeBinary(ExpressionType.Add, pInt, pInt, false, mAddBar)));
        var pCustom = Expression.Parameter(typeof(CustomConvertValue), "c");
        var convMethod = typeof(CustomConvertValue).GetMethod("op_Implicit", [typeof(CustomConvertValue)])!;
        cmp.Equals(
            Expression.Convert(pCustom, typeof(int), convMethod),
            Expression.Convert(pInt, typeof(int))).Should().BeFalse();

        // 4. Non-null instance Holder member vs StaticPlain & 2-param (StaticInt1 + k) bound-param checks
        string localStr1 = "abc";
        string localStr2 = "def";
        string? localStrNull = null;
        Expression<Func<string>> g1 = () => localStr1;
        Expression<Func<string>> g2 = () => localStr2;
        Expression<Func<string?>> gNull = () => localStrNull;
        var staticPlainField = Expression.Field(null, typeof(Holder), nameof(Holder.StaticPlain));
        var nonNullStaticChain = Expression.Field(Expression.Field(null, typeof(Holder), nameof(Holder.StaticNonNullHolder)), nameof(Holder.Value));
        var nullHolderMember = Expression.Field(Expression.Field(null, typeof(Holder), nameof(Holder.StaticNullHolder)), nameof(Holder.Value));
        var nullConstTarget = Expression.Field(Expression.Constant(null, typeof(Holder)), nameof(Holder.Value));
        cmp.Equals(nonNullStaticChain, staticPlainField).Should().BeTrue();
        cmp.Equals(
            Expression.Property(null, typeof(Holder), nameof(Holder.StaticProp)),
            staticPlainField).Should().BeFalse();
        cmp.Equals(
            Expression.Property(null, typeof(Holder), nameof(Holder.StaticProp)),
            Expression.Field(null, typeof(Holder), nameof(Holder.StaticWild2))).Should().BeTrue();
        cmp.Equals(g1.Body, g2.Body).Should().BeTrue();
        cmp.GetHashCode(g1.Body).Should().Be(cmp.GetHashCode(g2.Body));
        cmp.Equals(g1.Body, staticPlainField).Should().BeTrue();
        cmp.GetHashCode(g1.Body).Should().Be(cmp.GetHashCode(staticPlainField));
        cmp.Equals(gNull.Body, g1.Body).Should().BeFalse();
        cmp.GetHashCode(gNull.Body).Should().NotBe(cmp.GetHashCode(g1.Body));
        var convLong1 = Expression.Convert(Expression.Constant(1), typeof(long));
        var convLong2 = Expression.Convert(Expression.Constant(2), typeof(long));
        cmp.Equals(convLong1, convLong2).Should().BeTrue();
        cmp.GetHashCode(convLong1).Should().Be(cmp.GetHashCode(convLong2));
        var convObjNull = Expression.Convert(Expression.Constant(null, typeof(string)), typeof(object));
        var convObjStr = Expression.Convert(Expression.Constant("a"), typeof(object));
        cmp.Equals(convObjNull, convObjStr).Should().BeFalse();
        cmp.GetHashCode(convObjNull).Should().NotBe(cmp.GetHashCode(convObjStr));
        var convBoolT = Expression.Convert(Expression.Constant(true), typeof(bool));
        var convBoolF = Expression.Convert(Expression.Constant(false), typeof(bool));
        cmp.Equals(convBoolT, convBoolF).Should().BeFalse();
        cmp.GetHashCode(convBoolT).Should().NotBe(cmp.GetHashCode(convBoolF));
        cmp.Equals(Expression.Constant(true), Expression.Constant(false)).Should().BeFalse();
        cmp.Equals(g1.Body, nullHolderMember).Should().BeFalse();
        cmp.Equals(nullHolderMember, staticPlainField).Should().BeFalse();
        cmp.Equals(nullConstTarget, nullConstTarget).Should().BeTrue();
        cmp.Equals(nullConstTarget, staticPlainField).Should().BeFalse();

        // RemoveRange sibling lambda pop (L123, L244) & same-name unbound vs bound (L147) & HashCore -1 vs +1 (L224)
        var callWithLambda = typeof(SqlMutationCoverageTests).GetMethod(nameof(CallWithLambda), BindingFlags.NonPublic | BindingFlags.Static)!;
        var fooM = typeof(SqlMutationCoverageTests).GetMethod(nameof(Foo), BindingFlags.NonPublic | BindingFlags.Static)!;
        var lamA = Expression.Parameter(typeof(int), "a");
        var lamB = Expression.Parameter(typeof(int), "b");
        var lamC = Expression.Parameter(typeof(int), "c");
        var lamX = Expression.Parameter(typeof(int), "x");
        var lamY = Expression.Parameter(typeof(int), "y");
        var lamZ = Expression.Parameter(typeof(int), "z");
        var ubSameB = Expression.Parameter(typeof(int), "b");
        var sibPop1 = Expression.Lambda(
            Expression.Call(
                fooM,
                Expression.Call(callWithLambda, Expression.Constant(1), Expression.Lambda<Func<int, int>>(lamB, lamB)),
                Expression.Call(callWithLambda, Expression.Constant(1), Expression.Lambda<Func<int, int>>(lamB, lamC))),
            lamA);
        var sibPop2 = Expression.Lambda(
            Expression.Call(
                fooM,
                Expression.Call(callWithLambda, Expression.Constant(1), Expression.Lambda<Func<int, int>>(lamY, lamY)),
                Expression.Call(callWithLambda, Expression.Constant(1), Expression.Lambda<Func<int, int>>(ubSameB, lamZ))),
            lamX);
        cmp.Equals(sibPop1, sibPop2).Should().BeTrue();
        cmp.GetHashCode(sibPop1).Should().Be(cmp.GetHashCode(sibPop2));

        var ubNamedX = Expression.Parameter(typeof(int), "x");
        var boundNamedX = Expression.Parameter(typeof(int), "x");
        cmp.Equals(
            Expression.Lambda(boundNamedX, boundNamedX),
            Expression.Lambda(ubNamedX, Expression.Parameter(typeof(int), "p"))).Should().BeFalse();

        var anonUb = Expression.Parameter(typeof(int));
        var anonP0 = Expression.Parameter(typeof(int));
        var anonP1 = Expression.Parameter(typeof(int));
        var hashUbNested = Expression.Lambda(Expression.Lambda(anonUb, anonP1), anonP0);
        var hashB1Nested = Expression.Lambda(Expression.Lambda(anonP1, anonP1), anonP0);
        cmp.GetHashCode(hashUbNested).Should().NotBe(cmp.GetHashCode(hashB1Nested));

        // Depth 512/513 on Binary.Right (L85, L252), Lambda (L82, L240), Member.Expression (L89, L262), MethodCall.Object (L270)
        Expression BuildBinRight(int n) { Expression c = pInt; for (int i = 0; i < n; i++) c = Expression.Add(pInt, c); return c; }
        cmp.Equals(BuildBinRight(512), BuildBinRight(512)).Should().BeTrue();
        cmp.GetHashCode(BuildBinRight(512)).Should().NotBe(0);
        Assert.Throws<InvalidOperationException>(() => cmp.Equals(BuildBinRight(513), BuildBinRight(513)));
        Assert.Throws<InvalidOperationException>(() => cmp.GetHashCode(BuildBinRight(513)));

        var idEntM = typeof(SqlMutationCoverageTests).GetMethod(nameof(IdentityEnt), BindingFlags.NonPublic | BindingFlags.Static)!;
        Expression entDepth = pEnt;
        for (int i = 0; i < 511; i++) entDepth = Expression.Call(idEntM, entDepth);
        var entMemOk = Expression.Property(entDepth, nameof(SqlEntity.Id)); // Member at 511 -> expr 512 ok
        var entMemOver = Expression.Property(Expression.Call(idEntM, entDepth), nameof(SqlEntity.Id)); // Member at 512 -> expr 513 throws
        cmp.Equals(entMemOk, entMemOk).Should().BeTrue();
        cmp.GetHashCode(entMemOk).Should().NotBe(0);
        Assert.Throws<InvalidOperationException>(() => cmp.Equals(entMemOver, entMemOver));
        Assert.Throws<InvalidOperationException>(() => cmp.GetHashCode(entMemOver));

        var trimM = typeof(string).GetMethod(nameof(string.Trim), Type.EmptyTypes)!;
        Expression strDepth = Expression.Property(pEnt, nameof(SqlEntity.Name));
        for (int i = 0; i < 510; i++) strDepth = Expression.Call(boxType, strDepth);
        var callObjOk = Expression.Call(strDepth, trimM);
        var callObjOver = Expression.Call(Expression.Call(boxType, strDepth), trimM);
        cmp.Equals(callObjOk, callObjOk).Should().BeTrue();
        cmp.GetHashCode(callObjOk).Should().NotBe(0);
        Assert.Throws<InvalidOperationException>(() => cmp.Equals(callObjOver, callObjOver));
        Assert.Throws<InvalidOperationException>(() => cmp.GetHashCode(callObjOver));

        var lamWrapOk = Expression.Lambda(BuildBinRight(511), pInt);
        var lamWrapOver = Expression.Lambda(BuildBinRight(512), pInt);
        cmp.Equals(lamWrapOk, lamWrapOk).Should().BeTrue();
        cmp.GetHashCode(lamWrapOk).Should().NotBe(0);
        Assert.Throws<InvalidOperationException>(() => cmp.Equals(lamWrapOver, lamWrapOver));
        Assert.Throws<InvalidOperationException>(() => cmp.GetHashCode(lamWrapOver));

        Expression<Func<SqlEntity, int, bool>> twoParamFoo = (e, k) => Foo(Holder.StaticInt1, k) == 0;
        Expression<Func<SqlEntity, int, bool>> twoParamFooStatic = (e, k) => Foo(Holder.StaticInt1, Holder.StaticInt2) == 0;
        Expression<Func<SqlEntity, int, bool>> twoParamAdd = (e, k) => (Holder.StaticInt1 + k) == 0;
        Expression<Func<SqlEntity, int, bool>> twoParamAddStatic = (e, k) => (Holder.StaticInt1 + Holder.StaticInt2) == 0;
        Expression<Func<SqlEntity, int, bool>> twoParamContainsObj = (e, k) => e.Name.Contains(Holder.StaticPlain) == true;
        Expression<Func<SqlEntity, int, bool>> twoParamContainsStatic = (e, k) => Holder.StaticPlain.Contains(Holder.StaticPlain) == true;
        cmp.Equals(twoParamFoo, twoParamFooStatic).Should().BeFalse();
        cmp.GetHashCode(twoParamFoo).Should().NotBe(cmp.GetHashCode(twoParamFooStatic));
        cmp.Equals(twoParamAdd, twoParamAddStatic).Should().BeFalse();
        cmp.GetHashCode(twoParamAdd).Should().NotBe(cmp.GetHashCode(twoParamAddStatic));
        cmp.Equals(twoParamContainsObj, twoParamContainsStatic).Should().BeFalse();
        cmp.GetHashCode(twoParamContainsObj).Should().NotBe(cmp.GetHashCode(twoParamContainsStatic));

        var roSpanImplicit = typeof(ReadOnlySpan<int>).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == "op_Implicit" && m.GetParameters()[0].ParameterType == typeof(int[]));
        var rwSpanImplicit = typeof(Span<int>).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == "op_Implicit" && m.GetParameters()[0].ParameterType == typeof(int[]));
        var spanRoField1 = Expression.Call(roSpanImplicit, Expression.Field(null, typeof(Holder), nameof(Holder.StaticArr1)));
        var spanRoField2 = Expression.Call(roSpanImplicit, Expression.Field(null, typeof(Holder), nameof(Holder.StaticArr2)));
        var spanRwField1 = Expression.Call(rwSpanImplicit, Expression.Field(null, typeof(Holder), nameof(Holder.StaticArr1)));
        var spanRwField2 = Expression.Call(rwSpanImplicit, Expression.Field(null, typeof(Holder), nameof(Holder.StaticArr2)));
        cmp.Equals(spanRoField1, spanRoField2).Should().BeTrue();
        cmp.Equals(spanRwField1, spanRwField2).Should().BeTrue();

        // 5. QuerySpecTranslator tag transitions (tagA -> null & null -> tagA), left-column cache hit, invalid overloads/bounds + error messages
        QueryPlanCache.Clear();
        var translator = new QuerySpecTranslator<SqlEntity>("sql_entities", schemaName: "dbo");
        var emptyModel = translator.Translate(QuerySpec<SqlEntity>.Empty);
        emptyModel.Filters.IsEmpty.Should().BeTrue();
        emptyModel.Orders.IsEmpty.Should().BeTrue();

        var sTag = QuerySpec<SqlEntity>.Empty.Where(e => Holder.StaticInt1 == e.Id).TagWith("tA");
        var sNoTag = QuerySpec<SqlEntity>.Empty.Where(e => Holder.StaticInt2 == e.Id);
        var mTag = translator.Translate(sTag);
        var mNoTag = translator.Translate(sNoTag);
        var mReTag = translator.Translate(sNoTag.TagWith("tB"));
        mTag.Tag.Should().Be("tA");
        mNoTag.Tag.Should().BeNull();
        mNoTag.Parameters.Select(x => x.Value).Should().Equal(2);
        mReTag.Tag.Should().Be("tB");

        var sZeroTag = QuerySpec<SqlEntity>.Empty.Where(e => e.IsActive == e.IsActive).TagWith("z1");
        var sZeroNull = QuerySpec<SqlEntity>.Empty.Where(e => e.IsActive == e.IsActive);
        translator.Translate(sZeroTag).Tag.Should().Be("z1");
        translator.Translate(sZeroNull).Tag.Should().BeNull();

        // Assert exact error messages for string/Between/FullText/Range & ContainsParameter guards
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.Contains("a", StringComparison.Ordinal))))
            .Message.Should().Contain("String method overload");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.Contains(Holder.StaticNull!))))
            .Message.Should().Contain("argument cannot be null");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.MatchesFullText(e.NullableName!))))
            .Message.Should().Contain("cannot be evaluated");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.MatchesFullText(Holder.StaticNull!))))
            .Message.Should().Contain("search phrase cannot be null");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.Between(e.NullableName!, "z"))))
            .Message.Should().Contain("cannot be evaluated");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.Between(Holder.StaticNull!, "z"))))
            .Message.Should().Contain("lower bound cannot be null");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.Between("a", Holder.StaticNull!))))
            .Message.Should().Contain("upper bound cannot be null");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.InRange(e.NullableName!, "z"))))
            .Message.Should().Contain("cannot be evaluated");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.InRange(Holder.StaticNull!, "z"))))
            .Message.Should().Contain("lower bound cannot be null");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.InRange("a", Holder.StaticNull!))))
            .Message.Should().Contain("upper bound cannot be null");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == (Holder.StaticInt1 + e.Id))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == (e.IsActive ? e.Id : 1))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == (e.IsActive ? Holder.StaticInt1 : Holder.StaticInt2))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.IsActive == Holder.StaticPlain.Contains(e.Name))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == ((Func<int, int>)(z => z))(e.Id))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name == EmptyCustom())));

        // Null binary Coalesce / Equal / NotEqual, Default(int?), NewArrayInit(byte), unchecked Negate int.MinValue/long.MinValue, Not(false)
        int minI = int.MinValue;
        long minL = long.MinValue;
        byte b1 = 7, b2 = 8;
        string? coalLeftNull = null;
        var extraAst = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e => e.Id == +Holder.StaticInt1)
            .Where(e => e.CreatedAt == new DateTime(2026, 2, 3))
            .Where(e => new[] { "x", "y" }.Contains(e.Name))
            .Where(e => new[] { b1, b2 }.Contains(e.TinyId))
            .Where(e => e.NullableName == (coalLeftNull ?? "second"))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(
                    Expression.Property(pEnt, nameof(SqlEntity.NullableName)),
                    Expression.Coalesce(Expression.Constant("first"), Expression.Constant(null, typeof(string)))),
                pEnt))
            .Where(e => e.IsActive == ((string?)null == "x"))
            .Where(e => e.IsActive == ("x" == (string?)null))
            .Where(e => e.IsActive == ("x" != (string?)null))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.Id)), Expression.Negate(Expression.Constant(minI))),
                pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.BigId)), Expression.Negate(Expression.Constant(minL))),
                pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.NullableInt)), Expression.Default(typeof(int?))),
                pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.Id)), Expression.Default(typeof(int))),
                pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.IsActive)), Expression.Not(Expression.Constant(false))),
                pEnt)));
        extraAst.Parameters.Should().HaveCount(13);
        extraAst.Parameters[0].Value.Should().Be(1);
        extraAst.Parameters[1].Value.Should().Be(new DateTime(2026, 2, 3));
        extraAst.Parameters[2].Value.Should().BeOfType<string[]>().Which.Should().Equal("x", "y");
        extraAst.Parameters[3].Value.Should().BeOfType<byte[]>().Which.Should().Equal((byte)7, (byte)8);
        extraAst.Parameters[4].Value.Should().Be("second");
        extraAst.Parameters[5].Value.Should().Be("first");
        extraAst.Parameters[6].Value.Should().Be(false);
        extraAst.Parameters[7].Value.Should().Be(false);
        extraAst.Parameters[8].Value.Should().Be(true);
        extraAst.Parameters[9].Value.Should().Be(minI);
        extraAst.Parameters[10].Value.Should().Be(minL);
        extraAst.Parameters[11].Value.Should().Be(0);
        extraAst.Parameters[12].Value.Should().Be(true);
        extraAst.Filters.Should().Contain(f => f is BinaryPredicateNode && ((BinaryPredicateNode)f).Operator == SqlBinaryOperator.IsNull);
    }

    [Fact]
    public void Sql_FinalPrecision_KillRemainingMutants()
    {
        var cmp = SqlShapeExpressionComparer.Default;
        var pEnt = Expression.Parameter(typeof(SqlEntity), "e");
        var pInt = Expression.Parameter(typeof(int), "p");

        // 1. Comparer slot asymmetry (L68, L69), ByRef/param type (L103, L111), shadowed bindings (L136, L141, L147)
        cmp.Equals(
            Expression.Property(pEnt, nameof(SqlEntity.Name)),
            Expression.Field(null, typeof(Holder), nameof(Holder.StaticPlain))).Should().BeFalse();
        cmp.Equals(
            Expression.Field(null, typeof(Holder), nameof(Holder.StaticPlain)),
            Expression.Property(pEnt, nameof(SqlEntity.Name))).Should().BeFalse();

        cmp.Equals(
            Expression.Lambda(Expression.Constant(1), Expression.Parameter(typeof(int).MakeByRefType(), "x")),
            Expression.Lambda(Expression.Constant(1), Expression.Parameter(typeof(int), "x"))).Should().BeFalse();
        cmp.Equals(
            Expression.Lambda(Expression.Constant(1), Expression.Parameter(typeof(int), "x")),
            Expression.Lambda(Expression.Constant(1), Expression.Parameter(typeof(long), "x"))).Should().BeFalse();

        var sx1 = Expression.Parameter(typeof(int), "x");
        var sx2 = Expression.Parameter(typeof(int), "x");
        var sy1 = Expression.Parameter(typeof(int), "a");
        var sy2 = Expression.Parameter(typeof(int), "b");
        cmp.Equals(
            Expression.Lambda(Expression.Lambda<Func<int, int>>(sx2, sx2), sx1),
            Expression.Lambda(Expression.Lambda<Func<int, int>>(sy1, sy2), sy1)).Should().BeFalse();

        // Span op_Implicit wrapping Convert(StaticArr1) vs direct StaticArr1 (kills L456-458)
        var roSpanImplicit = typeof(ReadOnlySpan<int>).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == "op_Implicit" && m.GetParameters()[0].ParameterType == typeof(int[]));
        var rwSpanImplicit = typeof(Span<int>).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == "op_Implicit" && m.GetParameters()[0].ParameterType == typeof(int[]));
        var arrField = Expression.Field(null, typeof(Holder), nameof(Holder.StaticArr1));
        var arrConv = Expression.Convert(arrField, typeof(int[]));
        cmp.Equals(Expression.Call(roSpanImplicit, arrConv), Expression.Call(roSpanImplicit, arrField)).Should().BeTrue();
        cmp.Equals(Expression.Call(rwSpanImplicit, arrConv), Expression.Call(rwSpanImplicit, arrField)).Should().BeTrue();

        // Instance PropertyInfo on non-null holder (L491), NewExpression non-slot root on Member (L472), StaticNullHolder chain (L477)
        var instProp = Expression.Property(Expression.Field(null, typeof(Holder), nameof(Holder.StaticNonNullHolder)), nameof(Holder.InstanceProp));
        var staticPlainField = Expression.Field(null, typeof(Holder), nameof(Holder.StaticPlain));
        cmp.Equals(instProp, staticPlainField).Should().BeTrue();
        var nonSlotTargetMember = Expression.Property(Expression.New(typeof(DefaultableStruct)), nameof(DefaultableStruct.Value));
        cmp.Equals(nonSlotTargetMember, Expression.Property(pEnt, nameof(SqlEntity.Id))).Should().BeFalse();

        // 2. Translator: decimal binary (L1247-1256), decimal negate (L1143), unsupported double negate (L1146), null==null / null!=null (L1191, L1197)
        QueryPlanCache.Clear();
        var translator = new QuerySpecTranslator<SqlEntity>("sql_entities");
        decimal d1 = 10m, d2 = 3m, dTwo = 2m, dNeg = 5.5m;
        int? capFive = 5;
        int? capNull = null;

        var decModel = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(e => e.Price == (d1 + d2))
            .Where(e => e.Price == (d1 - d2))
            .Where(e => e.Price == (d1 * d2))
            .Where(e => e.Price == (d1 / dTwo))
            .Where(e => e.Price == (d1 % d2))
            .Where(e => e.IsActive == (d1 == d2))
            .Where(e => e.IsActive == (d1 != d2))
            .Where(e => e.Price == -dNeg)
            .Where(e => e.IsActive == capFive.HasValue)
            .Where(e => e.Id == capFive.Value)
            .Where(e => e.IsActive == capNull.HasValue)
            .Where(e => e.Name == Holder.StaticNonNullHolder.InstanceProp)
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(
                    Expression.Property(pEnt, nameof(SqlEntity.IsActive)),
                    Expression.Equal(Expression.Constant(null, typeof(string)), Expression.Constant(null, typeof(string)))),
                pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(
                    Expression.Property(pEnt, nameof(SqlEntity.IsActive)),
                    Expression.NotEqual(Expression.Constant(null, typeof(string)), Expression.Constant(null, typeof(string)))),
                pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.NullableActive)), Expression.Constant(true, typeof(bool?))),
                pEnt)));

        decModel.Parameters.Select(x => x.Value).Should().Equal(13m, 7m, 30m, 5m, 1m, false, true, -5.5m, true, 5, false, "nonnull", true, false, true);

        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.SmallId)), Expression.Negate(Expression.Constant((short)1))),
                pEnt)))).Message.Should().Contain("negate");

        Assert.Throws<InvalidOperationException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == capNull!.Value)));

        // Enumerable.Empty ok, Enumerable.Range rejected, MemoryExtensions 3-arg rejected
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => Enumerable.Empty<string>().Contains(e.Name))).Should().NotBeNull();
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => Enumerable.Range(1, 2).Contains(e.Id))));

        var span3ArgContains = typeof(MemoryExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .FirstOrDefault(m => m.Name == "Contains" && m.IsGenericMethodDefinition && m.GetParameters().Length == 3)
            ?.MakeGenericMethod(typeof(string));
        if (span3ArgContains is not null)
        {
            var span3ArgCall = Expression.Call(
                span3ArgContains,
                Expression.Call(
                    typeof(ReadOnlySpan<string>).GetMethods(BindingFlags.Public | BindingFlags.Static).First(m => m.Name == "op_Implicit" && m.GetParameters()[0].ParameterType == typeof(string[])),
                    Expression.Constant(new[] { "a" })),
                Expression.Property(pEnt, nameof(SqlEntity.Name)),
                Expression.Constant(EqualityComparer<string>.Default, typeof(IEqualityComparer<string>)));
            Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(Expression.Lambda<Func<SqlEntity, bool>>(span3ArgCall, pEnt))));
        }

        // Cache telemetry + tag/value cache transitions
        long translationsCount = 0;
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (inst, l) =>
        {
            if (inst.Meter.Name == "EricksonLopez.Specification") l.EnableMeasurementEvents(inst);
        };
        meterListener.SetMeasurementEventCallback<long>((inst, val, _, _) =>
        {
            if (inst.Name == "specification.sql.translations") Interlocked.Add(ref translationsCount, val);
        });
        meterListener.Start();

        var zSpec1 = QuerySpec<SqlEntity>.Empty.Where(e => e.IsActive == e.IsActive).TagWith("z1");
        var zSpec2 = QuerySpec<SqlEntity>.Empty.Where(e => e.IsActive == e.IsActive).TagWith("z2");
        translator.Translate(zSpec1).Tag.Should().Be("z1");
        translator.Translate(zSpec2).Tag.Should().Be("z2");

        var pSpec1 = QuerySpec<SqlEntity>.Empty.Where(e => e.Id == Holder.StaticInt1).TagWith("pA");
        var pSpec2 = QuerySpec<SqlEntity>.Empty.Where(e => e.Id == Holder.StaticInt2).TagWith("pB");
        translator.Translate(pSpec1).Tag.Should().Be("pA");
        var pHit = translator.Translate(pSpec2);
        pHit.Tag.Should().Be("pB");
        pHit.Parameters[0].Value.Should().Be(2);
        Volatile.Read(ref translationsCount).Should().BeGreaterThan(0);

        // FullTextPredicateNode property check + dialect schema-qualified table quoting
        var ftn = new FullTextPredicateNode("title", "query");
        ftn.ColumnName.Should().Be("title");
        ftn.ParameterName.Should().Be("query");
        ftn.Language.Should().Be("english");
        new TestDialect().CallQuoteTableIdentifier(new QueryModel { TableName = "dbo.orders" }).Should().Be("\"dbo\".\"orders\"");

        // 3. Additional precision kills: (int?) null==null / null!=null, hash diffs on node.Type / Lambda params / Unary.Method,
        //    cache-hit ExtractNodeParametersOnly (Contains null, InRange/ContainedByRange/MatchesFullText, tag/param isolation, TryGetPlan tag null, Duration histogram),
        //    error paths across ExtractColumnName / Contains / TryExtractConstantValue
        cmp.GetHashCode(Expression.Convert(Expression.Constant(null, typeof(object)), typeof(int?)))
            .Should().NotBe(cmp.GetHashCode(Expression.Convert(Expression.Constant(null, typeof(object)), typeof(long?))));
        cmp.GetHashCode(Expression.Lambda(Expression.Constant(true), Expression.Parameter(typeof(int), "a")))
            .Should().NotBe(cmp.GetHashCode(Expression.Lambda(Expression.Constant(true), Expression.Parameter(typeof(long), "a"))));
        cmp.GetHashCode(Expression.Lambda(Expression.Constant(true), Expression.Parameter(typeof(int), "a")))
            .Should().NotBe(cmp.GetHashCode(Expression.Lambda(Expression.Constant(true), Expression.Parameter(typeof(int), "a"), Expression.Parameter(typeof(int), "b"))));
        var uNeg1 = typeof(SqlMutationCoverageTests).GetMethod(nameof(IdentityInt1), BindingFlags.NonPublic | BindingFlags.Static)!;
        var uNeg2 = typeof(SqlMutationCoverageTests).GetMethod(nameof(IdentityInt2), BindingFlags.NonPublic | BindingFlags.Static)!;
        cmp.GetHashCode(Expression.MakeUnary(ExpressionType.Negate, pInt, typeof(int), uNeg1))
            .Should().NotBe(cmp.GetHashCode(Expression.MakeUnary(ExpressionType.Negate, pInt, typeof(int), uNeg2)));

        // (int?) null == null / null != null / null == 5 / 5 == null (b.Method == null -> hits L1191/L1197)
        var intNullModel = translator.Translate(QuerySpec<SqlEntity>.Empty
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.IsActive)),
                    Expression.Equal(Expression.Constant(null, typeof(int?)), Expression.Constant(null, typeof(int?)))), pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.IsActive)),
                    Expression.Equal(Expression.Constant(null, typeof(int?)), Expression.Constant((int?)5, typeof(int?)))), pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.IsActive)),
                    Expression.Equal(Expression.Constant((int?)5, typeof(int?)), Expression.Constant(null, typeof(int?)))), pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.IsActive)),
                    Expression.NotEqual(Expression.Constant(null, typeof(int?)), Expression.Constant(null, typeof(int?)))), pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.IsActive)),
                    Expression.NotEqual(Expression.Constant(null, typeof(int?)), Expression.Constant((int?)5, typeof(int?)))), pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.IsActive)),
                    Expression.NotEqual(Expression.Constant((int?)5, typeof(int?)), Expression.Constant(null, typeof(int?)))), pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.NullableInt)),
                    Expression.Convert(Expression.Constant(null, typeof(object)), typeof(int?))), pEnt))
            .Where(Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.NullableInt)),
                    Expression.Negate(Expression.Constant(null, typeof(int?)))), pEnt)));
        intNullModel.Parameters.Select(x => x.Value).Should().Equal(true, false, false, false, true, true);

        // Cache hit isolation (same params diff tag, same tag diff params, 2-param mismatch break, cursor derivedPlan, TryGetPlan cached Tag == null)
        long durationCount = 0;
        using var durListener = new MeterListener();
        durListener.InstrumentPublished = (inst, l) =>
        {
            if (inst.Meter.Name == "EricksonLopez.Specification") l.EnableMeasurementEvents(inst);
        };
        durListener.SetMeasurementEventCallback<double>((inst, _, _, _) =>
        {
            if (inst.Name == "specification.sql.translation.duration") Interlocked.Increment(ref durationCount);
        });
        durListener.Start();

        QueryPlanCache.Clear();
        var sTagOrder = QuerySpec<SqlEntity>.Empty.Where(e => e.Id == Holder.StaticInt1).OrderBy(e => e.Id).TagWith("t1");
        translator.Translate(sTagOrder);
        QueryPlanCache.TryGetPlan(sTagOrder.Criteria[0], "sql_entities", out var baseCached).Should().BeTrue();
        baseCached.Tag.Should().BeNull();
        QueryPlanCache.Clear();
        var sTagOnly = QuerySpec<SqlEntity>.Empty.Where(e => e.Id == Holder.StaticInt1).TagWith("t1");
        translator.Translate(sTagOnly);
        var sameParamDiffTag = translator.Translate(sTagOnly.TagWith("t2"));
        sameParamDiffTag.Tag.Should().Be("t2");
        sameParamDiffTag.Parameters[0].Value.Should().Be(1);
        var diffParamSameTag = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == Holder.StaticInt2).TagWith("t1"));
        diffParamSameTag.Tag.Should().Be("t1");
        diffParamSameTag.Parameters[0].Value.Should().Be(2);

        var twoParam1 = QuerySpec<SqlEntity>.Empty.Where(e => e.Id == Holder.StaticInt1 && e.OtherId == Holder.StaticInt2);
        translator.Translate(twoParam1);
        var twoParam2 = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == Holder.StaticInt2 && e.OtherId == Holder.StaticInt2));
        twoParam2.Parameters.Select(x => x.Value).Should().Equal(2, 2);

        var derivedSpec = sTagOnly.OrderBy(e => e.Id).Take(5).SeekAfter(e => e.Id, 10, 5);
        var derivedHit = translator.Translate(derivedSpec);
        derivedHit.Orders.Should().ContainSingle();
        derivedHit.Take.Should().Be(5);
        derivedHit.Parameters.Should().HaveCountGreaterThanOrEqualTo(2);
        Volatile.Read(ref durationCount).Should().BeGreaterThanOrEqualTo(3);

        // Cache hits on Contains (then null), InRange, ContainedByRange, MatchesFullText, Left-Constant == e.Id
        List<int>? list1 = [1, 2];
        List<int>? listNull = null;
        var sListCache = QuerySpec<SqlEntity>.Empty.Where(e => list1!.Contains(e.Id));
        translator.Translate(sListCache);
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => listNull!.Contains(e.Id))))
            .Message.Should().Contain("cannot be null");

        int lo1 = 1, hi1 = 10, lo2 = 2, hi2 = 20;
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id.InRange(lo1, hi1)));
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id.InRange(lo2, hi2))).Parameters.Select(x => x.Value).Should().Equal(2, 20);
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id.ContainedByRange(lo1, hi1)));
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id.ContainedByRange(lo2, hi2))).Parameters.Select(x => x.Value).Should().Equal(2, 20);
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.MatchesFullText(Holder.StaticPlain)));
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name.MatchesFullText(Holder.StaticPlain2))).Parameters[0].Value.Should().Be("plain");
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => Holder.StaticInt1 == e.Id));
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => Holder.StaticInt2 == e.Id)).Parameters[0].Value.Should().Be(2);

        // ExtractColumnName (Convert / Nullable.Value / Nullable.HasValue) + error paths across Contains / TryExtractConstantValue
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => (long)e.Id == 5L)).Filters.Should().ContainSingle();
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.NullableInt!.Value == 5)).Filters.Should().ContainSingle();
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.NullableInt.HasValue == true)));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => listNull!.Contains(e.Id))))
            .Message.Should().Contain("collection cannot be null");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == (int)(e.BigId + 1L))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == -e.Id)));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name == IdentityEnt(e).Name)));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.CreatedAt == new DateTime(e.Id, 1, 1))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => new[] { e.Id, 1 }.Contains(e.Id))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name == e.Name.Trim())));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name == string.Concat("a", e.Name))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == (1 + e.Id))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.IsActive)),
                    Expression.ExclusiveOr(Expression.Constant(true), Expression.Constant(false))), pEnt))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.SmallId)),
                    Expression.Add(Expression.Constant((short)1), Expression.Constant((short)2))), pEnt))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.NullableInt)),
                    Expression.Multiply(Expression.Constant(null, typeof(int?)), Expression.Constant((int?)2, typeof(int?)))), pEnt))));
        Assert.Throws<InvalidOperationException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(
            Expression.Lambda<Func<SqlEntity, bool>>(
                Expression.Equal(Expression.Property(pEnt, nameof(SqlEntity.Name)),
                    Expression.Field(Expression.Constant(null, typeof(Holder)), nameof(Holder.Value))), pEnt))))
            .Message.Should().Contain("Null reference");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.NullableInt.HasValue)))
            .Message.Should().Contain("Boolean member access");
    }

    private sealed class TestableDialect : SqlDialectBase
    {
        public bool NormalizedCalled { get; private set; }
        public override string DialectName => "test";
        public override string ParameterPrefix => "@";
        public override string QuoteIdentifier(string identifier) => $"[{identifier}]";
        protected override void RenderPagination(System.Text.StringBuilder sql, QueryModel model, Dictionary<string, object?> parameters) { }
        protected override void NormalizeModelParameters(QueryModel model, Dictionary<string, object?> parameters) => NormalizedCalled = true;
        public void CallRenderFromClauseNull(System.Text.StringBuilder sql) => RenderFromClause(sql, null!);
    }

    [Fact]
    public async Task Sql_RemainingMutants_KillAllSurvivors()
    {
        var translator = new QuerySpecTranslator<SqlEntity>("sql_entities", SnakeCaseColumnNameResolver.Default);
        var pEnt = Expression.Parameter(typeof(SqlEntity), "e");

        // 1. FullTextPredicateNode.Language default & SqlDialectBase protected null checks + NormalizeModelParameters hook
        var ftNode = new FullTextPredicateNode("bio", "@p0");
        ftNode.Language.Should().Be("english");

        var dialect = new TestableDialect();
        dialect.Render(translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == 1)));
        dialect.NormalizedCalled.Should().BeTrue();
        Assert.Throws<ArgumentNullException>(() => dialect.CallRenderFromClauseNull(new System.Text.StringBuilder()));

        // 2. SqlConnectionExtensions null guard for spec (L42: distinct ParamName vs L43 translator guard)
        var specNullEx = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
            await SqlConnectionExtensions.QueryAsync<SqlEntity>(
                new NullGuardDbConnection(),
                null!,
                null!,
                dialect,
                static _ => new SqlEntity()));
        specNullEx.ParamName.Should().Be("spec");

        // 3. QueryPlanCache.CacheKey hash includes criteria.Length & QuerySpecTranslator cache hit tag/param branches (L114, L116)
        Expression<Func<SqlEntity, bool>> c1 = e => e.Id == 1;
        Expression<Func<SqlEntity, bool>> c2 = e => e.IsActive;
        var k1 = new QueryPlanCache.CacheKey([c1], "t", SnakeCaseColumnNameResolver.Default);
        var k2 = new QueryPlanCache.CacheKey([c1, c2], "t", SnakeCaseColumnNameResolver.Default);
        k1.GetHashCode().Should().NotBe(k2.GetHashCode());

        int pVal1 = 41, pVal2 = 42;
        var tagSpec1 = QuerySpec<SqlEntity>.Empty.Where(e => e.Id == pVal1) with { Tag = "TagA" };
        var tagSpec2 = QuerySpec<SqlEntity>.Empty.Where(e => e.Id == pVal1) with { Tag = "TagB" };
        var tagSpec3 = QuerySpec<SqlEntity>.Empty.Where(e => e.Id == pVal2) with { Tag = "TagA" };
        var tagSpec1Model = translator.Translate(tagSpec1);
        var hitTagChanged = translator.Translate(tagSpec2);
        hitTagChanged.Tag.Should().Be("TagB");
        hitTagChanged.Parameters[0].Value.Should().Be(41);
        EqualityComparer<System.Collections.Immutable.ImmutableArray<SqlParameter>>.Default
            .Equals(tagSpec1Model.Parameters, hitTagChanged.Parameters).Should().BeTrue();
        var hitParamChanged = translator.Translate(tagSpec3);
        hitParamChanged.Tag.Should().Be("TagA");
        hitParamChanged.Parameters[0].Value.Should().Be(42);

        // 4. QuerySpecTranslator error paths & ContainsParameter branches using EmptyCustomInt (non-constant, param-free!)
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => EmptyCustom().Contains("x"))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name!.Contains(EmptyCustom()))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name!.MatchesFullText(EmptyCustom()))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => EmptyCustom().MatchesFullText("a"))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => FakeExt.Between(EmptyCustomInt(), 1, 10))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => FakeExt.Between(e.Id, EmptyCustomInt(), 10))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => FakeExt.Between(e.Id, 1))))
            .Message.Should().Contain("Between() call could not be parsed");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => FakeExt.InRange(e.Id, 1))))
            .Message.Should().Contain("Range call could not be parsed");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id.InRange(EmptyCustomInt(), 10))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => EmptyCustomInt().InRange(1, 10))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => new[] { 1, EmptyCustomInt() }.Contains(e.Id))))
            .Message.Should().Contain("cannot be evaluated to a SQL parameter constant");
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name == EmptyCustom().Trim())));

        //    - L899, L931, L963, L1036, L1052, L1067, L1081, L1099:
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == -EmptyCustomInt())));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == (int)(long)EmptyCustomInt())));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.NullableInt == (int?)EmptyCustomInt())));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == Math.Abs(EmptyCustomInt()))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == IdentityInt1(EmptyCustomInt()))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == new CustomHolder(EmptyCustomInt()).Val)));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name == string.Concat("x", EmptyCustom()))));
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == (EmptyCustomInt() + 1))));

        //    - L283 (bool member access in ExtractNodeParametersOnly cache hit), L993/L1003/L1009 (Nullable.Value on non-nullable/null captured), L1185 (coalesce right non-null), L1300 (MemoryExtensions vs other 3-arg Contains)
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => !e.IsActive));
        var hitNotBool = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => !e.IsActive));
        hitNotBool.Parameters[0].Value.Should().Be(false);
        var notNullableBool = Expression.Lambda<Func<SqlEntity, bool>>(
            Expression.Convert(Expression.Not(Expression.Property(pEnt, nameof(SqlEntity.NullableActive))), typeof(bool)),
            pEnt);
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(notNullableBool)));

        int? capNull = null;
        int? capVal = 9;
        var capNullableVal = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == capVal.Value));
        capNullableVal.Parameters[0].Value.Should().Be(9);
        var capNullableHasVal = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.IsActive == capVal.HasValue));
        capNullableHasVal.Parameters[0].Value.Should().Be(true);
        Assert.Throws<InvalidOperationException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == capNull!.Value)));

        //    - L797, L804, L809, L914, L951:
        var doubleConv = Expression.Lambda<Func<SqlEntity, bool>>(
            Expression.Equal(
                Expression.Convert(Expression.Convert(Expression.Property(pEnt, nameof(SqlEntity.Id)), typeof(long)), typeof(double)),
                Expression.Constant(1.0)),
            pEnt);
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(doubleConv)).Filters.Should().HaveCount(1);
        var convNullableVal = Expression.Lambda<Func<SqlEntity, bool>>(
            Expression.Equal(
                Expression.Convert(Expression.Property(Expression.Property(pEnt, nameof(SqlEntity.NullableInt)), nameof(Nullable<int>.Value)), typeof(long)),
                Expression.Constant(1L)),
            pEnt);
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(convNullableVal)).Filters.Should().HaveCount(1);

        var nullableIntTranslator = new QuerySpecTranslator<int?>("nums", SnakeCaseColumnNameResolver.Default);
        Assert.Throws<NotSupportedException>(() => nullableIntTranslator.Translate(QuerySpec<int?>.Empty.Where(n => n.HasValue == true)));

        var convLongToIntNullable = Expression.Lambda<Func<SqlEntity, bool>>(
            Expression.Equal(
                Expression.Property(pEnt, nameof(SqlEntity.NullableInt)),
                Expression.Convert(Expression.Constant(5L), typeof(int?))),
            pEnt);
        translator.Translate(QuerySpec<SqlEntity>.Empty.Where(convLongToIntNullable)).Parameters[0].Value.Should().Be(5);

        int bitMask = 5;
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Id == ~bitMask)))
            .Message.Should().Contain("Unsupported unary constant expression");

        string? nullLeftStr = null;
        string rightStr = "fallback";
        var coalRight = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => e.Name == (nullLeftStr ?? rightStr)));
        coalRight.Parameters[0].Value.Should().Be("fallback");

        // Span<int> (not ReadOnlySpan<int>) implicit conversion in MemoryExtensions.Contains + SqlShapeExpressionComparer
        int[] spanArr = [1, 2, 3];
        var opSpanFromArr = typeof(Span<int>).GetMethod("op_Implicit", [typeof(int[])])!;
        var opImplicitSpan = typeof(Span<int>).GetMethod("op_Implicit", [typeof(Span<int>)])!;
        var roSpanContains = typeof(MemoryExtensions).GetMethods()
            .First(m => m.Name == nameof(MemoryExtensions.Contains) && m.GetParameters().Length == 2 &&
                        m.GetParameters()[0].ParameterType.IsGenericType &&
                        m.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>))
            .MakeGenericMethod(typeof(int));

        var spanExpr1 = Expression.Lambda<Func<SqlEntity, bool>>(
            Expression.Call(
                roSpanContains,
                Expression.Call(opImplicitSpan, Expression.Call(opSpanFromArr, Expression.Constant(spanArr))),
                Expression.Property(pEnt, nameof(SqlEntity.Id))),
            pEnt);
        var spanMem = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(spanExpr1));
        spanMem.Parameters[0].Value.Should().BeOfType<int[]>();
        var opRoSpanFromArr = typeof(ReadOnlySpan<int>).GetMethod("op_Implicit", [typeof(int[])])!;
        var roSpanExpr1 = Expression.Lambda<Func<SqlEntity, bool>>(
            Expression.Call(
                roSpanContains,
                Expression.Call(opRoSpanFromArr, Expression.Constant(spanArr)),
                Expression.Property(pEnt, nameof(SqlEntity.Id))),
            pEnt);
        var roSpanMem = translator.Translate(QuerySpec<SqlEntity>.Empty.Where(roSpanExpr1));
        roSpanMem.Parameters[0].Value.Should().BeOfType<int[]>();
        Assert.Throws<NotSupportedException>(() => translator.Translate(QuerySpec<SqlEntity>.Empty.Where(e => FakeExt.Contains(spanArr, e.Id, null!))));

        // 5. SqlShapeExpressionComparer surviving mutants:
        //    - L68/L69: closure vs holder.Value (same slot shape) AND closure vs entity member (not slot!)
        int slotA = 5;
        var holder = new CustomHolder(7);
        Expression<Func<SqlEntity, bool>> slotSimple = e => e.Id == slotA;
        Expression<Func<SqlEntity, bool>> slotNested = e => e.Id == holder.Val;
        Expression<Func<SqlEntity, bool>> nonSlotMember = e => e.Id == e.BigId;
        Expression<Func<SqlEntity, bool>> nonSlotIntMember = e => e.Id == e.OtherId;
        SqlShapeExpressionComparer.Default.Equals(slotSimple, slotNested).Should().BeTrue();
        SqlShapeExpressionComparer.Default.Equals(slotSimple, nonSlotIntMember).Should().BeFalse();
        SqlShapeExpressionComparer.Default.Equals(nonSlotIntMember, slotSimple).Should().BeFalse();
        _ = nonSlotMember;

        //    - L136/141/147: 2-param lambda swapping vs matching + HashCore 2-param lambda (L224, L230, L234)
        var p1 = Expression.Parameter(typeof(SqlEntity), "a");
        var p2 = Expression.Parameter(typeof(SqlEntity), "b");
        var p3 = Expression.Parameter(typeof(SqlEntity), "c");
        var p4 = Expression.Parameter(typeof(SqlEntity), "d");
        var unbound1 = Expression.Parameter(typeof(int), "u1");
        var unbound2 = Expression.Parameter(typeof(int), "u2");
        var l2a = Expression.Lambda(Expression.Equal(Expression.Property(p1, nameof(SqlEntity.Id)), Expression.Property(p2, nameof(SqlEntity.Id))), p1, p2);
        var l2b = Expression.Lambda(Expression.Equal(Expression.Property(p3, nameof(SqlEntity.Id)), Expression.Property(p4, nameof(SqlEntity.Id))), p3, p4);
        var l2swap = Expression.Lambda(Expression.Equal(Expression.Property(p4, nameof(SqlEntity.Id)), Expression.Property(p3, nameof(SqlEntity.Id))), p3, p4);
        SqlShapeExpressionComparer.Default.Equals(l2a, l2b).Should().BeTrue();
        SqlShapeExpressionComparer.Default.Equals(l2a, l2swap).Should().BeFalse();
        SqlShapeExpressionComparer.Default.GetHashCode(l2a).Should().Be(SqlShapeExpressionComparer.Default.GetHashCode(l2b));
        SqlShapeExpressionComparer.Default.Equals(unbound1, unbound1).Should().BeTrue();
        SqlShapeExpressionComparer.Default.Equals(unbound1, unbound2).Should().BeFalse();
        SqlShapeExpressionComparer.Default.Equals(p1, unbound1).Should().BeFalse();
        SqlShapeExpressionComparer.Default.GetHashCode(unbound1).Should().NotBe(SqlShapeExpressionComparer.Default.GetHashCode(unbound2));

        //    - L147 (unbound same name "a" vs bound index 0 named "a"), L230/L234 (Lambda param count & types in HashCore)
        var unboundSameA = Expression.Parameter(typeof(int), "a");
        var pBoundA = Expression.Parameter(typeof(int), "a");
        var lamUnboundA = Expression.Lambda(Expression.Equal(unboundSameA, Expression.Constant(1)), Expression.Parameter(typeof(int), "unused"));
        var lamBoundA = Expression.Lambda(Expression.Equal(pBoundA, Expression.Constant(1)), pBoundA);
        SqlShapeExpressionComparer.Default.Equals(lamUnboundA, lamBoundA).Should().BeFalse();
        var lam1Int = Expression.Lambda(Expression.Constant(true), Expression.Parameter(typeof(int), "x"));
        var lam1Long = Expression.Lambda(Expression.Constant(true), Expression.Parameter(typeof(long), "x"));
        var lam2Int = Expression.Lambda(Expression.Constant(true), Expression.Parameter(typeof(int), "x"), Expression.Parameter(typeof(int), "y"));
        SqlShapeExpressionComparer.Default.GetHashCode(lam1Int).Should().NotBe(SqlShapeExpressionComparer.Default.GetHashCode(lam1Long));
        SqlShapeExpressionComparer.Default.GetHashCode(lam1Int).Should().NotBe(SqlShapeExpressionComparer.Default.GetHashCode(lam2Int));

        //    - L195/197: true vs false bool constants hash different & L472 ConstantExpression inside MemberExpression & L500 PropertyInfo
        Expression<Func<SqlEntity, bool>> boolT = e => e.IsActive == true;
        Expression<Func<SqlEntity, bool>> boolF = e => e.IsActive == false;
        SqlShapeExpressionComparer.Default.GetHashCode(boolT).Should().NotBe(SqlShapeExpressionComparer.Default.GetHashCode(boolF));

        //    - L310/L313/L457/L485/L491/L500: wildcard vs non-wildcard string slot, null vs non-null, Span<char>, PropertyInfo on Constant target
        string wild = "foo%bar";
        string plain = "foobar";
        string? nullS = null;
        Expression<Func<SqlEntity, bool>> exprWild = e => e.Name == wild;
        Expression<Func<SqlEntity, bool>> exprPlain = e => e.Name == plain;
        Expression<Func<SqlEntity, bool>> exprNull = e => e.Name == nullS;
        SqlShapeExpressionComparer.Default.Equals(exprWild, exprPlain).Should().BeFalse();
        SqlShapeExpressionComparer.Default.Equals(exprNull, exprPlain).Should().BeFalse();
        SqlShapeExpressionComparer.Default.GetHashCode(exprWild).Should().NotBe(SqlShapeExpressionComparer.Default.GetHashCode(exprPlain));

        var propHolder = new PropHolder { NameProp = "abc" };
        var constHolderMember = Expression.Lambda<Func<SqlEntity, bool>>(
            Expression.Equal(
                Expression.Property(pEnt, nameof(SqlEntity.Name)),
                Expression.Property(Expression.Constant(propHolder), nameof(PropHolder.NameProp))),
            pEnt);
        var constHolderNullMember = Expression.Lambda<Func<SqlEntity, bool>>(
            Expression.Equal(
                Expression.Property(pEnt, nameof(SqlEntity.Name)),
                Expression.Property(Expression.Constant(null, typeof(PropHolder)), nameof(PropHolder.NameProp))),
            pEnt);
        SqlShapeExpressionComparer.Default.Equals(exprPlain, constHolderMember).Should().BeTrue();
        SqlShapeExpressionComparer.Default.Equals(constHolderMember, constHolderNullMember).Should().BeFalse();

        // Span<int> (not ReadOnlySpan<int>) in SqlShapeExpressionComparer
        int[] sArr1 = [1, 2];
        int[] sArr2 = [3, 4];
        var spanEq1 = Expression.Lambda<Func<SqlEntity, bool>>(
            Expression.Call(
                roSpanContains,
                Expression.Call(opImplicitSpan, Expression.Call(opSpanFromArr, Expression.Constant(sArr1))),
                Expression.Property(pEnt, nameof(SqlEntity.Id))),
            pEnt);
        var spanEq2 = Expression.Lambda<Func<SqlEntity, bool>>(
            Expression.Call(
                roSpanContains,
                Expression.Call(opImplicitSpan, Expression.Call(opSpanFromArr, Expression.Constant(sArr2))),
                Expression.Property(pEnt, nameof(SqlEntity.Id))),
            pEnt);
        SqlShapeExpressionComparer.Default.Equals(spanEq1, spanEq2).Should().BeTrue();
        SqlShapeExpressionComparer.Default.GetHashCode(spanEq1).Should().Be(SqlShapeExpressionComparer.Default.GetHashCode(spanEq2));
        var roSpanEq2 = Expression.Lambda<Func<SqlEntity, bool>>(
            Expression.Call(
                roSpanContains,
                Expression.Call(opRoSpanFromArr, Expression.Constant(sArr2)),
                Expression.Property(pEnt, nameof(SqlEntity.Id))),
            pEnt);
        SqlShapeExpressionComparer.Default.Equals(spanEq1, roSpanEq2).Should().BeTrue();
        SqlShapeExpressionComparer.Default.GetHashCode(roSpanEq2).Should().Be(SqlShapeExpressionComparer.Default.GetHashCode(spanEq1));
    }

    private sealed class CustomHolder(int val) { public int Val { get; } = val; }
    private sealed class PropHolder { public string NameProp { get; set; } = string.Empty; }
    private static class FakeExt
    {
        public static bool Contains<T>(T[] arr, T val, IEqualityComparer<T> cmp) => true;
        public static bool Between(int target, int min, int max) => true;
        public static bool Between(int target, int min) => true;
        public static bool InRange(int target, int min) => true;
    }
    private sealed class NullGuardDbConnection : System.Data.Common.DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => string.Empty;
        public override string DataSource => string.Empty;
        public override string ServerVersion => "1.0";
        public override System.Data.ConnectionState State => System.Data.ConnectionState.Open;
        public override void ChangeDatabase(string databaseName) { }
        public override void Close() { }
        public override void Open() { }
        protected override System.Data.Common.DbTransaction BeginDbTransaction(System.Data.IsolationLevel isolationLevel) => throw new NotSupportedException();
        protected override System.Data.Common.DbCommand CreateDbCommand() => throw new NotSupportedException();
    }

    private static int IdentityInt1(int x) => x;
    private static int IdentityInt2(int x) => x + 1;
    private static int EmptyCustomInt() => 1;
    private static string EmptyCustom() => "custom";
    private static SqlEntity IdentityEnt(SqlEntity e) => e;
    private static string IdentityStr(string s) => s;
}
