// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Firebird;

public class Database() : DatabaseBase(DatabaseType.FIREBIRD)
{
    protected override TableBase CreateTable() => new Table();
}
