// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.MySql;

public class Column() : ColumnBase(DatabaseType.MYSQL)
{
    protected override ConstraintBase CreateConstraint() => new Constraint();
}
