using System.Text;
using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent.Migrations;

/// <summary>Capture increasing versions and generate reviewable forward or rollback scripts. Never executes SQL.</summary>
public sealed class MigrationSeries
{
    private readonly SortedList<long, SchemaSnapshot> _versions = [];

    public MigrationSeries Add(long version, IDatabase schema)
    {
        if (version < 0 || (_versions.Count != 0 && version <= _versions.Keys[^1]))
            throw new ArgumentOutOfRangeException(nameof(version), "Versions must be nonnegative and strictly increasing.");
        var snapshot = SchemaSnapshot.Capture(schema);
        if (_versions.Count != 0)
            _versions.Values[0].EnsureCompatible(snapshot);
        _versions.Add(version, snapshot);
        return this;
    }

    public string Script(long from, long to, bool allowDataLoss = false)
    {
        int start = _versions.IndexOfKey(from), end = _versions.IndexOfKey(to);
        if (start < 0 || end < 0)
            throw new ArgumentException("Both versions must be registered.");
        if (start == end)
            return string.Empty;

        var output = new StringBuilder();
        int step = Math.Sign(end - start);
        for (int i = start; i != end; i += step)
        {
            var before = _versions.Values[i];
            var after = _versions.Values[i + step];
            var changes = SchemaDiff.Compare(before, after);
            if (changes.Count == 0)
                continue;
            if (output.Length == 0 && before.Header is not null)
                output.AppendLine(before.Header);
            if (before.Provider != DatabaseType.ACCESS)
                output.AppendLine(FormattableString.Invariant($"-- Migration {_versions.Keys[i]} -> {_versions.Keys[i + step]}"));
            AppendChanges(output, before, after, changes, allowDataLoss);
        }
        return output.ToString();
    }

    private static void AppendChanges(StringBuilder sql, SchemaSnapshot before, SchemaSnapshot after,
        List<SchemaChange> changes, bool allowDataLoss)
    {
        var provider = before.Provider;
        var old = before.Tables.ToDictionary(t => t.Name, StringComparer.Ordinal);
        var next = after.Tables.ToDictionary(t => t.Name, StringComparer.Ordinal);
        var dropped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var change in changes)
        {
            if (!allowDataLoss && (change.Kind is ChangeKind.DropColumn or ChangeKind.DropTable))
                throw new InvalidOperationException("Dropping tables or columns requires explicit allowDataLoss.");
            if (change.Kind is ChangeKind.ChangeKeys or ChangeKind.ChangeColumn)
                throw new NotSupportedException($"Review the changed definition of {change.Table} manually. Automatic rebuilding is disabled.");
            if (change.Kind == ChangeKind.DropTable)
                dropped.Add(change.Table);
        }
        if (after.Tables.Any(t => t.References.Any(dropped.Contains)))
            throw new InvalidOperationException("Cannot drop a table referenced by the target schema.");

        foreach (var change in changes)
            if (change.Kind is ChangeKind.DropIndex or ChangeKind.ChangeIndex)
                sql.AppendLine(old[change.Table].Indexes[change.Member!].Drop);

        foreach (var change in changes)
        {
            switch (change.Kind)
            {
                case ChangeKind.DropTable:
                    sql.AppendLine($"DROP TABLE {change.Table};");
                    break;
                case ChangeKind.DropColumn:
                    var prior = old[change.Table].Columns[change.Member!];
                    if (!prior.CanAlter || (provider == DatabaseType.SQLSERVER && prior.HasDefault))
                        throw new NotSupportedException("Remove dependent constraints manually before dropping this column.");
                    string drop = provider == DatabaseType.FIREBIRD ? "DROP" : "DROP COLUMN";
                    sql.AppendLine($"ALTER TABLE {change.Table} {drop} {change.Member};");
                    break;
                case ChangeKind.AddColumn:
                    var column = next[change.Table].Columns[change.Member!];
                    if (!column.CanAlter || (column.Required && !column.HasDefault))
                        throw new NotSupportedException("New columns must be nullable or have a default and cannot introduce keys or checks.");
                    string add = provider is DatabaseType.SQLSERVER or DatabaseType.ORACLE or DatabaseType.FIREBIRD
                        ? "ADD" : "ADD COLUMN";
                    sql.AppendLine($"ALTER TABLE {change.Table} {add} {column.Sql};");
                    break;
                case ChangeKind.AddIndex:
                case ChangeKind.ChangeIndex:
                    if (old.ContainsKey(change.Table))
                        sql.AppendLine(change.After);
                    break;
            }
        }

        // Create referenced keys (including unique indexes) before their dependent tables.
        foreach (var change in changes)
        {
            if (change.Kind != ChangeKind.AddTable)
                continue;
            sql.Append(change.After!.ReplaceLineEndings());
            foreach (var index in next[change.Table].Indexes.Values)
                sql.AppendLine(index.Create);
        }
    }
}
