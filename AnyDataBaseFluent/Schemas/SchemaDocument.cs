using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent.Schemas;

/// <summary>A declarative schema for the CLI, catalog import and fluent code generation.</summary>
public sealed record SchemaDocument
{
    public required DatabaseType Provider { get; init; }
    public string? Database { get; init; }
    public string? Schema { get; init; }
    public required TableDefinition[] Tables { get; init; }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        MaxDepth = 16,
        Converters =
        {
            new JsonStringEnumConverter<DatabaseType>(allowIntegerValues: false),
            new JsonStringEnumConverter<SqlDbType>(allowIntegerValues: false),
            new JsonStringEnumConverter<ConstraintType>(allowIntegerValues: false)
        }
    };

    public static SchemaDocument Parse(string json) =>
        JsonSerializer.Deserialize<SchemaDocument>(json, Options) ?? throw new JsonException("Expected a schema document.");

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public IDatabase ToDatabase()
    {
        ArgumentNullException.ThrowIfNull(Tables);
        var database = DatabaseFactory.Create(Provider);
        if (Database is not null)
            database.WithName(Database);
        if (Schema is not null)
            database.UsingSchema(Schema);

        foreach (var table in Tables)
        {
            ArgumentNullException.ThrowIfNull(table);
            database.HasTable(table.Configure);
        }
        return database;
    }

    public string ToFluentCode()
    {
        ToDatabase().Validate();
        return FluentCode.Render(this);
    }
}

public sealed record TableDefinition
{
    public required string Name { get; init; }
    public string? Schema { get; init; }
    public required ColumnDefinition[] Columns { get; init; }
    public KeyDefinition[] Keys { get; init; } = [];
    public IndexDefinition[] Indexes { get; init; } = [];

    internal void Configure(ITable table)
    {
        ArgumentNullException.ThrowIfNull(Columns);
        ArgumentNullException.ThrowIfNull(Keys);
        ArgumentNullException.ThrowIfNull(Indexes);
        table.WithName(Name);
        if (Schema is not null)
            table.UsingSchema(Schema, true);
        foreach (var column in Columns)
        {
            ArgumentNullException.ThrowIfNull(column);
            table.HasColumn(column.Configure);
        }
        foreach (var key in Keys)
        {
            ArgumentNullException.ThrowIfNull(key);
            key.Configure(table);
        }
        foreach (var index in Indexes)
        {
            ArgumentNullException.ThrowIfNull(index);
            table.HasIndex(index.Name, index.Columns, index.Unique, index.Filter);
        }
    }
}

public sealed record ColumnDefinition
{
    public required string Name { get; init; }
    public required SqlDbType Type { get; init; }
    public int? Size { get; init; }
    public bool Identity { get; init; }
    public bool NotNull { get; init; }
    public bool PrimaryKey { get; init; }
    public bool Unique { get; init; }
    public string? Check { get; init; }
    public JsonElement? Default { get; init; }

    internal void Configure(IColumn column)
    {
        column.WithName(Name);
        if (Size is int length)
            column.OfType(Type, length);
        else
            column.OfType(Type);
        if (Identity)
            column.IsAutoIncrementing();
        if (Default is not null)
            column.HasDefault(DefaultValue());
        if (NotNull)
            column.HasConstraint(c => c.OfType(ConstraintType.NotNull));
        if (PrimaryKey)
            column.HasConstraint(c => c.OfType(ConstraintType.PrimaryKey));
        if (Unique)
            column.HasConstraint(c => c.OfType(ConstraintType.Unique));
        if (Check is not null)
            column.HasConstraint(c => c.OfType(ConstraintType.Check).WithExpression(Check));
    }

    internal object DefaultValue()
    {
        var value = Default!.Value;
        return Type switch
        {
            SqlDbType.SmallInt => value.GetInt16(),
            SqlDbType.Int => value.GetInt32(),
            SqlDbType.BigInt => value.GetInt64(),
            SqlDbType.Float => value.GetDouble(),
            SqlDbType.Bit => value.GetBoolean(),
            SqlDbType.UniqueIdentifier => value.GetGuid(),
            SqlDbType.Date => value.Deserialize<DateOnly>(),
            SqlDbType.DateTime or SqlDbType.DateTime2 => value.GetDateTime(),
            SqlDbType.Char or SqlDbType.NChar or SqlDbType.NVarChar or SqlDbType.VarChar =>
                value.GetString() ?? throw new JsonException("Expected a string."),
            _ => throw new NotSupportedException("Unsupported default type.")
        };
    }
}

public sealed record KeyDefinition
{
    public required ConstraintType Kind { get; init; }
    public required string Name { get; init; }
    public required string[] Columns { get; init; }
    public string? ReferencedTable { get; init; }
    public string[]? ReferencedColumns { get; init; }
    public string? ReferencedSchema { get; init; }

    internal void Configure(ITable table)
    {
        if (Kind != ConstraintType.ForeignKey &&
            (ReferencedTable is not null || ReferencedColumns is not null || ReferencedSchema is not null))
            throw new ArgumentException("Only a foreign key can specify a target.");
        switch (Kind)
        {
            case ConstraintType.PrimaryKey:
                table.HasPrimaryKey(Name, Columns);
                break;
            case ConstraintType.Unique:
                table.HasUniqueKey(Name, Columns);
                break;
            case ConstraintType.ForeignKey when ReferencedTable is not null && ReferencedColumns is not null:
                table.HasForeignKey(Name, Columns, ReferencedTable, ReferencedColumns, ReferencedSchema);
                break;
            default:
                throw new ArgumentException("Specify a primary, unique or complete foreign key.");
        }
    }
}

public sealed record IndexDefinition
{
    public required string Name { get; init; }
    public required string[] Columns { get; init; }
    public bool Unique { get; init; }
    public string? Filter { get; init; }
}
