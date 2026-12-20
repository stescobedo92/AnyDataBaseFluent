using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent.Migrations;

public enum ChangeKind
{
    AddTable, DropTable, AddColumn, DropColumn, ChangeColumn, ChangeKeys,
    AddIndex, DropIndex, ChangeIndex
}

/// <summary>Names use the target dialect's delimiters. Before and After contain the affected SQL definitions.</summary>
public sealed record SchemaChange(ChangeKind Kind, string Table, string? Member, string? Before, string? After);

public static class SchemaDiff
{
    public static IReadOnlyList<SchemaChange> Compare(IDatabase before, IDatabase after) =>
        Compare(SchemaSnapshot.Capture(before), SchemaSnapshot.Capture(after));

    internal static List<SchemaChange> Compare(SchemaSnapshot before, SchemaSnapshot after)
    {
        before.EnsureCompatible(after);
        var old = before.Tables.ToDictionary(t => t.Name, StringComparer.Ordinal);
        var next = after.Tables.ToDictionary(t => t.Name, StringComparer.Ordinal);
        var changes = new List<SchemaChange>();

        foreach (var table in before.Tables.Reverse())
            if (!next.ContainsKey(table.Name))
                changes.Add(new(ChangeKind.DropTable, table.Name, null, table.Create, null));

        foreach (var table in after.Tables)
        {
            if (!old.TryGetValue(table.Name, out var previous))
            {
                changes.Add(new(ChangeKind.AddTable, table.Name, null, null, table.Create));
                foreach (var (name, index) in table.Indexes)
                    changes.Add(new(ChangeKind.AddIndex, table.Name, name, null, index.Create));
                continue;
            }

            foreach (var (name, column) in previous.Columns)
                if (!table.Columns.ContainsKey(name))
                    changes.Add(new(ChangeKind.DropColumn, table.Name, name, column.Sql, null));
            foreach (var (name, column) in table.Columns)
            {
                if (!previous.Columns.TryGetValue(name, out var prior))
                    changes.Add(new(ChangeKind.AddColumn, table.Name, name, null, column.Sql));
                else if (prior.Sql != column.Sql)
                    changes.Add(new(ChangeKind.ChangeColumn, table.Name, name, prior.Sql, column.Sql));
            }
            if (previous.Keys != table.Keys)
                changes.Add(new(ChangeKind.ChangeKeys, table.Name, null, previous.Keys, table.Keys));

            foreach (var (name, index) in previous.Indexes)
                if (!table.Indexes.ContainsKey(name))
                    changes.Add(new(ChangeKind.DropIndex, table.Name, name, index.Create, null));
            foreach (var (name, index) in table.Indexes)
            {
                if (!previous.Indexes.TryGetValue(name, out var prior))
                    changes.Add(new(ChangeKind.AddIndex, table.Name, name, null, index.Create));
                else if (index != prior)
                    changes.Add(new(ChangeKind.ChangeIndex, table.Name, name, prior.Create, index.Create));
            }
        }
        return changes;
    }
}
