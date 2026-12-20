// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Access;

public class Table() : TableBase(DatabaseType.ACCESS)
{
    protected override ColumnBase CreateColumn() => new Column();
}
