// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.MySql;

public class Table() : TableBase(DatabaseType.MYSQL)
{
    protected override ColumnBase CreateColumn() => new Column();
}
