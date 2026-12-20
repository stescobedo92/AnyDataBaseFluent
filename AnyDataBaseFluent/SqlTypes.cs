using System.Data;
using System.Globalization;
using AnyDataBaseFluent.EnumTypes;
using static AnyDataBaseFluent.EnumTypes.DatabaseType;

namespace AnyDataBaseFluent;

internal static class SqlTypes
{
    public static string Resolve(DatabaseType provider, SqlDbType type, int? size)
    {
        if (type is SqlDbType.NVarChar or SqlDbType.VarChar or SqlDbType.NChar or SqlDbType.Char)
            return Text(provider, type, size);
        if (size.HasValue)
            throw new ArgumentException("A size is only supported for character types.", nameof(size));

        // Never render enum names or caller-provided type strings.
        return type switch
        {
            SqlDbType.Int => provider switch
            {
                SQLSERVER or MYSQL => "INT",
                ACCESS => "LONG",
                ORACLE => "NUMBER(10)",
                _ => "INTEGER"
            },
            SqlDbType.BigInt => provider switch
            {
                ORACLE => "NUMBER(19)",
                SQLITE => "INTEGER",
                _ => "BIGINT"
            },
            SqlDbType.SmallInt => provider switch
            {
                ACCESS => "SHORT",
                ORACLE => "NUMBER(5)",
                SQLITE => "INTEGER",
                _ => "SMALLINT"
            },
            SqlDbType.Bit => provider switch
            {
                SQLSERVER or ACCESS => "BIT",
                SQLITE => "INTEGER",
                ORACLE => "NUMBER(1)",
                _ => "BOOLEAN"
            },
            SqlDbType.Date => provider switch
            {
                ACCESS => "DATETIME",
                SQLITE => "TEXT",
                _ => "DATE"
            },
            SqlDbType.DateTime or SqlDbType.DateTime2 => provider switch
            {
                SQLSERVER when type == SqlDbType.DateTime2 => "DATETIME2",
                SQLSERVER or MYSQL or ACCESS => "DATETIME",
                SQLITE => "TEXT",
                _ => "TIMESTAMP"
            },
            SqlDbType.UniqueIdentifier => provider switch
            {
                SQLSERVER => "UNIQUEIDENTIFIER",
                POSTGRESQL => "UUID",
                ACCESS => "GUID",
                SQLITE => "TEXT",
                _ => "CHAR(36)"
            },
            SqlDbType.Float => provider switch
            {
                SQLSERVER => "FLOAT",
                ACCESS or MYSQL => "DOUBLE",
                SQLITE => "REAL",
                _ => "DOUBLE PRECISION"
            },
            _ => throw new NotSupportedException("The column type is not supported.")
        };
    }

    private static string Text(DatabaseType provider, SqlDbType type, int? size)
    {
        bool variable = type is SqlDbType.VarChar or SqlDbType.NVarChar;
        bool unicode = type is SqlDbType.NChar or SqlDbType.NVarChar;
        if (variable && size == ColumnSize.Max)
        {
            return provider switch
            {
                SQLSERVER => unicode ? "NVARCHAR(MAX)" : "VARCHAR(MAX)",
                MYSQL => "LONGTEXT",
                ACCESS => "MEMO",
                ORACLE => unicode ? "NCLOB" : "CLOB",
                FIREBIRD => "BLOB SUB_TYPE TEXT",
                _ => "TEXT"
            };
        }

        int limit = provider switch
        {
            ACCESS => 255,
            MYSQL when !variable => 255,
            ORACLE when !variable => unicode ? 1000 : 2000,
            ORACLE => unicode ? 2000 : 4000,
            SQLSERVER when unicode => 4000,
            _ => 8000
        };
        if (size is null or <= 0 || size > limit)
            throw new ArgumentOutOfRangeException(nameof(size), $"Expected a length between 1 and {limit}.");

        // SQLite uses TEXT affinity and does not enforce a declared character width.
        if (provider == SQLITE)
            return "TEXT";

        string sqlType = provider switch
        {
            ACCESS => "TEXT",
            ORACLE when variable => unicode ? "NVARCHAR2" : "VARCHAR2",
            ORACLE or SQLSERVER when unicode => variable ? "NVARCHAR" : "NCHAR",
            _ => variable ? "VARCHAR" : "CHAR"
        };
        return string.Create(CultureInfo.InvariantCulture, $"{sqlType}({size.Value})");
    }
}
