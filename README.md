# BinaryCoffee.AnyDataBaseFluent

![Binary Coffee](https://raw.githubusercontent.com/stescobedo92/AnyDataBaseFluent/master/image/binarycoffee.png)

Build a database schema in C# and generate a SQL script for review. The .NET 10 library has no runtime package dependencies. Schema generation works offline. Optional catalog readers accept an open ADO.NET connection.

[NuGet package](https://www.nuget.org/packages/BinaryCoffee.AnyDataBaseFluent/) · [Source and tests](https://github.com/stescobedo92/AnyDataBaseFluent) · [Release notes](https://github.com/stescobedo92/AnyDataBaseFluent/releases) · [MIT License](https://github.com/stescobedo92/AnyDataBaseFluent/blob/master/LICENSE)

## Install

For a new console application, use the .NET 10 SDK.

```sh
dotnet new console --name ShopSchema --framework net10.0
cd ShopSchema
dotnet package add BinaryCoffee.AnyDataBaseFluent --version 2.1.1
```

For an existing .NET 10 project, use the Visual Studio Package Manager Console.

```powershell
Install-Package BinaryCoffee.AnyDataBaseFluent -Version 2.1.1
```

Or add the package reference to your project file and run `dotnet restore`.

```xml
<ItemGroup>
  <PackageReference Include="BinaryCoffee.AnyDataBaseFluent" Version="2.1.1" />
</ItemGroup>
```

## SQL Server example

Replace `Program.cs` with this example and run `dotnet run`. It creates `shop.sql` in the working directory. Choose a new path if that file already exists. The script assumes an existing `Shop` database with the `dbo` schema.

```csharp
using System.Data;
using System.IO;
using AnyDataBaseFluent;
using AnyDataBaseFluent.EnumTypes;

var db = DatabaseFactory.Create(DatabaseType.SQLSERVER)
    .WithName("Shop")
    .HasTable(t => t.WithName("Companies")
        .HasColumn(c => c.WithName("Id").OfType(SqlDbType.Int)
            .IsAutoIncrementing()
            .HasConstraint(k => k.OfType(ConstraintType.PrimaryKey))
            .HasConstraint(k => k.OfType(ConstraintType.NotNull)))
        .HasColumn(c => c.WithName("Name").OfType(SqlDbType.NVarChar, 80)
            .HasConstraint(k => k.OfType(ConstraintType.NotNull))))
    .HasTable(t => t.WithName("Orders")
        .HasColumn(c => c.WithName("CompanyId").OfType(SqlDbType.Int)
            .HasConstraint(k => k.WithName("FK_Orders_Companies")
                .OfType(ConstraintType.ForeignKey).HasReferenceTo("Companies", "Id")))
        .HasColumn(c => c.WithName("Quantity").OfType(SqlDbType.Int)
            .HasConstraint(k => k.OfType(ConstraintType.NotNull))
            .HasConstraint(k => k.OfType(ConstraintType.Check).WithExpression("Quantity > 0"))));

using var writer = new StreamWriter(File.Open("shop.sql", FileMode.CreateNew, FileAccess.Write));
db.Write(writer);
```

The resulting `shop.sql` contains the following statements.

```sql
USE [Shop];
CREATE TABLE [dbo].[Companies] (
    [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [Name] NVARCHAR(80) NOT NULL
);
CREATE TABLE [dbo].[Orders] (
    [CompanyId] INT,
    [Quantity] INT NOT NULL CHECK ([Quantity] > 0),
    CONSTRAINT [FK_Orders_Companies] FOREIGN KEY ([CompanyId]) REFERENCES [dbo].[Companies] ([Id])
);
```

## SQLite example

Run this second example on its own. It writes a script to standard output. Enable foreign keys on each SQLite connection when applying scripts with references.

```csharp
using System;
using System.Data;
using System.IO;
using AnyDataBaseFluent;
using AnyDataBaseFluent.EnumTypes;

using var writer = new StreamWriter(Console.OpenStandardOutput());
DatabaseFactory.Create(DatabaseType.SQLITE)
    .HasTable(t => t.WithName("Products")
        .HasColumn(c => c.WithName("Id").OfType(SqlDbType.Int)
            .IsAutoIncrementing()
            .HasConstraint(k => k.OfType(ConstraintType.PrimaryKey)))
        .HasColumn(c => c.WithName("Sku").OfType(SqlDbType.VarChar, 40)
            .HasConstraint(k => k.OfType(ConstraintType.NotNull))
            .HasConstraint(k => k.OfType(ConstraintType.Unique))))
    .Write(writer);
```

```sql
CREATE TABLE "Products" (
    "Id" INTEGER PRIMARY KEY AUTOINCREMENT,
    "Sku" TEXT NOT NULL UNIQUE
);
```

## Schema tools in 2.1

The [schema tools guide](https://github.com/stescobedo92/AnyDataBaseFluent/blob/master/docs/schema-tools.md) covers typed selectors, literal defaults, composite keys, filtered indexes, automatic dependency ordering and asynchronous output. It also shows how to compare schemas, generate versioned migrations, read existing catalogs and use the optional `adbf` CLI.

From a checkout, run the following commands to try both [example schemas](https://github.com/stescobedo92/AnyDataBaseFluent/tree/master/examples).

```sh
dotnet run --project AnyDataBaseFluent.Cli -- validate examples/shop-v2.json
dotnet run --project AnyDataBaseFluent.Cli -- diff examples/shop-v1.json examples/shop-v2.json
dotnet run --project AnyDataBaseFluent.Cli -- generate examples/shop-v2.json
```

## Provider behavior

| DatabaseType | Database selection and constraints |
| --- | --- |
| `SQLSERVER` | `WithName` emits `USE`. The default schema is `dbo`. |
| `POSTGRESQL` | `WithName` emits a psql `\connect` command. Omit it for SQL-only clients. |
| `MYSQL` | Use MySQL 8.0.16+ for enforced checks. Tables use InnoDB and table-level foreign keys. |
| `ORACLE` | `WithName` sets the current schema. Use the exact case of the schema name. |
| `FIREBIRD` | Target Firebird 4+. `WithName` accepts an isql database alias. Omit it for SQL-only clients. |
| `SQLITE` | The connection selects the file. Text lengths do not impose a limit. |
| `ACCESS` | The connection selects the file. Run one statement at a time. `Check` is unsupported. |

Use `UsingSchema("Sales")` on a database to qualify its tables. A table can override this with `UsingSchema("Inventory", true)`. A reference inherits the table schema unless overridden on the column or constraint. SQLite, Access and Firebird reject explicit schema qualification. Tables in the same script are ordered by their foreign keys. References to external tables must already exist when applying the script.

## Types and safety

- Use `SqlDbType.Int`, `BigInt`, `SmallInt`, `Bit`, `Float`, `Date`, `DateTime`, `DateTime2` or `UniqueIdentifier` without a size. Supply a positive length for `Char`, `NChar`, `VarChar` and `NVarChar`. Use `ColumnSize.Max` for large variable-length text. The generator rejects unsupported types and sizes.
- Use `Int` or `BigInt` for an identity column. Access requires `Int`. Declare an identity as a primary key for SQLite and MySQL. Keep `NotNull` unnamed.
- Provide one plain identifier per argument. Start with an ASCII letter or underscore, then use ASCII letters, digits or underscores. Limits are 63 characters for PostgreSQL and Firebird, 64 for Access and MySQL, and 128 for the other providers. The library adds delimiters.
- A `Check` expression compares its own numeric column (`SmallInt`, `Int`, `BigInt` or `Float`) to one signed 64-bit integer using `=`, `<>`, `<`, `<=`, `>` or `>=`. Use the original column spelling. SQL fragments, comments, functions and additional conditions are rejected.
- Choose databases, schemas and object names from an application-owned list. Keep file paths and the number of definitions under application control. A syntactically valid name can still refer to an unauthorized object.
- Finish configuring the builder before calling `Write`. It validates the definitions before emitting text. The caller owns and disposes the writer. Use a separate builder per operation and discard incomplete files after I/O failures.

## Upgrading from 1.2.0

Version 2 targets `net10.0` only. The fluent interfaces and `DatabaseFactory.Create` remain the public entry points. Rebuild custom subclasses against the new provider constructors and typed factories. Review existing names, lengths, expressions and generated scripts before deployment. Columns and constraints that were previously omitted now appear in the script.

## Development

To test an unpublished build, run these commands and add `--source /path/to/artifacts` to the package installation command.

```sh
dotnet restore --locked-mode
dotnet test -c Release --no-restore
dotnet pack AnyDataBaseFluent/AnyDataBaseFluent.csproj -c Release --no-build -o artifacts
dotnet pack AnyDataBaseFluent.Cli/AnyDataBaseFluent.Cli.csproj -c Release --no-build -o artifacts
pwsh -File eng/Test-Package.ps1
```
