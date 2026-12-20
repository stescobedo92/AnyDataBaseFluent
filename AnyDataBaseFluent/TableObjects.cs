using AnyDataBaseFluent.EnumTypes;
using static AnyDataBaseFluent.EnumTypes.DatabaseType;

namespace AnyDataBaseFluent;

internal sealed record TableReference(string Table, string[] Columns, string? Schema)
{
    public string Target(string? inherited) => SqlDialect.Qualified(Schema ?? inherited, Table);
}

internal sealed record TableKey(ConstraintType Type, string Name, string[] Columns, TableReference? Reference)
{
    public string Definition(string? schema)
    {
        var kind = Type switch
        {
            ConstraintType.PrimaryKey => "PRIMARY KEY",
            ConstraintType.Unique => "UNIQUE",
            ConstraintType.ForeignKey => "FOREIGN KEY",
            _ => throw new InvalidOperationException("Invalid table constraint.")
        };
        var definition = $"CONSTRAINT {Name} {kind} ({string.Join(", ", Columns)})";
        if (Reference is not null)
            definition += $" REFERENCES {Reference.Target(schema)} ({string.Join(", ", Reference.Columns)})";
        return definition;
    }
}

internal sealed class TableIndex
{
    public string Name { get; }
    public string[] Columns { get; }
    public bool Unique { get; }
    public string? FilterColumn { get; }
    public string? Filter { get; }
    public bool NumericFilter { get; }

    public TableIndex(DatabaseType provider, string name, string[] columns, bool unique, string? filter)
    {
        Name = provider.Quote(name);
        Columns = provider.QuoteColumns(columns);
        Unique = unique;
        if (filter is null)
            return;
        if (provider is not (SQLSERVER or SQLITE or POSTGRESQL))
            throw new NotSupportedException("Filtered indexes require SQL Server, SQLite or PostgreSQL.");
        if (filter.Length > 256)
            throw new ArgumentException("Index filter too long.", nameof(filter));

        foreach (var suffix in new[] { " IS NOT NULL", " IS NULL" })
        {
            if (filter.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                FilterColumn = provider.Quote(filter[..^suffix.Length]);
                Filter = FilterColumn + suffix;
                return;
            }
        }
        (FilterColumn, Filter) = ConstraintBase.ParseComparison(provider, filter);
        NumericFilter = true;
    }

    public string Scope(DatabaseType provider, string? schema, string table) =>
        provider is SQLSERVER or MYSQL or ACCESS ? SqlDialect.Qualified(table, Name) : SqlDialect.Qualified(schema, Name);

    public string Create(DatabaseType provider, string? schema, string table)
    {
        var index = provider == ORACLE ? SqlDialect.Qualified(schema, Name) : Name;
        // Some clients, including sqlcmd, start with QUOTED_IDENTIFIER off.
        const string filteredOptions = "SET ANSI_NULLS, ANSI_PADDING, ANSI_WARNINGS, ARITHABORT, CONCAT_NULL_YIELDS_NULL, QUOTED_IDENTIFIER ON; SET NUMERIC_ROUNDABORT OFF; ";
        var options = provider == SQLSERVER && Filter is not null ? filteredOptions : string.Empty;
        return $"{options}CREATE {(Unique ? "UNIQUE " : "")}INDEX {index} ON {table} ({string.Join(", ", Columns)})" +
            (Filter is null ? ";" : $" WHERE {Filter};");
    }

    public string Drop(DatabaseType provider, string? schema, string table) =>
        provider is SQLSERVER or MYSQL or ACCESS
            ? $"DROP INDEX {Name} ON {table};"
            : $"DROP INDEX {SqlDialect.Qualified(schema, Name)};";
}
