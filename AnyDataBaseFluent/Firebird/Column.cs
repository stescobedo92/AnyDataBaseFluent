// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Firebird;

public class Column() : ColumnBase(DatabaseType.FIREBIRD)
{
    protected override ConstraintBase CreateConstraint() => new Constraint();
}
