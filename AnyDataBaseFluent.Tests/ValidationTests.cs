using System.Data;
using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Exception;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent.Tests;

public class ValidationTests
{
    public static TheoryData<DatabaseType> Providers => new(Enum.GetValues<DatabaseType>());

    [Theory]
    [MemberData(nameof(Providers))]
    public void RejectsInvalidTokensAtEveryEntryPoint(DatabaseType provider)
    {
        string[] invalid =
        [
            "", " ", "9name", "two words", "a.b", "a-b", "a/b", "a\\b", "a:b", "a=b",
            "a'b", "a\"b", "a]b", "a[b", "a`b", "a;b", "a#b", "a&b", "a%b", "a$b",
            "a\r", "a\n", "a\t", "a\0", "a\u2028", "a\u202E", "a\u00A0", "a\uFF07", new('a', 129)
        ];

        var database = DatabaseFactory.Create(provider);
        foreach (var name in invalid)
        {
            Assert.Throws<ArgumentException>(() => database.WithName(name));
            Assert.Throws<ArgumentException>(() => database.UsingSchema(name));
        }

        database.HasTable(table =>
        {
            foreach (var name in invalid)
            {
                Assert.Throws<ArgumentException>(() => table.WithName(name));
                Assert.Throws<ArgumentException>(() => table.UsingSchema(name));
                Assert.Throws<ArgumentException>(() => table.UsingSchema(name, true));
            }

            table.HasColumn(column =>
            {
                foreach (var name in invalid)
                {
                    Assert.Throws<ArgumentException>(() => column.WithName(name));
                    Assert.Throws<ArgumentException>(() => column.UsingSchema(name));
                }

                column.HasConstraint(constraint =>
                {
                    foreach (var name in invalid)
                    {
                        Assert.Throws<ArgumentException>(() => constraint.WithName(name));
                        Assert.Throws<ArgumentException>(() => constraint.UsingSchema(name));
                        Assert.Throws<ArgumentException>(() => constraint.HasReferenceTo(name, "Id"));
                        Assert.Throws<ArgumentException>(() => constraint.HasReferenceTo("Parent", name));
                    }
                });
            });
        });
    }

