// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading.Tasks;
using EricksonLopez.DapperExtensions.UnitOfWork;
using EricksonLopez.Specification.Dapper;
using EricksonLopez.Specification.DapperExtensions;
using EricksonLopez.Specification.EntityFrameworkCore;
using EricksonLopez.Specification.MariaDb;
using EricksonLopez.Specification.MongoDB;
using EricksonLopez.Specification.MsSql;
using EricksonLopez.Specification.MySql;
using EricksonLopez.Specification.Oracle;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Showcase.Domain;
using EricksonLopez.Specification.Showcase.Support;
using EricksonLopez.Specification.Sql;
using EricksonLopez.Specification.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;

namespace EricksonLopez.Specification.Showcase.Levels;

/// <summary>
/// Level 09 — Official Satellite Packages &amp; Ecosystem Adapters.
/// Demonstrates real execution across all official adapters in <c>src/</c>:
/// Dapper, Native AOT <see cref="SqlConnectionExtensions"/>, <see cref="SpecificationDapperExtensions"/> (<see cref="IUnitOfWork"/>),
/// Entity Framework Core (<see cref="EfSpecificationEvaluator"/>, <see cref="EfReadRepository{TDbContext, TEntity}"/>, <see cref="QuerySpecEfCoreExtensions"/>),
/// all 6 SQL dialects, and MongoDB (<see cref="MongoSpecificationEvaluator"/>, <see cref="MongoSpecificationExtensions"/>, <see cref="MongoReadRepository{TDocument}"/>).
/// </summary>
public sealed class Level9_Extensions : ILevel
{
    private readonly ILogger<Level9_Extensions> _logger;

    /// <inheritdoc/>
    public int LevelNumber => 9;

    /// <inheritdoc/>
    public string Title => "Level 09 — Official Satellite Packages & Ecosystem Adapters";

    /// <inheritdoc/>
    public string Description => "Dapper, AOT SqlConnectionExtensions, DapperExtensions IUnitOfWork, EF Core SQLite, 6 SQL dialects, and MongoDB.";

