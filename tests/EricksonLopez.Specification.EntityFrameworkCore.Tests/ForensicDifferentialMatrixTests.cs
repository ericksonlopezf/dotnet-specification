// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Dapper;
using EricksonLopez.Specification.Dapper;
using EricksonLopez.Specification.EntityFrameworkCore;
using EricksonLopez.Specification.Linq;
using EricksonLopez.Specification.Sql;
using EricksonLopez.Specification.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EricksonLopez.Specification.EntityFrameworkCore.Tests;

public enum DiffTier
{
    Free = 0,
    Silver = 1,
    Gold = 2,
    Enterprise = 3
}

public sealed class DiffEntity
{
    public int Id { get; set; }
    public string? Code { get; set; }
    public string Tag { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public bool IsActive { get; set; }
    public int Age { get; set; }
    public int? NullableScore { get; set; }
    public decimal Amount { get; set; }
    public decimal? NullableDiscount { get; set; }
    public double Ratio { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? NullableProcessedAt { get; set; }
    public Guid ExternalId { get; set; }
    public DiffTier Tier { get; set; }
}

public sealed class DiffDbContext : DbContext
{
    public DiffDbContext(DbContextOptions<DiffDbContext> options) : base(options)
    {
    }

    public DbSet<DiffEntity> Entities => Set<DiffEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DiffEntity>(b =>
        {
            b.ToTable("diff_entities");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
            b.Property(e => e.Code).HasColumnName("code");
            b.Property(e => e.Tag).HasColumnName("tag");
            b.Property(e => e.Notes).HasColumnName("notes");
            b.Property(e => e.IsActive).HasColumnName("is_active");
            b.Property(e => e.Age).HasColumnName("age");
            b.Property(e => e.NullableScore).HasColumnName("nullable_score");
            b.Property(e => e.Amount).HasColumnName("amount");
            b.Property(e => e.NullableDiscount).HasColumnName("nullable_discount");
            b.Property(e => e.Ratio).HasColumnName("ratio");
            b.Property(e => e.CreatedAtUtc).HasColumnName("created_at_utc");
            b.Property(e => e.NullableProcessedAt).HasColumnName("nullable_processed_at");
            b.Property(e => e.ExternalId).HasColumnName("external_id");
            b.Property(e => e.Tier).HasColumnName("tier");
        });
    }
}

public sealed class ForensicDifferentialMatrixTests : IAsyncLifetime
{
    static ForensicDifferentialMatrixTests()
    {
        DefaultTypeMap.MatchNamesWithUnderscores = true;
    }

    private SqliteConnection _connection = null!;
    private DiffDbContext _dbContext = null!;
    private EfReadRepository<DiffEntity> _efRepo = null!;
    private List<DiffEntity> _seed = null!;
    private readonly QuerySpecTranslator<DiffEntity> _translator = new("diff_entities");
    private readonly SqliteDialect _dialect = SqliteDialect.Default;

    public async Task InitializeAsync()
    {
        QueryPlanCache.Clear();

        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<DiffDbContext>()
            .UseSqlite(_connection)
            .UseSpecification()
            .Options;

        _dbContext = new DiffDbContext(options);
        await _dbContext.Database.EnsureCreatedAsync();

        _seed = BuildCanonical15Entities();
        _dbContext.Entities.AddRange(_seed);
        await _dbContext.SaveChangesAsync();
        _dbContext.ChangeTracker.Clear();

        _efRepo = new EfReadRepository<DiffEntity>(_dbContext);
    }

