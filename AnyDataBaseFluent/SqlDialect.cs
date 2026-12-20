using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Exception;
using static AnyDataBaseFluent.EnumTypes.DatabaseType;

namespace AnyDataBaseFluent;

internal static class SqlDialect
{
    // The same single-token rule also protects client commands (psql and isql).
    // Do not accept qualified names, connection strings, paths or SQL fragments.
    private static void ValidateIdentifier(DatabaseType provider, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int limit = provider switch
        {
            POSTGRESQL or FIREBIRD => 63,
            MYSQL or ACCESS => 64,
            SQLSERVER or ORACLE or SQLITE => 128,
            _ => throw new NotSupportedException("Unknown database provider.")
        };

        if (name.Length == 0 || name.Length > limit || char.IsAsciiDigit(name[0]))
            throw new ArgumentException($"Expected an identifier of 1 to {limit} characters starting with a letter or underscore.", nameof(name));

        foreach (char ch in name)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch != '_')
                throw new ArgumentException("Identifiers may only contain ASCII letters, digits and underscores.", nameof(name));
        }
    }

    public static string Quote(this DatabaseType provider, string name)
    {
        ValidateIdentifier(provider, name);
        return provider switch
        {
            SQLSERVER or ACCESS => $"[{name}]",
            MYSQL => $"`{name}`",
            _ => $"\"{name}\""
        };
    }

    public static string QuoteSchema(this DatabaseType provider, string schema)
    {
        string quoted = provider.Quote(schema);
        if (provider is SQLITE or ACCESS or FIREBIRD)
            throw new NotSupportedException("Schema qualification is unavailable for this provider.");
        return quoted;
    }

    public static string? UseDatabase(this DatabaseType provider, string name)
    {
        if (provider is SQLSERVER or MYSQL)
            return $"USE {provider.Quote(name)};";
        if (provider == ORACLE)
            return $"ALTER SESSION SET CURRENT_SCHEMA = {provider.Quote(name)};";

        ValidateIdentifier(provider, name);
        return provider switch
        {
            POSTGRESQL => $"\\connect {name}",
            FIREBIRD => $"CONNECT '{name}';",
            _ => null // SQLite and Access use the connection's database.
        };
    }

    public static void WriteQualifiedName(this StreamWriter writer, string? schema, string name)
    {
        if (schema is not null)
        {
            writer.Write(schema);
            writer.Write('.');
        }
        writer.Write(name);
    }

    public static AnyDatabaseFluentDatabaseException MissingTableName(this DatabaseType provider)
    {
        const string message = "A table name is required.";
        return provider switch
        {
            SQLSERVER => new AnyDataBaseFluentSqlServerException(message),
            MYSQL => new AnyDataBaseFluentMySqlException(message),
            POSTGRESQL => new AnyDataBaseFluentPostgreSqlException(message),
            ORACLE => new AnyDataBaseFluentOracleException(message),
            FIREBIRD => new AnyDatabaseFluentFirebirdException(message),
            SQLITE => new AnyDataBaseFluentSqliteException(message),
            ACCESS => new AnyDataBaseFluentAccessException(message),
            _ => new AnyDatabaseFluentDatabaseException(message)
        };
    }
}
