using System.Data;
using System.Linq.Expressions;
using System.Reflection;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent;

/// <summary>Maps direct property selectors without invoking property getters or compiling expressions.</summary>
public sealed class TypedTable<T>
{
    internal TypedTable(ITable table) => Table = table;

    public ITable Table { get; }

    public TypedTable<T> HasColumn<TValue>(Expression<Func<T, TValue>> property,
        Action<IColumn>? configure = null, int? size = null)
    {
        var member = Property(property);
        var type = Nullable.GetUnderlyingType(member.PropertyType) ?? member.PropertyType;
        SqlDbType sqlType = Type.GetTypeCode(type) switch
        {
            TypeCode.Int16 => SqlDbType.SmallInt,
            TypeCode.Int32 => SqlDbType.Int,
            TypeCode.Int64 => SqlDbType.BigInt,
            TypeCode.Boolean => SqlDbType.Bit,
            TypeCode.Single or TypeCode.Double => SqlDbType.Float,
            TypeCode.DateTime => SqlDbType.DateTime2,
            TypeCode.String => SqlDbType.NVarChar,
            _ when type == typeof(DateOnly) => SqlDbType.Date,
            _ when type == typeof(Guid) => SqlDbType.UniqueIdentifier,
            _ => throw new NotSupportedException("This property type has no automatic mapping.")
        };

        Table.HasColumn(column =>
        {
            column.WithName(member.Name);
            if (sqlType == SqlDbType.NVarChar)
                column.OfType(sqlType, size ?? ColumnSize.Max);
            else if (size.HasValue)
                throw new ArgumentException("Length requires a string property.", nameof(size));
            else
                column.OfType(sqlType);
            configure?.Invoke(column);
        });
        return this;
    }

    public TypedTable<T> HasPrimaryKey(string name, params Expression<Func<T, object?>>[] properties)
    {
        Table.HasPrimaryKey(name, Names(properties));
        return this;
    }

    public TypedTable<T> HasUniqueKey(string name, params Expression<Func<T, object?>>[] properties)
    {
        Table.HasUniqueKey(name, Names(properties));
        return this;
    }

    public TypedTable<T> HasIndex(string name, Expression<Func<T, object?>>[] properties,
        bool unique = false, string? filter = null)
    {
        Table.HasIndex(name, Names(properties), unique, filter);
        return this;
    }

    public TypedTable<T> HasForeignKey<TParent>(string name, Expression<Func<T, object?>>[] properties,
        Expression<Func<TParent, object?>>[] parentProperties, string? parentTable = null, string? schema = null)
    {
        Table.HasForeignKey(name, Names(properties), parentTable ?? typeof(TParent).Name,
            TypedTable<TParent>.Names(parentProperties), schema);
        return this;
    }

    private static string[] Names(Expression<Func<T, object?>>[] properties) =>
        Array.ConvertAll(properties, p => Property(p).Name);

    private static PropertyInfo Property(LambdaExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var body = expression.Body;
        if (body is UnaryExpression { NodeType: ExpressionType.Convert, Type: var target, Method: null } conversion
            && target == typeof(object))
            body = conversion.Operand;
        if (body is not MemberExpression { Member: PropertyInfo member } access ||
            access.Expression != expression.Parameters[0])
            throw new ArgumentException("Select a direct instance property.", nameof(expression));
        return member;
    }
}
