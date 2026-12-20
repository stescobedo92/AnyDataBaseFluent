using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent;

/// <summary>Builds a table and applies its effective schema to references.</summary>
public abstract class TableBase(DatabaseType provider) : ITable
{
    private readonly List<ColumnBase> _columns = [];
    private readonly List<TableKey> _keys = [];
    private readonly List<TableIndex> _indexes = [];
    private string? _name;
    private string? _schema;
    private bool _isSchemaFinal;
    internal DatabaseType Provider => provider;
    internal IReadOnlyList<ColumnBase> Columns => _columns;
    internal IReadOnlyList<TableIndex> Indexes => _indexes;
    internal bool HasReferences => _columns.Exists(c => c.HasReference) || _keys.Exists(k => k.Reference is not null);
    internal string QualifiedName(string? parent) => SqlDialect.Qualified(EffectiveSchema(parent), _name!);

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

    internal string? EffectiveSchema(string? parent) => _isSchemaFinal ? _schema : parent ?? _schema;

    internal ITable AddKey(ConstraintType type, string name, string[] columns, TableReference? reference = null)
    {
        var fields = provider.QuoteColumns(columns);
        if (reference is not null && fields.Length != reference.Columns.Length)
            throw new ArgumentException("Both sides of a foreign key must have the same number of columns.");
        _keys.Add(new TableKey(type, provider.Quote(name), fields, reference));
        return this;
    }

    internal ITable AddIndex(string name, string[] columns, bool unique, string? filter)
    {
        _indexes.Add(new TableIndex(provider, name, columns, unique, filter));
        return this;
    }

    internal IEnumerable<TableReference> References(string? parent)
    {
        foreach (var column in _columns)
            if (column.Reference(EffectiveSchema(parent)) is { } reference)
                yield return reference;
        foreach (var key in _keys)
            if (key.Reference is not null)
                yield return key.Reference;
    }

    internal bool HasCandidateKey(string[] names) =>
        (names.Length == 1 && _columns.Exists(c => c.Name == names[0] && c.IsUnique)) ||
        _keys.Exists(k => k.Reference is null && k.Columns.AsSpan().SequenceEqual(names)) ||
        _indexes.Exists(i => i.Unique && i.Filter is null && i.Columns.AsSpan().SequenceEqual(names));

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
            column.Validate(constraints, provider == DatabaseType.MYSQL && column.IsIdentity &&
                StartsPrimaryKey(column.Name));
            if (!names.Add(column.Name))
                throw new InvalidOperationException("Duplicate column name.");
            if (column.IsPrimaryKey && ++keys > 1)
                throw new InvalidOperationException("Only one primary key is supported per table.");
            if (column.IsIdentity && ++identities > 1)
                throw new InvalidOperationException("Only one identity is supported per table.");
        }

        foreach (var key in _keys)
        {
            if (!constraints.Add(key.Name))
                throw new InvalidOperationException("Duplicate constraint name.");
            if (key.Type == ConstraintType.PrimaryKey && ++keys > 1)
                throw new InvalidOperationException("Only one primary key is supported per table.");
            ValidateColumns(key.Columns);
        }
        foreach (var index in _indexes)
        {
            if (!constraints.Add(index.Name))
                throw new InvalidOperationException("Duplicate index or constraint name.");
            ValidateColumns(index.Columns);
            if (index.FilterColumn is { } filter)
            {
                var column = _columns.Find(c => c.Name == filter);
                if (column is null || (index.NumericFilter && !column.IsNumeric))
                    throw new InvalidOperationException("Unknown or incompatible index filter column.");
            }
        }

        return QualifiedName(parent);

        bool StartsPrimaryKey(string column) =>
            _keys.Exists(k => k.Type == ConstraintType.PrimaryKey && k.Columns[0] == column);

        void ValidateColumns(string[] fields)
        {
            foreach (var field in fields)
                if (!names.TryGetValue(field, out var actual) || actual != field)
                    throw new InvalidOperationException("A key or index references an unknown column.");
        }
    }

    public void Write(StreamWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Validate(null, new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase));
        WriteTo(writer, null);
    }

    internal void WriteTo(TextWriter writer, string? parent, bool includeIndexes = true)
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
        WriteKeys(writer, schema);
        writer.WriteLine();
        writer.WriteLine(provider == DatabaseType.MYSQL ? ") ENGINE=InnoDB;" : ");");
        if (includeIndexes)
            foreach (var index in _indexes)
                writer.WriteLine(index.Create(provider, schema, QualifiedName(parent)));
    }

    internal void WriteKeys(TextWriter writer, string? schema)
    {
        foreach (var column in _columns)
            column.WriteTableConstraints(writer, schema);
        foreach (var key in _keys)
        {
            writer.WriteLine(",");
            writer.Write("    ");
            writer.Write(key.Definition(schema));
        }
    }
}
