// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Oracle;

public class Database() : DatabaseBase(DatabaseType.ORACLE)
{
    protected override TableBase CreateTable() => new Table();
}
