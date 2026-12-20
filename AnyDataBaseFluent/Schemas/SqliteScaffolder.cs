using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Schemas;

/// <summary>Reads the main catalog of an open SQLite connection. The caller owns the connection.</summary>
public static partial class SqliteScaffolder
{
    public static SchemaDocument Read(DbConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (connection.State != ConnectionState.Open)
            throw new InvalidOperationException("Open the SQLite connection before reading its schema.");

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT t.name, s.sql, t.type, t.wr, t.strict
            FROM pragma_table_list AS t JOIN main.sqlite_schema AS s ON s.name=t.name AND s.type='table'
            WHERE t.schema='main' AND substr(t.name,1,7)<>'sqlite_' ORDER BY t.name
            """;
        var definitions = new List<(string Name, string Sql)>();
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read())
            {
                if (rows.GetString(2) != "table" || rows.GetInt32(3) != 0 || rows.GetInt32(4) != 0)
                    throw new NotSupportedException("Only ordinary SQLite rowid tables can be scaffolded.");
                definitions.Add((rows.GetString(0), rows.GetString(1)));
            }
        }

        var tables = new List<TableDefinition>();
        foreach (var (name, sql) in definitions)
            tables.Add(ReadTable(connection, name, sql));

        var result = new SchemaDocument { Provider = DatabaseType.SQLITE, Tables = tables.ToArray() };
        result.ToDatabase().Validate();
        return result;
    }

    private static TableDefinition ReadTable(DbConnection connection, string name, string sql)
    {
        var declaration = QuotedString().Replace(sql, "''");
        if (UnsupportedOptions().IsMatch(declaration))
            throw new NotSupportedException("Unsupported SQLite collation, conflict handling or deferred reference.");

        bool identity = AutoIncrement().IsMatch(declaration);
        bool primaryAliasesRowId = false;
        var columns = new List<ColumnDefinition>();
        var primary = new SortedDictionary<int, string>();
        var keys = new List<KeyDefinition>();
        var indexes = new List<IndexDefinition>();

        using var command = TableCommand(connection, name);
        command.CommandText = """
            SELECT name, type, "notnull", dflt_value, pk, hidden
            FROM pragma_table_xinfo($table, 'main') ORDER BY cid
            """;
        using (var rows = command.ExecuteReader())
        {
            while (rows.Read())
            {
                if (rows.GetInt32(5) != 0)
                    throw new NotSupportedException("Hidden and generated columns cannot be scaffolded.");
                string field = rows.GetString(0);
                string declared = rows.GetString(1).Trim().ToUpperInvariant();
                var type = declared switch
                {
                    "INTEGER" or "INT" or "BIGINT" => SqlDbType.BigInt,
                    "TEXT" or "VARCHAR" or "NVARCHAR" => SqlDbType.NVarChar,
                    _ when SizedText().IsMatch(declared) => SqlDbType.NVarChar,
                    "REAL" or "DOUBLE" or "FLOAT" => SqlDbType.Float,
                    _ => throw new NotSupportedException("The SQLite declared type has no lossless mapping.")
                };
                int position = rows.GetInt32(4);
                if (position != 0)
                {
                    primary.Add(position, field);
                    primaryAliasesRowId = declared == "INTEGER";
                }
                columns.Add(new ColumnDefinition
                {
                    Name = field, Type = type, NotNull = rows.GetInt32(2) != 0,
                    Size = type == SqlDbType.NVarChar ? ColumnSize.Max : null,
                    Identity = position != 0 && identity,
                    Default = rows.IsDBNull(3) ? null : ParseDefault(rows.GetString(3), type)
                });
            }
        }

        if (primary.Count == 1)
        {
            int i = columns.FindIndex(c => c.Name == primary[1]);
            if (columns[i].Type == SqlDbType.BigInt && !primaryAliasesRowId)
                throw new NotSupportedException("Converting a non-INTEGER single primary key would change SQLite rowid semantics.");
            columns[i] = columns[i] with { PrimaryKey = true };
        }
        else if (primary.Count > 1)
            keys.Add(new() { Kind = ConstraintType.PrimaryKey, Name = "PK_1", Columns = primary.Values.ToArray() });

        var checks = CheckExpression().Matches(declaration);
        if (checks.Count != CheckToken().Count(declaration))
            throw new NotSupportedException("Unsupported SQLite CHECK expression.");
        foreach (Match check in checks)
        {
            var expression = NormalizePredicate(check.Groups[1].Value);
            string owner = ConstraintBase.ParseComparison(DatabaseType.SQLITE, expression).Column;
            int i = columns.FindIndex(c => DatabaseType.SQLITE.Quote(c.Name) == owner);
            if (i < 0 || columns[i].Check is not null)
                throw new NotSupportedException("Only one simple check per numeric column can be imported.");
            columns[i] = columns[i] with { Check = expression };
        }

        ReadIndexes(connection, name, keys, indexes);
        ReadReferences(connection, name, keys);
        return new TableDefinition { Name = name, Columns = columns.ToArray(), Keys = keys.ToArray(), Indexes = indexes.ToArray() };
    }

    private static void ReadIndexes(DbConnection connection, string name, List<KeyDefinition> keys, List<IndexDefinition> indexes)
    {
        using var command = TableCommand(connection, name);
        command.CommandText = """
            SELECT i.name, i."unique", i.origin, i.partial, x.name, x."desc", x.coll, s.sql
            FROM pragma_index_list($table, 'main') i
            JOIN pragma_index_xinfo(i.name, 'main') x ON x."key"=1
            LEFT JOIN main.sqlite_schema s ON s.name=i.name AND s.type='index'
            WHERE i.origin<>'pk' ORDER BY i.name, x.seqno
            """;
        using var rows = command.ExecuteReader();
        var fields = new List<string>();
        string? current = null, filter = null;
        bool unique = false, constraint = false;
        while (rows.Read())
        {
            if (rows.IsDBNull(4) || rows.GetInt32(5) != 0 || rows.GetString(6) != "BINARY")
                throw new NotSupportedException("Expression, descending and collated indexes are unsupported.");
            var index = rows.GetString(0);
            if (index != current)
            {
                Finish();
                current = index;
                unique = rows.GetInt32(1) != 0;
                constraint = rows.GetString(2) == "u";
                filter = null;
                if (rows.GetInt32(3) != 0)
                {
                    var sql = rows.GetString(7);
                    int offset = sql.LastIndexOf(" WHERE ", StringComparison.OrdinalIgnoreCase);
                    if (offset < 0)
                        throw new NotSupportedException("Cannot parse the partial index predicate.");
                    filter = NormalizePredicate(sql[(offset + 7)..]);
                }
            }
            fields.Add(rows.GetString(4));
        }
        Finish();

        void Finish()
        {
            if (current is null)
                return;
            if (constraint)
                keys.Add(new() { Name = $"UQ_{keys.Count}", Kind = ConstraintType.Unique, Columns = fields.ToArray() });
            else
                indexes.Add(new() { Name = current, Columns = fields.ToArray(), Unique = unique, Filter = filter });
            fields.Clear();
        }
    }

    private static void ReadReferences(DbConnection connection, string name, List<KeyDefinition> keys)
    {
        using var command = TableCommand(connection, name);
        command.CommandText = """
            SELECT id, "table", "from", "to", on_update, on_delete
            FROM pragma_foreign_key_list($table, 'main') ORDER BY id, seq
            """;
        using var rows = command.ExecuteReader();
        var fields = new List<string>();
        var targets = new List<string>();
        int current = -1;
        string? target = null;
        while (rows.Read())
        {
            if (rows.IsDBNull(3) || rows.GetString(4) != "NO ACTION" || rows.GetString(5) != "NO ACTION")
                throw new NotSupportedException("Only explicit foreign keys with NO ACTION are supported.");
            int id = rows.GetInt32(0);
            if (id != current)
            {
                Finish();
                current = id;
                target = rows.GetString(1);
            }
            fields.Add(rows.GetString(2));
            targets.Add(rows.GetString(3));
        }
        Finish();

        void Finish()
        {
            if (target is null)
                return;
            keys.Add(new KeyDefinition
            {
                Kind = ConstraintType.ForeignKey, Name = $"FK_{current}", Columns = fields.ToArray(),
                ReferencedTable = target, ReferencedColumns = targets.ToArray()
            });
            fields.Clear();
            targets.Clear();
        }
    }

    private static string NormalizePredicate(string sql)
    {
        var text = sql.Trim();
        if (text.Length > 256)
            throw new NotSupportedException("The predicate exceeds the supported length.");
        if (!text.StartsWith('"'))
            return text;
        int end = text.IndexOf('"', 1);
        if (end <= 1 || end + 1 == text.Length || char.IsAsciiLetterOrDigit(text[end + 1]) || text[end + 1] == '_')
            throw new NotSupportedException("Invalid quoted column in a predicate.");
        string field = text[1..end];
        DatabaseType.SQLITE.Quote(field);
        return field + text[(end + 1)..];
    }

    private static DbCommand TableCommand(DbConnection connection, string table)
    {
        var command = connection.CreateCommand();
        var parameter = command.CreateParameter();
        parameter.ParameterName = "$table";
        parameter.Value = table;
        command.Parameters.Add(parameter);
        return command;
    }

    private static JsonElement? ParseDefault(string value, SqlDbType type)
    {
        if (string.Equals(value, "NULL", StringComparison.OrdinalIgnoreCase))
            return null;
        if (type == SqlDbType.NVarChar && value.Length >= 2 && value[0] == '\'' && value[^1] == '\'')
            return JsonSerializer.SerializeToElement(value[1..^1].Replace("''", "'", StringComparison.Ordinal));
        if (type == SqlDbType.BigInt && long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            return JsonSerializer.SerializeToElement(number);
        if (type == SqlDbType.Float && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var real)
            && double.IsFinite(real))
            return JsonSerializer.SerializeToElement(real);
        throw new NotSupportedException("Only scalar SQLite defaults can be imported.");
    }

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
    [GeneratedRegex(@"\A(?:N?VARCHAR|N?CHAR)\s*\([0-9]+\)\z", Options, 1000)]
    private static partial Regex SizedText();
    [GeneratedRegex("'(?:''|[^'])*'", Options, 1000)]
    private static partial Regex QuotedString();
    [GeneratedRegex(@"\b(?:COLLATE|CONFLICT|DEFERRABLE|DESC)\b", Options, 1000)]
    private static partial Regex UnsupportedOptions();
    [GeneratedRegex(@"\bAUTOINCREMENT\b", Options, 1000)]
    private static partial Regex AutoIncrement();
    [GeneratedRegex(@"\bCHECK\s*\(", Options, 1000)]
    private static partial Regex CheckToken();
    [GeneratedRegex(@"\bCHECK\s*\(([^()]*)\)", Options, 1000)]
    private static partial Regex CheckExpression();
}
