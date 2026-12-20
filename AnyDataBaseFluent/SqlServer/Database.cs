// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.SqlServer;

public class Database() : DatabaseBase(DatabaseType.SQLSERVER)
{
    protected override TableBase CreateTable() => new Table();
}