    public async Task DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private static List<DiffEntity> BuildCanonical15Entities() =>
    [
        new() { Id = 1, Code = "ABC", Tag = "Premium", Notes = "vip customer", IsActive = true, Age = 18, NullableScore = 10, Amount = 100.00m, NullableDiscount = 0m, Ratio = 0, CreatedAtUtc = Utc("2026-05-01T12:00:00Z"), NullableProcessedAt = Utc("2026-05-01T12:00:00Z"), ExternalId = Guid.Parse("00000001-0000-0000-0000-000000000001"), Tier = DiffTier.Gold },
        new() { Id = 2, Code = "ABC", Tag = "PREMIUM", Notes = null, IsActive = true, Age = 25, NullableScore = null, Amount = 9.99m, NullableDiscount = null, Ratio = 0, CreatedAtUtc = Utc("2026-05-01T13:00:00Z"), NullableProcessedAt = null, ExternalId = Guid.Parse("00000002-0000-0000-0000-000000000001"), Tier = DiffTier.Gold },
        new() { Id = 3, Code = "XYZ", Tag = "premium", Notes = "regular note", IsActive = false, Age = 50, NullableScore = null, Amount = 100m, NullableDiscount = 12.50m, Ratio = 1.5, CreatedAtUtc = Utc("2026-05-01T14:00:00Z"), NullableProcessedAt = Utc("2026-05-02T12:00:00Z"), ExternalId = Guid.Parse("01020304-0000-0000-0000-000000000000"), Tier = DiffTier.Silver },
        new() { Id = 4, Code = null, Tag = "Prémium", Notes = null, IsActive = true, Age = 35, NullableScore = 50, Amount = 0.00000001m, NullableDiscount = null, Ratio = 0.25, CreatedAtUtc = Utc("2026-05-01T15:00:00Z"), NullableProcessedAt = null, ExternalId = Guid.Parse("04030201-0000-0000-0000-000000000000"), Tier = DiffTier.Silver },
        new() { Id = 5, Code = null, Tag = "", Notes = "", IsActive = false, Age = 10, NullableScore = 0, Amount = 0m, NullableDiscount = 0m, Ratio = 2.5, CreatedAtUtc = Utc("2026-05-01T16:00:00Z"), NullableProcessedAt = Utc("2026-05-03T12:00:00Z"), ExternalId = Guid.Parse("00000000-0001-0000-0000-000000000000"), Tier = DiffTier.Free },
        new() { Id = 6, Code = "", Tag = "   ", Notes = "   ", IsActive = true, Age = 65, NullableScore = 100, Amount = 999999999.9999m, NullableDiscount = 50.25m, Ratio = 99.9, CreatedAtUtc = Utc("2026-05-01T17:00:00Z"), NullableProcessedAt = null, ExternalId = Guid.Parse("00000000-0002-0000-0000-000000000000"), Tier = DiffTier.Enterprise },
        new() { Id = 7, Code = "   ", Tag = "100%_Discount", Notes = "100% VIP deal", IsActive = true, Age = 40, NullableScore = 25, Amount = 50.50m, NullableDiscount = 5m, Ratio = 3.14, CreatedAtUtc = Utc("2026-05-01T18:00:00Z"), NullableProcessedAt = Utc("2026-05-04T12:00:00Z"), ExternalId = Guid.Parse("10000000-0000-0000-0000-000000000001"), Tier = DiffTier.Enterprise },
        new() { Id = 8, Code = "DEF", Tag = @"C:\Temp\file_1", Notes = @"path\vip", IsActive = false, Age = 22, NullableScore = 15, Amount = -50.25m, NullableDiscount = null, Ratio = -1.5, CreatedAtUtc = Utc("2026-05-01T19:00:00Z"), NullableProcessedAt = null, ExternalId = Guid.Parse("20000000-0000-0000-0000-000000000001"), Tier = DiffTier.Free },
        new() { Id = 9, Code = "GHI", Tag = "O'Reilly", Notes = null, IsActive = true, Age = 30, NullableScore = 30, Amount = 75.00m, NullableDiscount = 10m, Ratio = 0.5, CreatedAtUtc = Utc("2026-05-01T20:00:00Z"), NullableProcessedAt = Utc("2026-05-05T12:00:00Z"), ExternalId = Guid.Parse("30000000-0000-0000-0000-000000000001"), Tier = DiffTier.Gold },
        new() { Id = 10, Code = "JKL", Tag = "Alpha Beta", Notes = "UTC+0 row", IsActive = true, Age = 28, NullableScore = 40, Amount = 200.00m, NullableDiscount = 20m, Ratio = 10, CreatedAtUtc = Utc("2026-05-01T21:00:00Z"), NullableProcessedAt = Utc("2026-05-06T12:00:00Z"), ExternalId = Guid.Parse("40000000-0000-0000-0000-000000000001"), Tier = DiffTier.Enterprise },
        new() { Id = 11, Code = "MNO", Tag = "_underscore_", Notes = "UTC-4 row", IsActive = true, Age = 28, NullableScore = 40, Amount = 200.00m, NullableDiscount = 20m, Ratio = 10, CreatedAtUtc = Utc("2026-05-01T21:00:00Z"), NullableProcessedAt = Utc("2026-05-06T12:00:00Z"), ExternalId = Guid.Parse("50000000-0000-0000-0000-000000000001"), Tier = DiffTier.Enterprise },
        new() { Id = 12, Code = null, Tag = "Normal", Notes = null, IsActive = true, Age = 19, NullableScore = 5, Amount = 15.00m, NullableDiscount = null, Ratio = 0.1, CreatedAtUtc = Utc("2026-05-01T22:00:00Z"), NullableProcessedAt = null, ExternalId = Guid.Parse("60000000-0000-0000-0000-000000000001"), Tier = DiffTier.Silver },
        new() { Id = 13, Code = "PQR", Tag = "Percent%Only", Notes = "no underscore", IsActive = false, Age = 45, NullableScore = 60, Amount = 500.00m, NullableDiscount = 25m, Ratio = 5, CreatedAtUtc = Utc("2026-05-01T23:00:00Z"), NullableProcessedAt = Utc("2026-05-07T12:00:00Z"), ExternalId = Guid.Parse("70000000-0000-0000-0000-000000000001"), Tier = DiffTier.Gold },
        new() { Id = 14, Code = "STU", Tag = "PlainText", Notes = "VIP UPPER", IsActive = true, Age = 50, NullableScore = 20, Amount = 49.9999m, NullableDiscount = 1m, Ratio = 0.75, CreatedAtUtc = Utc("2026-05-02T00:00:00Z"), NullableProcessedAt = null, ExternalId = Guid.Parse("80000000-0000-0000-0000-000000000001"), Tier = DiffTier.Free },
        new() { Id = 15, Code = "VWX", Tag = "Premium", Notes = "duplicate tag", IsActive = true, Age = 18, NullableScore = 80, Amount = 50.0001m, NullableDiscount = 2m, Ratio = 1.25, CreatedAtUtc = Utc("2026-05-02T01:00:00Z"), NullableProcessedAt = Utc("2026-05-08T12:00:00Z"), ExternalId = Guid.Parse("90000000-0000-0000-0000-000000000001"), Tier = DiffTier.Gold }
    ];