    [Theory]
    [InlineData(DatabaseType.SQLSERVER, 128)]
    [InlineData(DatabaseType.MYSQL, 64)]
    [InlineData(DatabaseType.POSTGRESQL, 63)]
    [InlineData(DatabaseType.ORACLE, 128)]
    [InlineData(DatabaseType.ACCESS, 64)]
    [InlineData(DatabaseType.FIREBIRD, 63)]
    [InlineData(DatabaseType.SQLITE, 128)]
    public void ChecksBoundaryBeforeWriting(DatabaseType provider, int limit)
    {
        var database = DatabaseFactory.Create(provider).WithName(new string('a', limit));
        Assert.Throws<ArgumentException>(() => database.WithName(new string('a', limit + 1)));
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void InvalidLastTableLeavesWriterUntouched(DatabaseType provider)
    {
        var database = DatabaseFactory.Create(provider).WithName("Catalog")
            .HasTable(t => t.WithName("Valid").HasColumn(c => c.WithName("Id").OfType(SqlDbType.Int)))
            .HasTable(t => t.WithName("Invalid").HasColumn(c => c.WithName("Id").OfType(SqlDbType.Int)
                .HasConstraint(k => k.OfType(ConstraintType.ForeignKey))));

        using var buffer = new MemoryStream();
        using var writer = new StreamWriter(buffer) { AutoFlush = true };
        Assert.Throws<InvalidOperationException>(() => database.Write(writer));
        Assert.Equal(0, buffer.Length);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void MissingTableNameRaisesProviderError(DatabaseType provider)
    {
        var database = DatabaseFactory.Create(provider).HasTable(_ => { });
        using var writer = new StreamWriter(Stream.Null);
        Assert.ThrowsAny<AnyDatabaseFluentDatabaseException>(() => database.Write(writer));
    }

    [Fact]
    public void CheckAcceptsOnlyOneBoundedIntegerComparison()
    {
        var constraint = new SqlServer.Constraint().OfType(ConstraintType.Check);
        string[] invalid =
        [
            "", "Id", "Id > 0\n", "Id > 0;", "Id = '0'", "Id = Other", "[Id] = 1", "Id = 0 OR Id = 1",
            "Id\t>0", "Id >= 0 --", "Id == 1", "Id<1.0", "Id = 0\0", "Id = 9223372036854775808",
            "Id > 1" + new string(' ', 100_000)
        ];
        foreach (var expression in invalid)
            Assert.Throws<ArgumentException>(() => constraint.WithExpression(expression));

        Assert.Throws<NotSupportedException>(() => new Access.Constraint().OfType(ConstraintType.Check));
        AssertInvalid(c => c.HasConstraint(k => k.OfType(ConstraintType.Check).WithExpression("Other > 0")));
        AssertInvalid(c => c.HasConstraint(k => k.OfType(ConstraintType.Check)));
        AssertInvalid(c => c.HasConstraint(k => k.OfType(ConstraintType.Unique).WithExpression("Id = 1")));
    }

    [Fact]
    public void RejectsMissingOrConflictingDefinitions()
    {
        AssertInvalid(c => c.HasConstraint(_ => { }));
        AssertInvalid(c => c.HasConstraint(k => k.OfType(ConstraintType.Check).HasReferenceTo("Items", "Id")));
        AssertInvalid(c => c.HasConstraint(k => k.OfType(ConstraintType.Unique).HasReferenceTo("Items", "Id")));
        AssertInvalid(c => c.HasConstraint(k => k.OfType(ConstraintType.NotNull))
            .HasConstraint(k => k.OfType(ConstraintType.NotNull)));
        AssertInvalid(c => c.HasConstraint(k => k.WithName("C").OfType(ConstraintType.PrimaryKey))
            .HasConstraint(k => k.WithName("c").OfType(ConstraintType.Unique)));

        using var writer = new StreamWriter(Stream.Null);
        Assert.Throws<InvalidOperationException>(() => new SqlServer.Table().WithName("Empty").Write(writer));
        Assert.Throws<InvalidOperationException>(() => new SqlServer.Column().WithName("Id").Write(writer));
        Assert.Throws<InvalidOperationException>(() => new SqlServer.Column().OfType(SqlDbType.Int).Write(writer));
        Assert.Throws<InvalidOperationException>(() => new Sqlite.Column().WithName("Id")
            .OfType(SqlDbType.Int).IsAutoIncrementing().Write(writer));
        Assert.Throws<NotSupportedException>(() => new SqlServer.Column().WithName("Id")
            .OfType(SqlDbType.Date).IsAutoIncrementing().Write(writer));
        Assert.Throws<NotSupportedException>(() => new SqlServer.Column().WithName("Sku")
            .OfType(SqlDbType.VarChar, 12)
            .HasConstraint(k => k.OfType(ConstraintType.Check).WithExpression("Sku > 0")).Write(writer));
        Assert.Throws<NotSupportedException>(() => new SqlServer.Constraint()
            .WithName("Named").OfType(ConstraintType.NotNull).Write(writer));
    }

    [Fact]
    public void RejectsDuplicateTablesColumnsKeysAndIdentities()
    {
        using var writer = new StreamWriter(Stream.Null);
        var db = new SqlServer.Database().HasTable(ValidTable).HasTable(ValidTable);
        Assert.Throws<InvalidOperationException>(() => db.Write(writer));
        var table = new SqlServer.Table().WithName("Test").HasColumn(c => c.WithName("Id").OfType(SqlDbType.Int));
        Assert.Throws<InvalidOperationException>(() =>
            table.HasColumn(c => c.WithName("id").OfType(SqlDbType.Int)).Write(writer));

        Assert.Throws<InvalidOperationException>(() => Pair(c => c.IsAutoIncrementing()).Write(writer));
        Assert.Throws<InvalidOperationException>(() =>
            Pair(c => c.HasConstraint(k => k.OfType(ConstraintType.PrimaryKey))).Write(writer));

        static void ValidTable(ITable t) => t.WithName("Items").HasColumn(c => c.WithName("Id").OfType(SqlDbType.Int));
        static ITable Pair(Action<IColumn> configure) => new SqlServer.Table().WithName("Test")
            .HasColumn(c => configure(c.WithName("First").OfType(SqlDbType.Int)))
            .HasColumn(c => configure(c.WithName("Second").OfType(SqlDbType.Int)));
    }

    [Fact]
    public void RejectsUnknownEnumsInvalidLengthsAndNullInputs()
    {
        var column = new SqlServer.Column();
        Assert.Throws<NotSupportedException>(() => DatabaseFactory.Create((DatabaseType)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Sqlite.Constraint().OfType((ConstraintType)99));
        Assert.Throws<NotSupportedException>(() => column.OfType((SqlDbType)99));
        Assert.Throws<ArgumentException>(() => column.OfType(SqlDbType.Int, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => column.OfType(SqlDbType.VarChar));
        Assert.Throws<ArgumentOutOfRangeException>(() => column.OfType(SqlDbType.Char, ColumnSize.Max));
        Assert.Throws<ArgumentOutOfRangeException>(() => column.OfType(SqlDbType.NVarChar, 4001));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Access.Column().OfType(SqlDbType.VarChar, 256));
        Assert.Throws<ArgumentOutOfRangeException>(() => column.OfType(SqlDbType.VarChar, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => column.OfType(SqlDbType.VarChar, -2));
        Assert.Throws<ArgumentNullException>(() => new SqlServer.Database().WithName(null!));
        Assert.Throws<ArgumentNullException>(() => column.HasConstraint(null!));
        Assert.Throws<ArgumentNullException>(() => new SqlServer.Table().HasColumn(null!));
        Assert.Throws<ArgumentNullException>(() => new SqlServer.Database().HasTable(null!));
        Assert.Throws<ArgumentNullException>(() => new SqlServer.Database().Write(null!));
        Assert.Throws<ArgumentNullException>(() => new SqlServer.Constraint().WithExpression(null!));
    }

    [Theory]
    [InlineData(DatabaseType.ACCESS)]
    [InlineData(DatabaseType.SQLITE)]
    [InlineData(DatabaseType.FIREBIRD)]
    public void RejectsUnsupportedSchemasInsteadOfIgnoringThem(DatabaseType provider)
    {
        var db = DatabaseFactory.Create(provider);
        Assert.Throws<NotSupportedException>(() => db.UsingSchema("Sales"));
        Assert.Throws<NotSupportedException>(() => db.HasTable(t => t.UsingSchema("Sales", true)));
    }

    private static void AssertInvalid(Action<IColumn> configure)
    {
        using var writer = new StreamWriter(Stream.Null);
        var column = new SqlServer.Column().WithName("Id").OfType(SqlDbType.Int);
        configure(column);
        Assert.Throws<InvalidOperationException>(() => column.Write(writer));
    }
}
