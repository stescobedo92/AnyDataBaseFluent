// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Oracle;

public class Table() : TableBase(DatabaseType.ORACLE)
{
    protected override ColumnBase CreateColumn() => new Column();
}