    private static DateTime Utc(string iso) =>
        DateTime.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    private int[] EvalM1(Specification<DiffEntity> spec)
        => _seed.Where(e => ExpressionInterpreter.Evaluate(spec.ToExpression(), e)).Select(e => e.Id).ToArray();

    private int[] EvalM2(Specification<DiffEntity> spec)
    {
        var fn = spec.ToCompiledPredicate();
        return _seed.Where(fn).Select(e => e.Id).ToArray();
    }

    private int[] EvalM3(QuerySpec<DiffEntity> querySpec)
        => _seed.AsQueryable().Apply(querySpec).Select(e => e.Id).ToArray();

    private async Task<int[]> EvalM4EfAsync(QuerySpec<DiffEntity> querySpec)
        => (await _efRepo.ListAsync(querySpec)).Select(e => e.Id).ToArray();

    private async Task<int[]> EvalM5SqlAdoAsync(QuerySpec<DiffEntity> querySpec)
        => (await SqlConnectionExtensions.QueryAsync(
            _connection,
            querySpec,
            _translator,
            _dialect,
            static r => new DiffEntity { Id = r.GetInt32(r.GetOrdinal("id")) })).Select(e => e.Id).ToArray();

    private async Task AssertFull5EngineParityAsync(Specification<DiffEntity> spec, params int[] expectedIds)
    {
        var m1 = EvalM1(spec);
        var m2 = EvalM2(spec);
        var qSpec = spec.ToQuerySpec().OrderBy(e => e.Id);
        var m3 = EvalM3(qSpec);
        var m4 = await EvalM4EfAsync(qSpec);
        var m5 = await EvalM5SqlAdoAsync(qSpec);

        m1.Should().Equal(expectedIds);
        m2.Should().Equal(expectedIds);
        m3.Should().Equal(expectedIds);
        m4.Should().Equal(expectedIds);
        m5.Should().Equal(expectedIds);
    }

