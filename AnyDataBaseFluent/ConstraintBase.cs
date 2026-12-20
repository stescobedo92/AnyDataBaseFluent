using System.Globalization;
using System.Text.RegularExpressions;
using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent;

/// <summary>Builds a constraint without accepting arbitrary SQL expressions.</summary>
public abstract partial class ConstraintBase(DatabaseType provider) : IConstraint
{
    private string? _schema;
    private string? _table;
    private string? _column;
    private string? _checkColumn;
    private string? _check;

    internal string? Name { get; private set; }
    internal ConstraintType Type { get; private set; }
    internal bool IsTableConstraint => Type == ConstraintType.ForeignKey ||
        (provider == DatabaseType.MYSQL && Type is ConstraintType.PrimaryKey or ConstraintType.Unique);

    public IConstraint WithName(string name)
    {
        Name = provider.Quote(name);
        return this;
    }

    public IConstraint UsingSchema(string schema)
    {
        _schema = provider.QuoteSchema(schema);
        return this;
    }

    public IConstraint OfType(ConstraintType type)
    {
        if (!Enum.IsDefined(type))
            throw new ArgumentOutOfRangeException(nameof(type));
        if (type == ConstraintType.Check && provider == DatabaseType.ACCESS)
            throw new NotSupportedException("Access CHECK constraints are not supported.");
        Type = type;
        return this;
    }

    public IConstraint HasReferenceTo(string tableName, string columnName)
    {
        var table = provider.Quote(tableName);
        var column = provider.Quote(columnName);
        _table = table;
        _column = column;
        return this;
    }

    // Parse one comparison. Never forward a caller's expression verbatim.
    [GeneratedRegex(@"\A *([A-Za-z_][A-Za-z0-9_]{0,127}) *(<=|>=|<>|=|<|>) *(-?[0-9]{1,19}) *\z",
        RegexOptions.CultureInvariant, 100)]
    private static partial Regex Comparison();

    public IConstraint WithExpression(string expression)
    {
        (_checkColumn, _check) = ParseComparison(provider, expression);
        return this;
    }

    internal static (string Column, string Sql) ParseComparison(DatabaseType dialect, string expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var match = expression.Length <= 256 ? Comparison().Match(expression) : Match.Empty;
        if (!match.Success || !long.TryParse(match.Groups[3].ValueSpan, NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out long number))
            throw new ArgumentException("Expected one column compared to a signed integer.", nameof(expression));

        var column = dialect.Quote(match.Groups[1].Value);
        return (column, string.Create(CultureInfo.InvariantCulture, $"{column} {match.Groups[2].Value} {number}"));
    }

    internal TableReference? Reference(string? schema) =>
        _table is null ? null : new(_table, [_column!], _schema ?? schema);

    internal void Validate(string? owner)
    {
        if (Type == default)
            throw new InvalidOperationException("A constraint type is required.");
        if ((Type == ConstraintType.ForeignKey) != (_table is not null))
            throw new InvalidOperationException("Only a foreign key must specify a reference.");
        if ((Type == ConstraintType.Check) != (_check is not null))
            throw new InvalidOperationException("Only a CHECK constraint must specify a comparison.");
        if (_checkColumn is not null && owner is not null && _checkColumn != owner)
            throw new InvalidOperationException("CHECK must compare the column that owns it.");
        if (Type == ConstraintType.NotNull && Name is not null)
            throw new NotSupportedException("Use an unnamed NOT NULL constraint.");
    }

    public void Write(StreamWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Validate(null);
        if (IsTableConstraint && provider == DatabaseType.MYSQL)
            throw new InvalidOperationException("Write this MySQL constraint as part of a table.");
        WriteTo(writer, null, null);
    }

    internal void WriteTo(TextWriter writer, string? schema, string? owner)
    {
        if (Name is not null)
        {
            writer.Write("CONSTRAINT ");
            writer.Write(Name);
            writer.Write(' ');
        }

        switch (Type)
        {
            case ConstraintType.NotNull:
                writer.Write("NOT NULL");
                break;
            case ConstraintType.PrimaryKey:
            case ConstraintType.Unique:
                writer.Write(Type == ConstraintType.PrimaryKey ? "PRIMARY KEY" : "UNIQUE");
                if (owner is not null)
                    writer.Write($" ({owner})");
                break;
            case ConstraintType.Check:
                writer.Write("CHECK (");
                writer.Write(_check);
                writer.Write(')');
                break;
            case ConstraintType.ForeignKey:
                if (owner is not null)
                    writer.Write($"FOREIGN KEY ({owner}) ");
                writer.Write("REFERENCES ");
                writer.WriteQualifiedName(_schema ?? schema, _table!);
                writer.Write(" (");
                writer.Write(_column);
                writer.Write(')');
                break;
            default:
                throw new InvalidOperationException("A constraint type is required.");
        }
    }
}
