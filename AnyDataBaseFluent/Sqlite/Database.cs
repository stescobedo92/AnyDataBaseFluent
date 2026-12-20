// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Sqlite;

public class Database() : DatabaseBase(DatabaseType.SQLITE)
{
    protected override TableBase CreateTable() => new Table();
}
