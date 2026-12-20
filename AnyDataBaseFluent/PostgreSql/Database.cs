// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.PostgreSql;

public class Database() : DatabaseBase(DatabaseType.POSTGRESQL)
{
    protected override TableBase CreateTable() => new Table();
}
