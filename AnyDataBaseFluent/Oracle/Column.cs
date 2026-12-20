// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Oracle;

public class Column() : ColumnBase(DatabaseType.ORACLE)
{
    protected override ConstraintBase CreateConstraint() => new Constraint();
}
