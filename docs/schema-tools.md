# Schema tools for BinaryCoffee.AnyDataBaseFluent 2.1

Use the core library for offline script generation and the optional `adbf` .NET tool for files and pipelines. The examples below use the .NET 10 SDK. Neither migration API executes the generated DDL.

## Run the CLI

From the repository root, install the local package into an isolated directory.

```sh
dotnet pack AnyDataBaseFluent.Cli/AnyDataBaseFluent.Cli.csproj -c Release -o artifacts
dotnet tool install BinaryCoffee.AnyDataBaseFluent.Cli --version 2.1.1 --source ./artifacts --tool-path ./artifacts/tools
./artifacts/tools/adbf --help
```

The commands below assume the tool directory is on your PATH. Alternatively, replace `adbf` with `dotnet run --project AnyDataBaseFluent.Cli --` in a checkout.

```sh
adbf validate examples/shop-v2.json
adbf generate examples/shop-v2.json
adbf code examples/shop-v2.json
adbf diff examples/shop-v1.json examples/shop-v2.json
adbf migrate 1 examples/shop-v1.json 2 examples/shop-v2.json
adbf migrate 2 examples/shop-v2.json 1 examples/shop-v1.json --allow-data-loss
adbf scaffold shop.sqlite
adbf scaffold shop.sqlite --json
```

