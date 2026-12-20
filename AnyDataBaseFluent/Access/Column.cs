// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Access;

public class Column() : ColumnBase(DatabaseType.ACCESS)
{
    protected override ConstraintBase CreateConstraint() => new Constraint();
}
