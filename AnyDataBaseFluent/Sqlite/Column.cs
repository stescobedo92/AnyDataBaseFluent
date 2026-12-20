// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Sqlite;

public class Column() : ColumnBase(DatabaseType.SQLITE)
{
    protected override ConstraintBase CreateConstraint() => new Constraint();
}
