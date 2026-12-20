using System.Globalization;
using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent.Migrations;

// A version must remain stable even if the caller retains and edits a builder.
internal sealed record SchemaSnapshot(DatabaseType Provider, string? Header, TableSnapshot[] Tables)
{
    public static SchemaSnapshot Capture(IDatabase database)
    {
        var db = SchemaExtensions.BuiltIn<DatabaseBase>(database);
        var ordered = db.Prepare();
        var snapshots = new TableSnapshot[ordered.Count];
        using var buffer = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        for (int i = 0; i < ordered.Count; i++)
        {
            var table = ordered[i];
            var name = table.QualifiedName(db.Schema);
            var schema = table.EffectiveSchema(db.Schema);
            var columns = new Dictionary<string, ColumnSnapshot>(table.Columns.Count, StringComparer.Ordinal);
            foreach (var column in table.Columns)
            {
                column.WriteDefinition(buffer);
                columns.Add(column.Name, new ColumnSnapshot(Take(), column.CanAlter, column.Required, column.HasDefault));
            }

            var indexes = table.Indexes.ToDictionary(index => index.Name, index =>
                new IndexSnapshot(index.Create(db.Provider, schema, name), index.Drop(db.Provider, schema, name)),
                StringComparer.Ordinal);
            table.WriteKeys(buffer, schema);
            var keys = Take();
            table.WriteTo(buffer, db.Schema, includeIndexes: false);
            snapshots[i] = new TableSnapshot(name, Take(), keys, columns, indexes,
                table.References(db.Schema).Select(reference => reference.Target(schema)).ToArray());
        }
        return new SchemaSnapshot(db.Provider, db.Header, snapshots);

        string Take()
        {
            string text = buffer.ToString();
            buffer.GetStringBuilder().Clear();
            return text;
        }
    }

    public void EnsureCompatible(SchemaSnapshot other)
    {
        if (Provider != other.Provider || Header != other.Header)
            throw new ArgumentException("Migrations must target the same provider and database.");
    }
}

internal sealed record TableSnapshot(string Name, string Create, string Keys,
    Dictionary<string, ColumnSnapshot> Columns, Dictionary<string, IndexSnapshot> Indexes, string[] References);

internal sealed record ColumnSnapshot(string Sql, bool CanAlter, bool Required, bool HasDefault);
internal sealed record IndexSnapshot(string Create, string Drop);
