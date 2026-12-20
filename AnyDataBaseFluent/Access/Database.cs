// Copyright 2021 Sergio Triana Escobedo

using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Access;

public class Database() : DatabaseBase(DatabaseType.ACCESS)
{
    protected override TableBase CreateTable() => new Table();
}
