// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.MySql;

public class Database() : DatabaseBase(DatabaseType.MYSQL)
{
    protected override TableBase CreateTable() => new Table();
}
