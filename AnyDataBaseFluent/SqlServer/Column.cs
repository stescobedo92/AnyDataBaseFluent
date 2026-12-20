// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.SqlServer;

public class Column() : ColumnBase(DatabaseType.SQLSERVER)
{
    protected override ConstraintBase CreateConstraint() => new Constraint();
}
