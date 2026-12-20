using System.Data;
using System.Globalization;
using AnyDataBaseFluent.EnumTypes;
using static AnyDataBaseFluent.EnumTypes.DatabaseType;

namespace AnyDataBaseFluent;

internal static class SqlDefault
{
    internal static string Format(DatabaseType provider, SqlDbType type, int? size, object value)
    {
        var invariant = CultureInfo.InvariantCulture;
        return (type, value) switch
        {
            (SqlDbType.Int, int number) => number.ToString(invariant),
            (SqlDbType.SmallInt, short number) => number.ToString(invariant),
            (SqlDbType.BigInt, long number) => number.ToString(invariant),
            (SqlDbType.Float, double number) when double.IsFinite(number) => number.ToString("R", invariant),
            (SqlDbType.Float, float number) when float.IsFinite(number) => number.ToString("R", invariant),
            (SqlDbType.Bit, bool flag) when provider is POSTGRESQL or FIREBIRD => flag ? "TRUE" : "FALSE",
            (SqlDbType.Bit, bool flag) => flag ? "1" : "0",
            (SqlDbType.UniqueIdentifier, Guid id) when provider != ACCESS => $"'{id:D}'",
            (SqlDbType.Date, DateOnly date) when provider != ACCESS =>
                (provider is FIREBIRD or ORACLE ? "DATE " : "") + "'" + date.ToString("yyyy-MM-dd", invariant) + "'",
            (SqlDbType.DateTime or SqlDbType.DateTime2, DateTime timestamp) when provider != ACCESS =>
                Timestamp(provider, timestamp),
            (SqlDbType.Char or SqlDbType.NChar or SqlDbType.VarChar or SqlDbType.NVarChar, string text) =>
                Text(provider, type, size, text),
            _ => throw new ArgumentException("The literal type is incompatible with this column.", nameof(value))
        };
    }

    private static string Timestamp(DatabaseType provider, DateTime timestamp)
    {
        if (timestamp.Kind != DateTimeKind.Unspecified || timestamp.Ticks % TimeSpan.TicksPerSecond != 0)
            throw new ArgumentException("Use an unspecified local timestamp with whole-second precision.", nameof(timestamp));
        var prefix = provider is ORACLE or FIREBIRD ? "TIMESTAMP " : "";
        var format = provider == SQLSERVER ? "yyyy-MM-dd'T'HH:mm:ss" : "yyyy-MM-dd HH:mm:ss";
        return prefix + "'" + timestamp.ToString(format, CultureInfo.InvariantCulture) + "'";
    }

    private static string Text(DatabaseType provider, SqlDbType type, int? size, string text)
    {
        if (text.Length > 4000 || (size > 0 && text.Length > size) ||
            text.Any(ch => char.IsControl(ch) || ch is '\u2028' or '\u2029') ||
            text.Contains('\\') || text.Contains("$(", StringComparison.Ordinal) ||
            (provider == ORACLE && (text.Contains('&') || text.Length == 0)))
            throw new ArgumentException("Invalid or oversized default literal.", nameof(text));
        if (provider == MYSQL && size == ColumnSize.Max)
            throw new NotSupportedException("MySQL large-text literals require a default expression.");

        string prefix = (provider is SQLSERVER or ORACLE) && (type is SqlDbType.NChar or SqlDbType.NVarChar) ? "N" : "";
        return prefix + "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";
    }
}
