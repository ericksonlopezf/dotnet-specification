// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EricksonLopez.Specification.Linq;
using EricksonLopez.Specification.MariaDb;
using EricksonLopez.Specification.MsSql;
using EricksonLopez.Specification.MySql;
using EricksonLopez.Specification.Oracle;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Result;
using EricksonLopez.Specification.Sql;
using EricksonLopez.Specification.Sqlite;
using Microsoft.Data.Sqlite;

namespace EricksonLopez.Specification.AotSmokeTest;

[Spec(typeof(UserDto))]
internal static partial class UserOrdering
{
}

[SpecColumnResolver(typeof(UserDto))]
internal sealed partial class UserColumnResolver
{
}

internal static class Program
{
    private static int _passedTests;

    private static void Assert([DoesNotReturnIf(false)] bool condition, string testName)
    {
        if (!condition)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[FAIL] {testName}");
            Console.ResetColor();
            Environment.Exit(1);
        }

        _passedTests++;
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[PASS] {testName}");
        Console.ResetColor();
    }

    public static async Task Main()
    {
        Console.WriteLine("=================================================");
        Console.WriteLine(" EricksonLopez.Specification NativeAOT Suite     ");
        Console.WriteLine($" DynamicCodeCompiled: {System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeCompiled}");
        Console.WriteLine($" DynamicCodeSupported: {System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");
        Console.WriteLine("=================================================");

        // ── 1. Concrete & Nested-Lambda In-Memory Evaluation (Zero Reflection.Emit) ──
        Console.WriteLine("\n--- 1. In-Memory Evaluation & Nested Sub-Lambdas ---");

        var activeSpec = new ActiveUserSpec();
        var adultSpec = new AdultUserSpec(18);

        var user1 = new UserDto { Id = 1, Name = "Alice", IsActive = true, Age = 25, Tags = ["vip", "cloud"] };
        var user2 = new UserDto { Id = 2, Name = "Bob", IsActive = false, Age = 30, Tags = ["standard"] };
        var user3 = new UserDto { Id = 3, Name = "Charlie", IsActive = true, Age = 15, Tags = ["vip"] };

        Assert(activeSpec.IsSatisfiedBy(user1), "ActiveUserSpec matches active user");
        Assert(!activeSpec.IsSatisfiedBy(user2), "ActiveUserSpec rejects inactive user");
        Assert(adultSpec.IsSatisfiedBy(user1), "AdultUserSpec matches adult user");
        Assert(!adultSpec.IsSatisfiedBy(user3), "AdultUserSpec rejects underage user");

        // C# 14 ReadOnlySpan<T>.op_Implicit + MemoryExtensions.Contains under Native AOT (zero ByRefLike boxing)
        string[] allowedNames = ["Alice", "Eve"];
        var spanContainsSpec = Spec.For<UserDto>(u => allowedNames.Contains(u.Name));
        Assert(spanContainsSpec.IsSatisfiedBy(user1), "C# 14 ReadOnlySpan<T>.Contains matches Alice under Native AOT");
        Assert(!spanContainsSpec.IsSatisfiedBy(user2), "C# 14 ReadOnlySpan<T>.Contains rejects Bob under Native AOT");

        // Nested sub-lambda capturing outer parameter 'u' (previously crashed in Native AOT!)
        string requiredTag = "vip";
        int minAgeForVip = 21;
        var nestedVipSpec = Spec.For<UserDto>(u => u.Tags.Any(t => t == requiredTag && u.Age >= minAgeForVip));
        Assert(nestedVipSpec.IsSatisfiedBy(user1), "Nested sub-lambda matches VIP user >= 21 in Native AOT");
        Assert(!nestedVipSpec.IsSatisfiedBy(user3), "Nested sub-lambda rejects underage VIP user in Native AOT");

        // ── 2. Composite Specifications & DSL Helpers ──
        Console.WriteLine("\n--- 2. Composite Combinators & DSL Helpers ---");

        var activeAdultSpec = activeSpec.And(adultSpec);
        Assert(activeAdultSpec.IsSatisfiedBy(user1), "activeAdultSpec matches active adult");
        Assert(!activeAdultSpec.IsSatisfiedBy(user2), "activeAdultSpec rejects inactive adult");
        Assert(!activeAdultSpec.IsSatisfiedBy(user3), "activeAdultSpec rejects active child");

        var activeOrAdultSpec = activeSpec.Or(adultSpec);
        Assert(activeOrAdultSpec.IsSatisfiedBy(user2), "activeOrAdultSpec matches inactive adult");
        Assert(activeOrAdultSpec.IsSatisfiedBy(user3), "activeOrAdultSpec matches active child");

        var notActiveSpec = activeSpec.Not();
        Assert(notActiveSpec.IsSatisfiedBy(user2), "notActiveSpec matches inactive user");
        Assert(!notActiveSpec.IsSatisfiedBy(user1), "notActiveSpec rejects active user");

        var betweenSpec = Spec.Between<UserDto, int>(u => u.Age, 20, 28);
        Assert(betweenSpec.IsSatisfiedBy(user1), "Spec.Between matches age 25");

        // ── 3. Linq Package (AOT-Safe IEnumerable Extensions) ──
        Console.WriteLine("\n--- 3. Linq Package IEnumerable Extensions ---");

        UserDto[] allUsers = [user1, user2, user3];
        var filteredLinq = allUsers.Where(activeAdultSpec).ToList();
        Assert(filteredLinq.Count == 1 && filteredLinq[0].Name == "Alice", "Linq IEnumerable.Where(ISpecification) filters under Native AOT");

        // ── 4. Source Generator + SQL Translator + All 6 Dialects + Live SQLite ADO.NET ──
        Console.WriteLine("\n--- 4. Source Generator, 6 SQL Dialects & AOT ADO.NET Execution ---");

        Assert(UserColumnResolver.Instance.Resolve("IsActive") == "is_active", "Source-generated IColumnNameResolver resolves snake_case");
        Assert(UserOrdering.OrderByName is not null, "Source-generated [Spec] ordering helper emitted");

        var translator = new QuerySpecTranslator<UserDto>("users", UserColumnResolver.Instance);
        var sqlQuerySpec = activeAdultSpec.ToQuerySpec()
            .Where(u => u.Name.Contains("Ali"))
            .OrderBy(u => u.Id)
            .Take(10)
            .TagWith("AOT smoke verification");

        var model = translator.Translate(sqlQuerySpec);
        ISqlDialect[] dialects =
        [
            PostgreSqlDialect.Default,
            MsSqlDialect.Default,
            MySqlDialect.Default,
            MariaDbDialect.Default,
            SqliteDialect.Default,
            OracleDialect.Default
        ];

        foreach (var dialect in dialects)
        {
            var rendered = dialect.Render(model);
            Assert(!string.IsNullOrWhiteSpace(rendered.Sql) && rendered.Parameters.Count >= 3, $"Dialect {dialect.DialectName} renders parameterized SQL");
        }

        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync().ConfigureAwait(false);
        await using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                CREATE TABLE "users" (
                    "id" INTEGER PRIMARY KEY,
                    "name" TEXT NOT NULL,
                    "is_active" INTEGER NOT NULL,
                    "age" INTEGER NOT NULL
                );
                INSERT INTO "users" ("id", "name", "is_active", "age") VALUES
                (1, 'Alice', 1, 25),
                (2, 'Bob', 0, 30),
                (3, 'Charlie', 1, 15);
                """;
            await setup.ExecuteNonQueryAsync().ConfigureAwait(false);
        }

        static UserDto MapUser(System.Data.Common.DbDataReader reader) => new()
        {
            Id = reader.GetInt32(0),
            Name = reader.GetString(1),
            IsActive = reader.GetInt32(2) != 0,
            Age = reader.GetInt32(3)
        };

        var dbMatches = await connection.QueryAsync(
            sqlQuerySpec,
            translator,
            SqliteDialect.Default,
            MapUser).ConfigureAwait(false);

        Assert(dbMatches.Count == 1 && dbMatches[0].Name == "Alice", "SqlConnectionExtensions.QueryAsync executes under Native AOT");

        var seekBeforeSpec = QuerySpec<UserDto>.Empty.OrderBy(u => u.Id).SeekBefore(u => u.Id, 3, take: 1);
        var prevUsers = await connection.QueryAsync(seekBeforeSpec, translator, SqliteDialect.Default, MapUser).ConfigureAwait(false);
        Assert(prevUsers.Count == 1 && prevUsers[0].Id == 2, "SQL SeekBefore returns immediate predecessor under Native AOT");

        int dbCount = await connection.CountAsync(sqlQuerySpec, translator, SqliteDialect.Default).ConfigureAwait(false);
        Assert(dbCount == 1, "SqlConnectionExtensions.CountAsync executes under Native AOT");

        bool dbAny = await connection.AnyAsync(sqlQuerySpec, translator, SqliteDialect.Default).ConfigureAwait(false);
        Assert(dbAny, "SqlConnectionExtensions.AnyAsync executes under Native AOT");

        // ── 5. Result Adapter Package over AOT SQLite Repository ──
        Console.WriteLine("\n--- 5. Result Adapter Package ---");

        var sqliteRepo = new AotSqliteReadRepository(connection, translator, MapUser);
        var singleOk = await sqliteRepo.SingleOrDefaultResultAsync(QuerySpec<UserDto>.Empty.Where(u => u.Id == 1)).ConfigureAwait(false);
        Assert(singleOk.IsSuccess && singleOk.Value.Name == "Alice", "Result SingleOrDefaultResultAsync succeeds on single match");

        var multipleConflict = await sqliteRepo.SingleOrDefaultResultAsync(QuerySpec<UserDto>.Empty).ConfigureAwait(false);
        Assert(multipleConflict.IsFailure && multipleConflict.Error.Code == "Database.MultipleMatches", "Result SingleOrDefaultResultAsync returns Conflict on multiple matches");

        Console.WriteLine("\n=================================================");
        Console.WriteLine($" ALL {_passedTests} NATIVE AOT SUITE TESTS PASSED SUCCESSFULLY! ");
        Console.WriteLine("=== AOT Validator: OK ===");
        Console.WriteLine("=================================================");
    }

    private sealed class AotSqliteReadRepository(
        SqliteConnection connection,
        QuerySpecTranslator<UserDto> translator,
        Func<System.Data.Common.DbDataReader, UserDto> mapper) : IReadRepository<UserDto>
    {
        public Task<UserDto?> GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default) where TId : notnull
        {
            int numericId = Convert.ToInt32(id, System.Globalization.CultureInfo.InvariantCulture);
            return connection.QueryFirstOrDefaultAsync(
                QuerySpec<UserDto>.Empty.Where(u => u.Id == numericId),
                translator,
                SqliteDialect.Default,
                mapper,
                cancellationToken: cancellationToken);
        }

        public Task<UserDto?> FirstOrDefaultAsync(QuerySpec<UserDto> specification, CancellationToken cancellationToken = default) =>
            connection.QueryFirstOrDefaultAsync(specification, translator, SqliteDialect.Default, mapper, cancellationToken: cancellationToken);

        public Task<IReadOnlyList<UserDto>> ListAsync(QuerySpec<UserDto> specification, CancellationToken cancellationToken = default) =>
            connection.QueryAsync(specification, translator, SqliteDialect.Default, mapper, cancellationToken: cancellationToken);

        public Task<IReadOnlyList<TResult>> ListAsync<TResult>(QuerySpec<UserDto, TResult> specification, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> CountAsync(QuerySpec<UserDto> specification, CancellationToken cancellationToken = default) =>
            connection.CountAsync(specification, translator, SqliteDialect.Default, cancellationToken: cancellationToken);

        public Task<bool> AnyAsync(QuerySpec<UserDto> specification, CancellationToken cancellationToken = default) =>
            connection.AnyAsync(specification, translator, SqliteDialect.Default, cancellationToken: cancellationToken);

        public async Task<UserDto?> SingleOrDefaultAsync(QuerySpec<UserDto> specification, CancellationToken cancellationToken = default)
        {
            var rows = await connection.QueryAsync(specification.Take(2), translator, SqliteDialect.Default, mapper, cancellationToken: cancellationToken).ConfigureAwait(false);
            return rows.Count switch
            {
                0 => null,
                1 => rows[0],
                _ => throw new InvalidOperationException("Multiple rows matched.")
            };
        }
    }
}
