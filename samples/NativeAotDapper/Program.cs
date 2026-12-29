// Copyright © Erickson Lopez. MIT License.
using System;
using System.Data.Common;
using System.Threading.Tasks;
using EricksonLopez.Specification;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Sql;
using NativeAotDapper.Specs;
using Npgsql;

namespace NativeAotDapper;

internal static class Program
{
    internal static async Task Main(string[] args)
    {
        Console.WriteLine("EricksonLopez.Specification Native AOT + ADO.NET SQL Sample");
        Console.WriteLine("-----------------------------------------------------------");

        // 1. Create Domain Specification
        var activePremiumUsSpec = new ActiveCustomerSpec()
            .And(new PremiumCustomerSpec("US"));

        Console.WriteLine("\n[1] Domain validation (In-Memory, Native AOT Safe):");
        var testCustomer = new Customer { Name = "John", IsActive = true, Tier = "Premium", Region = "US" };

        // Uses ExpressionInterpreter internally under Native AOT (zero Reflection.Emit).
        var isMatch = activePremiumUsSpec.IsSatisfiedBy(testCustomer);
        Console.WriteLine($"Does testCustomer match activePremiumUsSpec? {isMatch}");

        // 2. Describe query for database execution
        var querySpec = activePremiumUsSpec.ToQuerySpec()
            .OrderByDescending(c => c.Id)
            .Take(10);

        // 3. Connect to DB (Requires docker-compose up)
        const string connectionString = "Host=localhost;Port=5432;Database=testdb;Username=postgres;Password=postgres";

        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync().ConfigureAwait(false);

            await SetupDatabaseAsync(connection).ConfigureAwait(false);

            Console.WriteLine("\n[2] Executing query via SqlConnectionExtensions (100% Native AOT Safe, zero IL2026):");

            var translator = new QuerySpecTranslator<Customer>("Customers", VerbatimColumnNameResolver.Default);

            var results = await connection.QueryAsync(
                querySpec,
                translator,
                PostgreSqlDialect.Default,
                static reader => new Customer
                {
                    Id = reader.GetInt32(reader.GetOrdinal("Id")),
                    Name = reader.GetString(reader.GetOrdinal("Name")),
                    IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive")),
                    Tier = reader.GetString(reader.GetOrdinal("Tier")),
                    Region = reader.GetString(reader.GetOrdinal("Region"))
                }).ConfigureAwait(false);

            foreach (var customer in results)
            {
                Console.WriteLine($"- Found: {customer.Name} (Tier: {customer.Tier}, Region: {customer.Region})");
            }
        }
        catch (NpgsqlException ex)
        {
            Console.WriteLine("\n[!] Database connection failed. Make sure you run 'docker-compose up -d' first.");
            Console.WriteLine(ex.Message);
        }
    }

    internal static async Task SetupDatabaseAsync(DbConnection connection)
    {
        await using (var createCommand = connection.CreateCommand())
        {
            createCommand.CommandText = """
                CREATE TABLE IF NOT EXISTS "Customers" (
                    "Id" SERIAL PRIMARY KEY,
                    "Name" TEXT NOT NULL,
                    "IsActive" BOOLEAN NOT NULL,
                    "Tier" TEXT NOT NULL,
                    "Region" TEXT NOT NULL
                );
                TRUNCATE TABLE "Customers";
                """;
            await createCommand.ExecuteNonQueryAsync().ConfigureAwait(false);
        }

        await using (var seedCommand = connection.CreateCommand())
        {
            seedCommand.CommandText = """
                INSERT INTO "Customers" ("Name", "IsActive", "Tier", "Region") VALUES
                ('Alice', true, 'Premium', 'US'),
                ('Bob', false, 'Premium', 'US'),
                ('Charlie', true, 'Standard', 'US'),
                ('Dave', true, 'Premium', 'EU'),
                ('Eve', true, 'Premium', 'US');
                """;
            await seedCommand.ExecuteNonQueryAsync().ConfigureAwait(false);
        }
    }
}
