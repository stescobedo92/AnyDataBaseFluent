using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent;

/// <summary>Additional operations on the built-in fluent builders.</summary>
public static class SchemaExtensions
{
    internal static T BuiltIn<T>(object builder) where T : class
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder as T ?? throw new NotSupportedException("Use a builder from DatabaseFactory.");
    }

    /// <summary>Set a typed literal after OfType. SQL expressions are never evaluated.</summary>
    public static IColumn HasDefault<T>(this IColumn column, T value) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(value);
        BuiltIn<ColumnBase>(column).SetDefault(value);
        return column;
    }

    public static ITable HasPrimaryKey(this ITable table, string name, params string[] columns) =>
        BuiltIn<TableBase>(table).AddKey(ConstraintType.PrimaryKey, name, columns);

    public static ITable HasUniqueKey(this ITable table, string name, params string[] columns) =>
        BuiltIn<TableBase>(table).AddKey(ConstraintType.Unique, name, columns);

    public static ITable HasForeignKey(this ITable table, string name, string[] columns,
        string referencedTable, string[] referencedColumns, string? referencedSchema = null)
    {
        var builder = BuiltIn<TableBase>(table);
        var provider = builder.Provider;
        var reference = new TableReference(provider.Quote(referencedTable),
            provider.QuoteColumns(referencedColumns),
            referencedSchema is null ? null : provider.QuoteSchema(referencedSchema));
        return builder.AddKey(ConstraintType.ForeignKey, name, columns, reference);
    }

    /// <summary>Use a numeric comparison or a null test for a filtered index.</summary>
    public static ITable HasIndex(this ITable table, string name, string[] columns,
        bool unique = false, string? filter = null) =>
        BuiltIn<TableBase>(table).AddIndex(name, columns, unique, filter);

    public static IDatabase HasTable<T>(this IDatabase database, Action<TypedTable<T>> configure) =>
        database.HasTable(typeof(T).Name, configure);

    public static IDatabase HasTable<T>(this IDatabase database, string name, Action<TypedTable<T>> configure)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(configure);
        return database.HasTable(t => configure(new TypedTable<T>(t.WithName(name))));
    }

    /// <summary>Check all definitions and dependencies without emitting SQL.</summary>
    public static void Validate(this IDatabase database) => BuiltIn<DatabaseBase>(database).Prepare();

    /// <summary>Validate first, then write asynchronously with at most one table buffered.</summary>
    public static Task WriteAsync(this IDatabase database, TextWriter writer, CancellationToken cancellationToken = default) =>
        BuiltIn<DatabaseBase>(database).WriteScriptAsync(writer, cancellationToken);
}
