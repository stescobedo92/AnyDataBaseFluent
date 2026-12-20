using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent;

/// <summary>Builds a table and applies its effective schema to references.</summary>
public abstract class TableBase(DatabaseType provider) : ITable
{
    private readonly List<ColumnBase> _columns = [];
    private string? _name;
    private string? _schema;
    private bool _isSchemaFinal;

    protected abstract ColumnBase CreateColumn();

    public ITable WithName(string name)
    {
        _name = provider.Quote(name);
        return this;
    }

    public ITable UsingSchema(string schema)
    {
        var quoted = provider.QuoteSchema(schema);
        if (!_isSchemaFinal)
            _schema = quoted;
        return this;
    }

    public ITable UsingSchema(string schema, bool isFinal)
    {
        _schema = provider.QuoteSchema(schema);
        _isSchemaFinal = isFinal;
        return this;
    }

    public ITable HasColumn(Action<IColumn> column)
    {
        ArgumentNullException.ThrowIfNull(column);
        var definition = CreateColumn();
        column(definition);
        _columns.Add(definition);
        return this;
    }

    private string? EffectiveSchema(string? parent) => _isSchemaFinal ? _schema : parent ?? _schema;

    internal string Validate(string? parent, HashSet<string> names, HashSet<string> constraints)
    {
        if (_name is null)
            throw provider.MissingTableName();
        if (_columns.Count == 0)
            throw new InvalidOperationException("A table requires at least one column.");

        names.EnsureCapacity(_columns.Count);
        int keys = 0, identities = 0;
        foreach (var column in _columns)
        {
            column.Validate(constraints);
            if (!names.Add(column.Name))
                throw new InvalidOperationException("Duplicate column name.");
            if (column.IsPrimaryKey && ++keys > 1)
                throw new InvalidOperationException("Only one primary key is supported per table.");
            if (column.IsIdentity && ++identities > 1)
                throw new InvalidOperationException("Only one identity is supported per table.");
        }

        var schema = EffectiveSchema(parent);
        return schema is null ? _name : string.Concat(schema, ".", _name);
    }

    public void Write(StreamWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Validate(null, new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase));
        WriteTo(writer, null);
    }

    internal void WriteTo(StreamWriter writer, string? parent)
    {
        var schema = EffectiveSchema(parent);
        writer.Write("CREATE TABLE ");
        writer.WriteQualifiedName(schema, _name!);
        writer.WriteLine(" (");
        for (int i = 0; i < _columns.Count; i++)
        {
            if (i > 0)
                writer.WriteLine(",");
            writer.Write("    ");
            _columns[i].WriteDefinition(writer);
        }

        // MySQL ignores inline REFERENCES. Emit actual table-level foreign keys.
        foreach (var column in _columns)
            column.WriteTableConstraints(writer, schema);
        writer.WriteLine();
        writer.WriteLine(provider == DatabaseType.MYSQL ? ") ENGINE=InnoDB;" : ");");
    }
}
