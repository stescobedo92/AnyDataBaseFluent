using System.Data;
using System.Data.Common;
using System.Globalization;
using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Schemas;

/// <summary>
/// Imports base tables, column types, sizes and nullability from ADO.NET providers
/// with information-schema-style Tables and Columns collections. No keys or defaults are inferred.
/// </summary>
public static class CatalogScaffolder
{
    public static SchemaDocument ReadColumns(DbConnection connection, DatabaseType provider, string schema)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (connection.State != ConnectionState.Open)
            throw new InvalidOperationException("An open connection is required.");
        provider.QuoteSchema(schema);
        using var tables = connection.GetSchema("Tables");
        using var columns = connection.GetSchema("Columns");
        return Map(provider, schema, tables, columns);
    }

    internal static SchemaDocument Map(DatabaseType provider, string schema, DataTable tables, DataTable columns)
    {
        var names = tables.Rows.Cast<DataRow>()
            .Where(r => Field(r, "TABLE_SCHEMA") == schema &&
                Field(r, "TABLE_TYPE").ToUpperInvariant() is "TABLE" or "BASE TABLE")
            .Select(r => Field(r, "TABLE_NAME"))
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (names.Length == 0)
            throw new InvalidOperationException("No base tables were found in this schema.");

        var byTable = columns.Rows.Cast<DataRow>()
            .Where(r => Field(r, "TABLE_SCHEMA") == schema)
            .ToLookup(r => Field(r, "TABLE_NAME"), StringComparer.Ordinal);

        var result = new SchemaDocument
        {
            Provider = provider,
            Schema = schema,
            Tables = names.Select(name => new TableDefinition
            {
                Name = name,
                Columns = byTable[name].OrderBy(row => Number(row, "ORDINAL_POSITION")).Select(MapColumn).ToArray()
            }).ToArray()
        };
        result.ToDatabase().Validate();
        return result;
    }

    private static ColumnDefinition MapColumn(DataRow row)
    {
        var type = Field(row, "DATA_TYPE").ToUpperInvariant() switch
        {
            "INT" or "INTEGER" or "INT4" => SqlDbType.Int,
            "BIGINT" or "INT8" => SqlDbType.BigInt,
            "SMALLINT" or "INT2" => SqlDbType.SmallInt,
            "BIT" or "BOOLEAN" or "BOOL" => SqlDbType.Bit,
            "FLOAT" or "FLOAT8" or "DOUBLE" or "DOUBLE PRECISION" => SqlDbType.Float,
            "DATE" => SqlDbType.Date,
            "DATETIME" => SqlDbType.DateTime,
            "DATETIME2" or "TIMESTAMP WITHOUT TIME ZONE" => SqlDbType.DateTime2,
            "UUID" or "UNIQUEIDENTIFIER" => SqlDbType.UniqueIdentifier,
            "VARCHAR" or "VARCHAR2" or "CHARACTER VARYING" => SqlDbType.VarChar,
            "NVARCHAR" or "NVARCHAR2" => SqlDbType.NVarChar,
            "CHAR" or "CHARACTER" => SqlDbType.Char,
            "NCHAR" => SqlDbType.NChar,
            "TEXT" or "LONGTEXT" => SqlDbType.VarChar,
            _ => throw new NotSupportedException("No automatic mapping exists for this catalog column type.")
        };
        bool sized = type is SqlDbType.VarChar or SqlDbType.NVarChar or SqlDbType.Char or SqlDbType.NChar;
        return new ColumnDefinition
        {
            Name = Field(row, "COLUMN_NAME"),
            Type = type,
            Size = !sized ? null : row.IsNull("CHARACTER_MAXIMUM_LENGTH") ||
                Field(row, "DATA_TYPE").ToUpperInvariant() is "TEXT" or "LONGTEXT"
                ? ColumnSize.Max : Number(row, "CHARACTER_MAXIMUM_LENGTH"),
            NotNull = Field(row, "IS_NULLABLE").ToUpperInvariant() switch
            {
                "NO" or "FALSE" => true,
                "YES" or "TRUE" => false,
                _ => throw new NotSupportedException("Unknown catalog nullability.")
            }
        };
    }

    private static string Field(DataRow row, string field) =>
        row.Table.Columns.Contains(field) && row[field] is string text ? text :
            throw new NotSupportedException($"The provider requires the {field} metadata field.");

    private static int Number(DataRow row, string field) =>
        Convert.ToInt32(row[field], CultureInfo.InvariantCulture);
}
