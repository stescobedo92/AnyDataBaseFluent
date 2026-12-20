using System.Globalization;
using System.Text;
using System.Text.Json;
using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Schemas;

internal static class FluentCode
{
    // The default JSON encoder emits escaped, quoted C#-compatible string literals.
    private static string Literal(string? value) => JsonSerializer.Serialize(value);
    private static string Fields(string[] columns) => "[" + string.Join(", ", columns.Select(Literal)) + "]";

    public static string Render(SchemaDocument document)
    {
        var code = new StringBuilder()
            .AppendLine("using System;")
            .AppendLine("using System.Data;")
            .AppendLine("using AnyDataBaseFluent;")
            .AppendLine("using AnyDataBaseFluent.EnumTypes;")
            .AppendLine()
            .Append($"var database = DatabaseFactory.Create(DatabaseType.{document.Provider})");
        if (document.Database is not null)
            code.Append($".WithName({Literal(document.Database)})");
        if (document.Schema is not null)
            code.Append($".UsingSchema({Literal(document.Schema)})");
        code.AppendLine(";");

        foreach (var table in document.Tables)
        {
            code.AppendLine().Append($"database.HasTable(t => t.WithName({Literal(table.Name)})");
            if (table.Schema is not null)
                code.Append($".UsingSchema({Literal(table.Schema)}, true)");
            foreach (var column in table.Columns)
            {
                code.AppendLine().Append($"    .HasColumn(c => c.WithName({Literal(column.Name)}).OfType(SqlDbType.{column.Type}");
                if (column.Size is int size)
                    code.Append(", ").Append(size.ToString(CultureInfo.InvariantCulture));
                code.Append(')');
                if (column.Identity)
                    code.Append(".IsAutoIncrementing()");
                if (column.Default is not null)
                    code.Append($".HasDefault({DefaultLiteral(column.DefaultValue())})");
                if (column.NotNull)
                    code.Append(".HasConstraint(k => k.OfType(ConstraintType.NotNull))");
                if (column.PrimaryKey)
                    code.Append(".HasConstraint(k => k.OfType(ConstraintType.PrimaryKey))");
                if (column.Unique)
                    code.Append(".HasConstraint(k => k.OfType(ConstraintType.Unique))");
                if (column.Check is not null)
                    code.Append($".HasConstraint(k => k.OfType(ConstraintType.Check).WithExpression({Literal(column.Check)}))");
                code.Append(')');
            }
            foreach (var key in table.Keys)
            {
                var method = key.Kind == ConstraintType.Unique ? "UniqueKey" : key.Kind.ToString();
                code.AppendLine().Append($"    .Has{method}({Literal(key.Name)}, {Fields(key.Columns)}");
                if (key.Kind == ConstraintType.ForeignKey)
                    code.Append($", {Literal(key.ReferencedTable)}, {Fields(key.ReferencedColumns!)}, {Literal(key.ReferencedSchema)}");
                code.Append(')');
            }
            foreach (var index in table.Indexes)
                code.AppendLine().Append($"    .HasIndex({Literal(index.Name)}, {Fields(index.Columns)}, {(index.Unique ? "true" : "false")}, {Literal(index.Filter)})");
            code.AppendLine(");");
        }
        return code.ToString();
    }

    private static string DefaultLiteral(object value) => value switch
    {
        short number => "(short)" + number.ToString(CultureInfo.InvariantCulture),
        long number => number.ToString(CultureInfo.InvariantCulture) + "L",
        double number => number.ToString("R", CultureInfo.InvariantCulture) + "D",
        DateOnly date => FormattableString.Invariant($"new DateOnly({date.Year}, {date.Month}, {date.Day})"),
        DateTime time => FormattableString.Invariant($"new DateTime({time.Year}, {time.Month}, {time.Day}, {time.Hour}, {time.Minute}, {time.Second})"),
        Guid id => $"new Guid(\"{id:D}\")",
        _ => JsonSerializer.Serialize(value)
    };
}