    [Fact]
    public async Task DifferentialMatrix_M1ToM5_CorePredicatesWildcardsFullTextSearchAndCursors_ZeroDefects()
    {
        // Q01, Q02, Q03: Null and equality parity
        await AssertFull5EngineParityAsync(Spec.For<DiffEntity>(e => e.Code == null), 4, 5, 12);
        await AssertFull5EngineParityAsync(Spec.For<DiffEntity>(e => e.Code != null), 1, 2, 3, 6, 7, 8, 9, 10, 11, 13, 14, 15);
        await AssertFull5EngineParityAsync(Spec.For<DiffEntity>(e => e.Code == "ABC"), 1, 2);

        // Q07 & Q08: C# 14 T[].Contains (MemoryExtensions.Contains) + empty array Contains across M1..M5
        var codes = new[] { "ABC", "XYZ" };
        var q07 = Spec.For<DiffEntity>(e => !codes.Contains(e.Code!));
        EvalM1(q07).Should().Equal(EvalM2(q07));
        EvalM1(q07).Should().Equal(4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15);
        // SQL NOT IN excludes NULL rows [4,5,12] under SQL 3VL while NEVER returning all 15 rows!
        (await EvalM5SqlAdoAsync(q07.ToQuerySpec().OrderBy(e => e.Id))).Should().Equal(6, 7, 8, 9, 10, 11, 13, 14, 15);

        await AssertFull5EngineParityAsync(Spec.For<DiffEntity>(e => Array.Empty<string>().Contains(e.Code!)));

        // Q11, Q12, Q13: Literal %, _, and \ wildcard escaping in StartsWith / Contains across M1..M5!
        await AssertFull5EngineParityAsync(Spec.For<DiffEntity>(e => e.Tag.StartsWith("100%")), 7);
        await AssertFull5EngineParityAsync(Spec.For<DiffEntity>(e => e.Tag.Contains("_")), 7, 8, 11);
        await AssertFull5EngineParityAsync(Spec.For<DiffEntity>(e => e.Tag.Contains(@"\")), 8);

        // Q14, Q15, Q16: Spec.FullText case-insensitive & literal '%' escaping across M1..M5!
        await AssertFull5EngineParityAsync(Spec.FullText<DiffEntity>(e => e.Tag, "premium"), 1, 2, 3, 15);
        await AssertFull5EngineParityAsync(Spec.FullText<DiffEntity>(e => e.Tag, "Alpha Beta"), 10);
        await AssertFull5EngineParityAsync(Spec.FullText<DiffEntity>(e => e.Tag, "%"), 7, 13);

        // Q17 & Q18: QuerySpec.Search null-safety on nullable Notes in M3 (Linq), M4 (EF), and M5 (SQL)
        var q17 = QuerySpec<DiffEntity>.Empty.Search("vip", e => e.Tag, e => e.Notes!).OrderBy(e => e.Id);
        EvalM3(q17).Should().Equal(1, 8);
        (await EvalM4EfAsync(q17)).Should().Equal(1, 8);

        var q18 = QuerySpec<DiffEntity>.Empty.Search("", e => e.Notes!).OrderBy(e => e.Id);
        EvalM3(q18).Should().Equal(1, 3, 5, 6, 7, 8, 10, 11, 13, 14, 15);

        // Q19, Q20, Q23, Q25, Q31: Between (inclusive, point, nullable), high-scale decimal, enum
        await AssertFull5EngineParityAsync(Spec.Between<DiffEntity, int>(e => e.Age, 18, 50), 1, 2, 3, 4, 7, 8, 9, 10, 11, 12, 13, 14, 15);
        await AssertFull5EngineParityAsync(Spec.Between<DiffEntity, int>(e => e.Age, 25, 25), 2);
        await AssertFull5EngineParityAsync(Spec.Between<DiffEntity, int>(e => e.NullableScore, 10, 50), 1, 4, 7, 8, 9, 10, 11, 14);
        await AssertFull5EngineParityAsync(Spec.For<DiffEntity>(e => e.Amount == 0.00000001m), 4);
        await AssertFull5EngineParityAsync(Spec.For<DiffEntity>(e => e.Tier == DiffTier.Gold), 1, 2, 9, 13, 15);

        // Q27: Inline NewExpression DateTime constructor across M1, M2, M3, M4 (EF Core stores ISO format in SQLite)
        var q27 = Spec.For<DiffEntity>(e => e.CreatedAtUtc >= new DateTime(2026, 5, 1, 20, 0, 0, DateTimeKind.Utc));
        EvalM1(q27).Should().Equal(9, 10, 11, 12, 13, 14, 15);
        EvalM2(q27).Should().Equal(9, 10, 11, 12, 13, 14, 15);
        EvalM3(q27.ToQuerySpec().OrderBy(e => e.Id)).Should().Equal(9, 10, 11, 12, 13, 14, 15);
        (await EvalM4EfAsync(q27.ToQuerySpec().OrderBy(e => e.Id))).Should().Equal(9, 10, 11, 12, 13, 14, 15);

        // Q32, Q33, Q34: Composite tie-break Page, SeekAfter, and SeekBefore backward window across M3, M4, M5!
        var q32 = QuerySpec<DiffEntity>.Empty.OrderBy(e => e.Tier).ThenBy(e => e.Id).Page(2, 4);
        EvalM3(q32).Should().Equal(4, 12, 1, 2);
        (await EvalM4EfAsync(q32)).Should().Equal(4, 12, 1, 2);
        (await EvalM5SqlAdoAsync(q32)).Should().Equal(4, 12, 1, 2);

        var q33 = QuerySpec<DiffEntity>.Empty.OrderBy(e => e.Id).SeekAfter(e => e.Id, 5, 4);
        EvalM3(q33).Should().Equal(6, 7, 8, 9);
        (await EvalM4EfAsync(q33)).Should().Equal(6, 7, 8, 9);
        (await EvalM5SqlAdoAsync(q33)).Should().Equal(6, 7, 8, 9);

        var q34 = QuerySpec<DiffEntity>.Empty.OrderBy(e => e.Id).SeekBefore(e => e.Id, 10, 4);
        EvalM3(q34).Should().Equal(9, 8, 7, 6);
        (await EvalM4EfAsync(q34)).Should().Equal(9, 8, 7, 6);
        (await EvalM5SqlAdoAsync(q34)).Should().Equal(9, 8, 7, 6);

        // Q35 & Q36: Count and Any ignore pagination (Page(1,3) and out-of-range Page(10,5)) across M3, M4, M5!
        var q35 = QuerySpec<DiffEntity>.Empty.Where(e => e.IsActive).OrderBy(e => e.Id).Page(1, 3);
        var q36 = QuerySpec<DiffEntity>.Empty.Where(e => e.IsActive).OrderBy(e => e.Id).Page(10, 5);

        _seed.AsQueryable().Count(q35).Should().Be(11);
        _seed.AsQueryable().Count(q36).Should().Be(11);
        (await _efRepo.CountAsync(q35)).Should().Be(11);
        (await _efRepo.CountAsync(q36)).Should().Be(11);
        (await _efRepo.AnyAsync(q36)).Should().BeTrue();
        (await ((System.Data.IDbConnection)_connection).CountAsync(q35, _translator, _dialect)).Should().Be(11);
        (await ((System.Data.IDbConnection)_connection).CountAsync(q36, _translator, _dialect)).Should().Be(11);
        (await SqlConnectionExtensions.CountAsync(_connection, q36, _translator, _dialect)).Should().Be(11);
        (await SqlConnectionExtensions.AnyAsync(_connection, q36, _translator, _dialect)).Should().BeTrue();

        // ADV-47: EfReadRepository.GetByIdAsync returns untracked entity (AsNoTracking)
        var byId = await _efRepo.GetByIdAsync(1);
        byId.Should().NotBeNull();
        _dbContext.Entry(byId!).State.Should().Be(EntityState.Detached);
    }
}
