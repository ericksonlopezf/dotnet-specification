# Level 09: Official Extensions — Dapper, EF Core, MongoDB, and Result

## Overview

Level 9 demonstrates official infrastructure adapters: Dapper / ADO.NET SQL execution, Entity Framework Core, MongoDB C# Driver v3, and `EricksonLopez.Result`.

## Dapper & Native AOT ADO.NET Execution

```csharp
using EricksonLopez.Specification.Dapper;
using EricksonLopez.Specification.PostgreSql;
using EricksonLopez.Specification.Sql;

var translator = new QuerySpecTranslator<Customer>("customers");
var dialect = PostgreSqlDialect.Default;

// Dapper execution over IDbConnection
IEnumerable<Customer> customers = await connection.QueryAsync(spec, translator, dialect);
Customer? first = await connection.QueryFirstOrDefaultAsync(spec, translator, dialect);
Customer? single = await connection.QuerySingleOrDefaultAsync(spec, translator, dialect);
int count = await connection.CountAsync(spec, translator, dialect);
bool exists = await connection.AnyAsync(spec, translator, dialect);

// Transactional Dapper execution over canonical IUnitOfWork (SpecificationDapperExtensions)
await using IUnitOfWork uow = await connection.BeginUnitOfWorkAsync();
IEnumerable<Customer> uowRows = await uow.QueryAsync(spec, translator, dialect);
await uow.CommitAsync();

// 100% Native AOT execution over DbConnection without reflection materialization
IReadOnlyList<Customer> aotRows = await dbConnection.QueryAsync(
    spec,
    translator,
    dialect,
    static r => new Customer { Id = r.GetGuid(0), Name = r.GetString(1) });
```

## Entity Framework Core Integration

```csharp
using EricksonLopez.Specification.EntityFrameworkCore;

// Enable Spec.FullText SQL translation on DbContextOptionsBuilder
optionsBuilder.UseNpgsql(connectionString).UseSpecification();

// Register EfReadRepository<TDbContext, TEntity> in Dependency Injection
services.AddSpecificationEntityFramework<AppDbContext>();
services.AddEfReadRepository<AppDbContext, Customer>();
```

## MongoDB Driver v3 Integration

```csharp
using EricksonLopez.Specification.MongoDB;

IReadRepository<CustomerDocument> repository = new MongoReadRepository<CustomerDocument>(collection);
IReadOnlyList<CustomerDocument> page = await repository.ListAsync(spec, ct);
int totalMatching = await repository.CountAsync(spec, ct);
```

## Supported SQL Dialects

| Database | Dialect | NuGet Package |
|---|---|---|
| PostgreSQL | `PostgreSqlDialect.Default` | `EricksonLopez.Specification.PostgreSql` |
| SQL Server | `MsSqlDialect.Default` | `EricksonLopez.Specification.MsSql` |
| SQLite | `SqliteDialect.Default` | `EricksonLopez.Specification.Sqlite` |
| MySQL | `MySqlDialect.Default` | `EricksonLopez.Specification.MySql` |
| MariaDB | `MariaDbDialect.Default` | `EricksonLopez.Specification.MariaDb` |
| Oracle | `OracleDialect.Default` / `OracleDialect.Uppercase` | `EricksonLopez.Specification.Oracle` |

## Running Example

See [Level9_Extensions.cs](../../samples/Showcase/Levels/Level9_Extensions.cs).
