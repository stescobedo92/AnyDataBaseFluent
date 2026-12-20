using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent;

/// <summary>Builds and validates a script for a single provider.</summary>
public abstract class DatabaseBase(DatabaseType provider) : IDatabase
{
    private readonly List<TableBase> _tables = [];
    private string? _useDatabase;
    private string? _schema = provider == DatabaseType.SQLSERVER ? "[dbo]" : null;
    internal string? Schema => _schema;
    internal string? Header => _useDatabase;
    internal DatabaseType Provider => provider;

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

        var ordered = Prepare();
        if (_useDatabase is not null)
            writer.WriteLine(_useDatabase);
        foreach (var table in ordered)
            table.WriteTo(writer, _schema);
    }

    internal IReadOnlyList<TableBase> Prepare(CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var names = new Dictionary<string, int>(_tables.Count, StringComparer.OrdinalIgnoreCase);
        var indexes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var constraints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _tables.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var table = _tables[i];
            columns.Clear();
            constraints.Clear();
            var qualified = table.Validate(_schema, columns, constraints);
            if (!names.TryAdd(qualified, i))
                throw new InvalidOperationException("Duplicate table in the same schema.");
            foreach (var index in table.Indexes)
                if (!indexes.Add(index.Scope(provider, table.EffectiveSchema(_schema), qualified)))
                    throw new InvalidOperationException("Duplicate index name in this scope.");
        }
        return DependencyOrder.Sort(_tables, names, _schema, token);
    }

    internal async Task WriteScriptAsync(TextWriter writer, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(writer);
        var ordered = Prepare(token);
        if (_useDatabase is not null)
            await writer.WriteLineAsync(_useDatabase.AsMemory(), token).ConfigureAwait(false);

        using var chunk = new StringWriter(System.Globalization.CultureInfo.InvariantCulture) { NewLine = writer.NewLine };
        var buffer = chunk.GetStringBuilder();
        foreach (var table in ordered)
        {
            token.ThrowIfCancellationRequested();
            table.WriteTo(chunk, _schema);
            foreach (var part in buffer.GetChunks())
                await writer.WriteAsync(part, token).ConfigureAwait(false);
            buffer.Clear();
        }
    }
}
