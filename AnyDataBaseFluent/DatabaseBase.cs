using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent;

/// <summary>Builds and validates a script for a single provider.</summary>
public abstract class DatabaseBase(DatabaseType provider) : IDatabase
{
    private readonly List<TableBase> _tables = [];
    private string? _useDatabase;
    private string? _schema = provider == DatabaseType.SQLSERVER ? "[dbo]" : null;

    protected abstract TableBase CreateTable();

    public IDatabase WithName(string name)
    {
        _useDatabase = provider.UseDatabase(name);
        return this;
    }

    public IDatabase UsingSchema(string schema)
    {
        _schema = provider.QuoteSchema(schema);
        return this;
    }

    public IDatabase HasTable(Action<ITable> table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var definition = CreateTable();
        table(definition);
        _tables.Add(definition);
        return this;
    }

    public void Write(StreamWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);

        // Validate the entire graph before streaming. No script-sized buffer is required.
        var names = new HashSet<string>(_tables.Count, StringComparer.OrdinalIgnoreCase);
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var constraints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in _tables)
        {
            columns.Clear();
            constraints.Clear();
            if (!names.Add(table.Validate(_schema, columns, constraints)))
                throw new InvalidOperationException("Duplicate table in the same schema.");
        }

        if (_useDatabase is not null)
            writer.WriteLine(_useDatabase);

        foreach (var table in _tables)
            table.WriteTo(writer, _schema);
    }
}