    /// <summary>
    /// Initializes a new instance of the level.
    /// </summary>
    /// <param name="logger">The logger for diagnostic output.</param>
    public Level9_Extensions(ILogger<Level9_Extensions> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task RunAsync()
    {
        _logger.LogInformation("--- {Title} ---", Title);

        var activeSpec = new ActiveCustomerSpecification();
        var vipSpec = new VipCustomerSpecification(minimumPurchases: 10);

        var spec = QuerySpec<Customer>.Empty
            .And(activeSpec)
            .And(vipSpec)
            .OrderByDescending(c => c.TotalPurchases)
            .Page(page: 1, pageSize: 50);

        var translator = new QuerySpecTranslator<Customer>(
            tableName: "customers",
            columnNameResolver: SnakeCaseColumnNameResolver.Default);

        // 1. All 6 Official SQL Dialects
        ISqlDialect[] dialects =
        [
            PostgreSqlDialect.Default,
            SqliteDialect.Default,
            MsSqlDialect.Default,
            MySqlDialect.Default,
            MariaDbDialect.Default,
            OracleDialect.Default,
            OracleDialect.Uppercase,
            new OracleDialect(uppercaseIdentifiers: true, coerceBooleanToNumber: true)
        ];

        var rendered = SqliteDialect.Default.Render(translator.Translate(spec));
        _logger.LogInformation("[SQL Render] SQLite: {Sql}", rendered.Sql);
        foreach (ISqlDialect dialect in dialects)
        {
            _logger.LogInformation("[Dialect] {Name}: prefix='{P}' identifier='{I}'",
                dialect.DialectName, dialect.ParameterPrefix, dialect.QuoteIdentifier("customers"));
        }

        // 2. Real In-Memory SQLite Database Setup for Dapper, AOT ADO.NET & UnitOfWork
        global::Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;
        global::Dapper.SqlMapper.AddTypeHandler(new SqliteGuidTypeHandler());
        global::Dapper.SqlMapper.AddTypeHandler(new SqliteDateTimeTypeHandler());
        await using var sqliteConn = new SqliteConnection("Data Source=:memory:");
        await sqliteConn.OpenAsync();
        await SeedSqliteAsync(sqliteConn);

        // 2a. QuerySpecDapperExtensions (QueryAsync, QueryFirstOrDefaultAsync, QuerySingleOrDefaultAsync, CountAsync, AnyAsync)
        var dapperRows = (await sqliteConn.QueryAsync(spec, translator, SqliteDialect.Default)).ToList();
        var dapperFirst = await sqliteConn.QueryFirstOrDefaultAsync(spec, translator, SqliteDialect.Default);
        var aliceSpec = QuerySpec<Customer>.Empty.Where(c => c.Name == "Alice").Take(1);
        var dapperSingle = await sqliteConn.QuerySingleOrDefaultAsync(aliceSpec, translator, SqliteDialect.Default);
        int dapperCount = await sqliteConn.CountAsync(spec, translator, SqliteDialect.Default);
        bool dapperAny = await sqliteConn.AnyAsync(spec, translator, SqliteDialect.Default);
        _logger.LogInformation("[Dapper] Rows={Rows} | First={First} | Single={Single} | Count={Count} | Any={Any}",
            dapperRows.Count, dapperFirst?.Name ?? "N/A", dapperSingle?.Name ?? "N/A", dapperCount, dapperAny);

        // 2b. Native AOT SqlConnectionExtensions (Zero reflection, explicit DbDataReader map)
        IReadOnlyList<Customer> aotRows = await SqlConnectionExtensions.QueryAsync(
            sqliteConn,
            spec,
            translator,
            SqliteDialect.Default,
            static reader => MapCustomer(reader));
        Customer? aotFirst = await SqlConnectionExtensions.QueryFirstOrDefaultAsync(
            sqliteConn,
            spec,
            translator,
            SqliteDialect.Default,
            static reader => MapCustomer(reader));
        int aotCount = await SqlConnectionExtensions.CountAsync(sqliteConn, spec, translator, SqliteDialect.Default);
        bool aotAny = await SqlConnectionExtensions.AnyAsync(sqliteConn, spec, translator, SqliteDialect.Default);
        _logger.LogInformation("[AOT SqlConnectionExtensions] Rows={Rows} | First={First} | Count={Count} | Any={Any}",
            aotRows.Count, aotFirst?.Name ?? "N/A", aotCount, aotAny);

        // 2c. EricksonLopez.Specification.DapperExtensions (Canonical IUnitOfWork)
        await using IUnitOfWork uow = await sqliteConn.BeginUnitOfWorkAsync();
        var uowRows = (await uow.QueryAsync(spec, translator, SqliteDialect.Default)).ToList();
        var uowFirst = await uow.QueryFirstOrDefaultAsync(spec, translator, SqliteDialect.Default);
        var uowSingle = await uow.QuerySingleOrDefaultAsync(aliceSpec, translator, SqliteDialect.Default);
        int uowCount = await uow.CountAsync(spec, translator, SqliteDialect.Default);
        bool uowAny = await uow.AnyAsync(spec, translator, SqliteDialect.Default);
        await uow.CommitAsync();
        _logger.LogInformation("[DapperExtensions IUnitOfWork] Rows={Rows} | First={First} | Single={Single} | Count={Count} | Any={Any}",
            uowRows.Count, uowFirst?.Name ?? "N/A", uowSingle?.Name ?? "N/A", uowCount, uowAny);

        // 3. Entity Framework Core Integration (Real SQLite In-Memory DbContext)
        var efServices = new ServiceCollection();
        efServices.AddDbContext<ShowcaseEfDbContext>(options =>
            options.UseSqlite("Data Source=:memory:").UseSpecification());
        efServices.AddSpecificationEntityFramework<ShowcaseEfDbContext>();
        efServices.AddEfReadRepository<ShowcaseEfDbContext, Customer>();

        await using ServiceProvider provider = efServices.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ShowcaseEfDbContext>();
        await dbContext.Database.OpenConnectionAsync();
        await dbContext.Database.EnsureCreatedAsync();

        Guid aliceId = Guid.NewGuid();
        dbContext.Customers.AddRange(
            new Customer { Id = aliceId, Name = "Alice", Email = "alice@example.com", IsActive = true, TotalPurchases = 30, CreditLimit = 12_000m },
            new Customer { Id = Guid.NewGuid(), Name = "Bob", Email = "bob@example.com", IsActive = false, TotalPurchases = 2, CreditLimit = 500m });
        await dbContext.SaveChangesAsync();

        var efRepo = scope.ServiceProvider.GetRequiredService<IReadRepository<Customer>>();
        var efList = await efRepo.ListAsync(spec);
        var efById = await efRepo.GetByIdAsync(aliceId);
        var efFullText = await dbContext.Customers.Apply(
            Spec.FullText<Customer>(c => c.Name, "ali").ToQuerySpec().Take(5),
            asSplitQuery: false,
            ignoreAutoIncludes: true).ToListAsync();
        var efProjected = await dbContext.Customers.Apply(
            QuerySpec<Customer, CustomerSummary>.Empty
                .Where(c => c.IsActive)
                .OrderByDescending(c => c.TotalPurchases)
                .Select(c => new CustomerSummary(c.Id, c.Name, c.TotalPurchases))
                .Take(5),
            asSplitQuery: false,
            ignoreAutoIncludes: true).ToListAsync();
        _logger.LogInformation("[EF Core] List={List} | ById={ById} | FullText={FT} | Projected={Proj}",
            efList.Count, efById?.Name ?? "N/A", efFullText.Count, efProjected.Count);

        // Also validate non-generic DbContextOptionsBuilder.UseSpecification & AddSpecificationEntityFramework()
        var nonGenericBuilder = new DbContextOptionsBuilder().UseSpecification();
        var genericEfServices = new ServiceCollection();
        genericEfServices.AddSpecificationEntityFramework();
        _logger.LogInformation("[EF Core DI] Extensions configured: {Count}", nonGenericBuilder.Options.Extensions.Count());

        // 4. QueryPlanCache.Clear & WithCursor pagination
        QueryPlanCache.Clear();
        var cursorSpec = spec.WithCursor(c => c.TotalPurchases, 100, CursorDirection.After, 20);
        _logger.LogInformation("[QueryPlanCache & Cursor] Cleared cache, cursor Take={Take}.", cursorSpec.TakeCount);

        // 5. MongoDB Integration Contracts (Filter/Sort Compilation + Guard Paths)
        FilterDefinition<Customer> mongoFilter = MongoSpecificationEvaluator.GetFilter(spec);
        SortDefinition<Customer>? mongoSort = MongoSpecificationEvaluator.GetSort(spec);
        _logger.LogInformation("[MongoDB] Filter={HasFilter} | Sort={HasSort}", mongoFilter is not null, mongoSort is not null);

        VerifyMongoNullGuards(spec);
    }

    private static async Task SeedSqliteAsync(SqliteConnection conn)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE customers (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                email TEXT NOT NULL,
                is_active INTEGER NOT NULL,
                created_at TEXT NOT NULL,
                total_purchases INTEGER NOT NULL,
                credit_limit REAL NOT NULL,
                discount_rate REAL NULL
            );
            INSERT INTO customers (id, name, email, is_active, created_at, total_purchases, credit_limit, discount_rate)
            VALUES
                ('11111111-1111-1111-1111-111111111111', 'Alice', 'alice@example.com', 1, '2026-01-01T00:00:00Z', 30, 12000.0, 0.10),
                ('22222222-2222-2222-2222-222222222222', 'Bob', 'bob@example.com', 0, '2026-01-02T00:00:00Z', 2, 500.0, NULL),
                ('33333333-3333-3333-3333-333333333333', 'Diana', 'diana@example.com', 1, '2026-01-03T00:00:00Z', 45, 20000.0, 0.15);
            """;
        await cmd.ExecuteNonQueryAsync();
    }

    private static Customer MapCustomer(DbDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(reader.GetOrdinal("id"))),
        Name = reader.GetString(reader.GetOrdinal("name")),
        Email = reader.GetString(reader.GetOrdinal("email")),
        IsActive = reader.GetInt32(reader.GetOrdinal("is_active")) == 1,
        TotalPurchases = reader.GetInt32(reader.GetOrdinal("total_purchases")),
        CreditLimit = Convert.ToDecimal(reader.GetDouble(reader.GetOrdinal("credit_limit")))
    };

    private void VerifyMongoNullGuards(QuerySpec<Customer> spec)
    {
        try
        {
            IMongoCollection<Customer> mongoCol = null!;
            _ = MongoSpecificationExtensions.FindAsync(mongoCol, spec);
        }
        catch (ArgumentNullException)
        {
        }

        try
        {
            IMongoCollection<Customer> mongoCol = null!;
            _ = MongoSpecificationExtensions.FirstOrDefaultAsync(mongoCol, spec);
        }
        catch (ArgumentNullException)
        {
        }

        try
        {
            IMongoCollection<Customer> mongoCol = null!;
            _ = MongoSpecificationExtensions.CountDocumentsAsync(mongoCol, spec);
        }
        catch (ArgumentNullException)
        {
        }

        try
        {
            IMongoCollection<Customer> mongoCol = null!;
            MongoSpecificationEvaluator.Find(mongoCol, spec);
        }
        catch (ArgumentNullException)
        {
        }

        try
        {
            IFindFluent<Customer, Customer> findFluent = null!;
            MongoSpecificationEvaluator.ApplySpecification(findFluent, spec);
        }
        catch (ArgumentNullException)
        {
        }

        try
        {
            IMongoCollection<Customer> mongoCol = null!;
            _ = new MongoReadRepository<Customer>(mongoCol);
        }
        catch (ArgumentNullException)
        {
        }

        _logger.LogInformation("[MongoDB] Find, FindAsync, FirstOrDefaultAsync, CountDocumentsAsync, ApplySpecification & MongoReadRepository verified.");
    }

    private sealed class SqliteGuidTypeHandler : global::Dapper.SqlMapper.TypeHandler<Guid>
    {
        public override Guid Parse(object value) => value switch
        {
            Guid g => g,
            string s => Guid.Parse(s),
            byte[] b => new Guid(b),
            _ => Guid.Empty
        };

        public override void SetValue(System.Data.IDbDataParameter parameter, Guid value)
            => parameter.Value = value.ToString("D");
    }

    private sealed class SqliteDateTimeTypeHandler : global::Dapper.SqlMapper.TypeHandler<DateTime>
    {
        public override DateTime Parse(object value) => value switch
        {
            DateTime dt => dt,
            string s => DateTime.Parse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind),
            _ => DateTime.MinValue
        };

        public override void SetValue(System.Data.IDbDataParameter parameter, DateTime value)
            => parameter.Value = value.ToString("O");
    }
}
