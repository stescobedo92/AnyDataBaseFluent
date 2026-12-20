// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.PostgreSql;

public class Table() : TableBase(DatabaseType.POSTGRESQL)
{
    protected override ColumnBase CreateColumn() => new Column();
}
