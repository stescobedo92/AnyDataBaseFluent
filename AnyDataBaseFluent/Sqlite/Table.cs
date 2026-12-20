// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Sqlite;

public class Table() : TableBase(DatabaseType.SQLITE)
{
    protected override ColumnBase CreateColumn() => new Column();
}
