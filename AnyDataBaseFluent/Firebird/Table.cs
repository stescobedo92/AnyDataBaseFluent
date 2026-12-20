// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Firebird;

public class Table() : TableBase(DatabaseType.FIREBIRD)
{
    protected override ColumnBase CreateColumn() => new Column();
}