The [first schema](https://github.com/stescobedo92/AnyDataBaseFluent/blob/master/examples/shop-v1.json) defines products with a tenant-specific SKU. The [second schema](https://github.com/stescobedo92/AnyDataBaseFluent/blob/master/examples/shop-v2.json) adds stock, a filtered index and order lines. The rollback removes the new data. Review both scripts and make a backup before applying any destructive operation.

The CLI writes results to standard output and diagnostics to standard error. Exit codes are 0 for success, 1 for invalid input or generation failure, 2 for usage errors and 130 for cancellation. An empty diff succeeds. Redirect results to a new temporary file and keep it only after a successful exit.

## Define a schema with typed selectors

This example is a complete console program. It declares the child first. The generator validates both keys and writes the parent first.

```csharp
using System;
using System.Threading;
using AnyDataBaseFluent;
using AnyDataBaseFluent.EnumTypes;

var schema = DatabaseFactory.Create(DatabaseType.SQLITE)
    .HasTable<OrderLine>(t => t
        .HasColumn(x => x.TenantId)
        .HasColumn(x => x.Sku, size: 32)
        .HasColumn(x => x.Quantity, c => c.HasDefault(1))
        .HasForeignKey<Product>("FK_Products",
            [x => x.TenantId, x => x.Sku],
            [p => p.TenantId, p => p.Sku]))
    .HasTable<Product>(t => t
        .HasColumn(p => p.TenantId, c => c.HasConstraint(k => k.OfType(ConstraintType.NotNull)))
        .HasColumn(p => p.Sku, c => c.HasConstraint(k => k.OfType(ConstraintType.NotNull)), size: 32)
        .HasColumn(p => p.Stock, c => c.HasDefault(0))
        .HasPrimaryKey("PK_Products", p => p.TenantId, p => p.Sku)
        .HasIndex("IX_Available", [p => p.TenantId, p => p.Stock], filter: "Stock > 0"));

using var stop = new CancellationTokenSource();
schema.Validate();
await schema.WriteAsync(Console.Out, stop.Token);

public sealed record Product(int TenantId, string Sku, int Stock);
public sealed record OrderLine(int TenantId, string Sku, int Quantity);
```

- Use direct instance properties. The mapper reads property metadata without executing getters. It maps nullable and non-nullable types alike. Declare `NotNull` explicitly. Strings default to `ColumnSize.Max`, so choose a bounded length for indexed text.
- Use `HasTable<T>("TableName", ...)` and the optional `parentTable` argument of `HasForeignKey<TParent>` to override CLR type names. Use `t.Table` to access the original builder.
- On the original `ITable`, use `HasPrimaryKey("PK", "TenantId", "Sku")`, `HasUniqueKey("UQ", "TenantId", "Code")` or `HasForeignKey("FK", ["TenantId", "Sku"], "Products", ["TenantId", "Sku"])`. Column order matters. Local references must target a matching primary key, unique key or unfiltered unique index. External tables are assumed to exist. Self references are allowed. Cycles between tables require a separate migration.
- Use `HasIndex("IX", ["TenantId", "Code"], unique: true, filter: "Code IS NOT NULL")`. SQL Server, PostgreSQL and SQLite support filtered indexes in this generator. Predicates accept one integer comparison or an `IS NULL` / `IS NOT NULL` test. SQL Server scripts set the options required for filtered indexes. Connections modifying indexed data must also use compatible session options.
- Call `HasDefault` after `OfType`. Use a matching `short`, `int`, `long`, finite `float` or `double`, `bool`, `string`, `Guid`, `DateOnly` or whole-second `DateTime` with `Kind.Unspecified`. Access excludes GUID and calendar defaults. Supply literals only. Do not put secrets in schemas or generated files. Identity columns cannot have defaults.
- `WriteAsync` validates before output and buffers one table at a time. Callers own their writers. Cancellation and I/O errors may leave partial output. Finish configuring a builder before writing and do not share mutable builders between concurrent jobs.

## Compare schemas and generate migrations

```csharp
using System;
using System.IO;
using AnyDataBaseFluent.Migrations;
using AnyDataBaseFluent.Schemas;

var v1 = SchemaDocument.Parse(File.ReadAllText("examples/shop-v1.json")).ToDatabase();
var v2 = SchemaDocument.Parse(File.ReadAllText("examples/shop-v2.json")).ToDatabase();
foreach (var change in SchemaDiff.Compare(v1, v2))
    Console.Error.WriteLine($"{change.Kind} {change.Table} {change.Member}");

var history = new MigrationSeries().Add(1, v1).Add(2, v2);
Console.Write(history.Script(1, 2));
```

Each version captures an immutable representation of the schema. Register nonnegative versions in increasing order with the same provider and database selection. A range includes every intervening step. `history.Script(2, 1, allowDataLoss: true)` generates a reverse script. Recreating a removed object cannot recover its rows. Keep schema files under source control and track applied versions in the deployment system.

The comparison reports rendered table, column, key and index differences. Names are significant. Renames appear as removals and additions. Column position alone does not trigger a migration. Scripts support tables, indexes and simple column additions or removals. Adding a required column needs a default. Changes to existing column types or constraints, standalone key changes, constrained columns and dropping SQL Server columns with bound defaults require manual migration. Treat external dependencies, existing rows, provider-specific limits and transaction semantics as deployment checks. SQLite column removal requires SQLite 3.35 or later.

## Import an existing schema

`adbf scaffold` opens an existing SQLite file read-only with trusted schema disabled. It writes C# by default. Use `--json` to obtain a document for `validate`, `generate`, `diff` or `migrate`. Schema JSON uses camel-case names, enum names instead of integers, a maximum nesting depth of 16 and a CLI input limit of 16 MiB. Unknown fields and duplicates fail validation.

In C#, call `SqliteScaffolder.Read(openConnection)` from `AnyDataBaseFluent.Schemas`. Use `ToFluentCode()`, `ToJson()` or `ToDatabase()` on the result. The caller supplies and closes the connection. Use a trusted, read-only connection and a stable catalog.

SQLite import reads ordinary tables in `main`, mapped integer, text and real columns, scalar defaults, explicit references, primary and unique keys, simple numeric checks and supported indexes. SQLite metadata lacks original constraint names, so imported keys can receive generated names. Types normalize to SQLite storage classes. Views, triggers and data are outside the import. Review unsupported constructs such as generated columns, cascading actions, expression indexes, arbitrary SQL defaults, strict tables and complex checks separately.

For ADO.NET providers exposing compatible `Tables` and `Columns` collections, use `CatalogScaffolder.ReadColumns(openConnection, DatabaseType.SQLSERVER, "dbo")`. This imports base tables, mapped column types, sizes and nullability only. Add identities, constraints, indexes and defaults before using this output for migrations. The implementation has been checked with SQL Server LocalDB.

## License

The library and the `adbf` tool are distributed under the [MIT License](https://github.com/stescobedo92/AnyDataBaseFluent/blob/master/LICENSE).
