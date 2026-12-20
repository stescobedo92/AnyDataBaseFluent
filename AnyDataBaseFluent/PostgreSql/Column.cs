// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.PostgreSql;

public class Column() : ColumnBase(DatabaseType.POSTGRESQL)
{
    protected override ConstraintBase CreateConstraint() => new Constraint();
}
