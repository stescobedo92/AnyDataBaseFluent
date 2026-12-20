using System.Data;
using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent;

/// <summary>Builds a column and its inline and table-level constraints.</summary>
public abstract class ColumnBase(DatabaseType provider) : IColumn
{
    private readonly List<ConstraintBase> _constraints = [];
    private string? _schema;
    private string? _sqlType;
    private SqlDbType _type;
    private int? _size;
    private string? _default;

    internal string Name { get; private set; } = string.Empty;
    internal bool IsIdentity { get; private set; }
    internal bool IsPrimaryKey => _constraints.Exists(c => c.Type == ConstraintType.PrimaryKey);
    internal bool IsUnique => IsPrimaryKey || _constraints.Exists(c => c.Type == ConstraintType.Unique);
    internal bool IsNumeric => _type is SqlDbType.SmallInt or SqlDbType.Int or SqlDbType.BigInt or SqlDbType.Float;
    internal bool Required => _constraints.Exists(c => c.Type == ConstraintType.NotNull);
    internal bool HasDefault => _default is not null;
    internal bool HasReference => _constraints.Exists(c => c.Type == ConstraintType.ForeignKey);
    internal bool CanAlter => !IsIdentity && _constraints.TrueForAll(c => c.Type == ConstraintType.NotNull);
    internal TableReference? Reference(string? schema) =>
        _constraints.Find(c => c.Type == ConstraintType.ForeignKey)?.Reference(_schema ?? schema);

    protected abstract ConstraintBase CreateConstraint();

    public IColumn WithName(string name)
    {
        Name = provider.Quote(name);
        return this;
    }

    public IColumn UsingSchema(string schema)
    {
        _schema = provider.QuoteSchema(schema);
        return this;
    }

    public IColumn OfType(SqlDbType type) => SetType(type, null);
    public IColumn OfType(SqlDbType type, int size) => SetType(type, size);

    private IColumn SetType(SqlDbType type, int? size)
    {
        if (_default is not null)
            throw new InvalidOperationException("Set the column type before the default value.");
        _sqlType = SqlTypes.Resolve(provider, type, size);
        _type = type;
        _size = size;
        return this;
    }

    internal void SetDefault(object value)
    {
        if (_sqlType is null)
            throw new InvalidOperationException("Call OfType before HasDefault.");
        _default = SqlDefault.Format(provider, _type, _size, value);
    }

    public IColumn IsAutoIncrementing()
    {
        IsIdentity = true;
        return this;
    }

    public IColumn HasConstraint(Action<IConstraint> constraint)
    {
        ArgumentNullException.ThrowIfNull(constraint);
        var definition = CreateConstraint();
        constraint(definition);
        _constraints.Add(definition);
        return this;
    }

    internal void Validate(HashSet<string> names, bool indexedIdentity = false)
    {
        if (Name.Length == 0 || _sqlType is null)
            throw new InvalidOperationException("A column requires a name and a type.");

        int seen = 0;
        foreach (var constraint in _constraints)
        {
            constraint.Validate(Name);
            if (constraint.Type == ConstraintType.Check && !IsNumeric)
                throw new NotSupportedException("Integer comparisons require a numeric column.");
            if (constraint.Name is not null && !names.Add(constraint.Name))
                throw new InvalidOperationException("Duplicate constraint name.");
            int flag = 1 << (int)constraint.Type;
            if ((seen & flag) != 0 && constraint.Type != ConstraintType.Check)
                throw new InvalidOperationException("Duplicate constraint on a column.");
            seen |= flag;
        }

        if (!IsIdentity)
            return;
        if (HasDefault)
            throw new InvalidOperationException("An identity column cannot have a default.");
        if (_type is not (SqlDbType.Int or SqlDbType.BigInt) ||
            (provider == DatabaseType.ACCESS && _type != SqlDbType.Int))
            throw new NotSupportedException("Identity requires Int or BigInt (Int for Access).");
        if (!IsPrimaryKey && (provider == DatabaseType.SQLITE || (provider == DatabaseType.MYSQL && !indexedIdentity)))
            throw new InvalidOperationException("Identity requires a primary key for this provider.");
    }

    public void Write(StreamWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Validate(new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        if (provider == DatabaseType.MYSQL && _constraints.Exists(c => c.IsTableConstraint))
            throw new InvalidOperationException("Write MySQL keys as part of a table.");
        WriteDefinition(writer);
        foreach (var constraint in _constraints)
        {
            if (!constraint.IsTableConstraint)
                continue;
            writer.Write(' ');
            constraint.WriteTo(writer, _schema, null);
        }
    }

    internal void WriteDefinition(TextWriter writer)
    {
        writer.Write(Name);
        writer.Write(' ');
        if (IsIdentity && provider == DatabaseType.ACCESS)
            writer.Write("COUNTER");
        else
            writer.Write(_sqlType);

        if (IsIdentity)
        {
            writer.Write(provider switch
            {
                DatabaseType.SQLSERVER => " IDENTITY(1,1)",
                DatabaseType.MYSQL => " AUTO_INCREMENT",
                DatabaseType.ACCESS or DatabaseType.SQLITE => string.Empty,
                _ => " GENERATED BY DEFAULT AS IDENTITY"
            });
        }

        if (_default is not null)
            writer.Write($" DEFAULT {_default}");

        // NOT NULL precedes any named constraint, regardless of builder call order.
        if (Required)
            writer.Write(" NOT NULL");

        foreach (var constraint in _constraints)
        {
            if (constraint.IsTableConstraint || constraint.Type == ConstraintType.NotNull)
                continue;
            writer.Write(' ');
            constraint.WriteTo(writer, null, null);
            if (IsIdentity && provider == DatabaseType.SQLITE && constraint.Type == ConstraintType.PrimaryKey)
                writer.Write(" AUTOINCREMENT");
        }
    }

    internal void WriteTableConstraints(TextWriter writer, string? schema)
    {
        foreach (var constraint in _constraints)
        {
            if (!constraint.IsTableConstraint)
                continue;
            writer.WriteLine(",");
            writer.Write("    ");
            constraint.WriteTo(writer, _schema ?? schema, Name);
        }
    }
}
