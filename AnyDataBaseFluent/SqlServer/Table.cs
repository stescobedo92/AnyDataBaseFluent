// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.SqlServer;

public class Table() : TableBase(DatabaseType.SQLSERVER)
{
    protected override ColumnBase CreateColumn() => new Column();
}
