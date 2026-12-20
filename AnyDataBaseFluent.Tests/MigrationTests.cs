using System.Data;
using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Interfaces;
using AnyDataBaseFluent.Migrations;

namespace AnyDataBaseFluent.Tests;

public class MigrationTests
{
    [Fact]
    public void SnapshotsRemainStableAndReversingRequiresOptIn()
    {
        var original = Items();
        var series = new MigrationSeries()
            .Add(0, new Sqlite.Database())
            .Add(10, original)
            .Add(20, Items(stock: true, index: true));
        original.HasTable(t => t.WithName("Other").HasColumn(c => c.WithName("Id").OfType(SqlDbType.Int)));
        var sql = series.Script(0, 20);
        Assert.Contains("-- Migration 0 -> 10", sql);
        Assert.Contains("-- Migration 10 -> 20", sql);
        Assert.DoesNotContain("Other", sql);
        Assert.Contains("ALTER TABLE \"Items\" ADD COLUMN \"Stock\" INTEGER DEFAULT 0 NOT NULL;", sql);
        Assert.Contains("CREATE INDEX \"IX_Stock\"", sql);
        Assert.Throws<InvalidOperationException>(() => series.Script(20, 10));
        var rollback = series.Script(20, 0, allowDataLoss: true);
        Assert.True(rollback.IndexOf("DROP INDEX", StringComparison.Ordinal) < rollback.IndexOf("DROP COLUMN", StringComparison.Ordinal));
        Assert.Contains("DROP TABLE \"Items\";", rollback);
        Assert.Equal("", series.Script(10, 10));
        Assert.Throws<ArgumentException>(() => series.Script(7, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => series.Add(15, Items()));
    }

    [Fact]
    public void ComparesDefinitionsAndDoesNotSilentlyRebuildTables()
    {
        Assert.Empty(SchemaDiff.Compare(Items(), Items()));
        Assert.Equal([ChangeKind.AddColumn, ChangeKind.AddIndex],
            SchemaDiff.Compare(Items(), Items(true, true)).Select(x => x.Kind));
        Assert.Equal([ChangeKind.DropColumn, ChangeKind.DropIndex],
            SchemaDiff.Compare(Items(true, true), Items()).Select(x => x.Kind));
        var changed = new Sqlite.Database().HasTable(t => t.WithName("Items")
            .HasColumn(c => c.WithName("Id").OfType(SqlDbType.NVarChar, 20)));
        Assert.Equal(ChangeKind.ChangeColumn, Assert.Single(SchemaDiff.Compare(Items(), changed)).Kind);
        var series = new MigrationSeries().Add(1, Items()).Add(2, changed);
        Assert.Throws<NotSupportedException>(() => series.Script(1, 2, allowDataLoss: true));
        Assert.Throws<ArgumentException>(() => SchemaDiff.Compare(new SqlServer.Database(), changed));
        Assert.Throws<ArgumentException>(() => SchemaDiff.Compare(new SqlServer.Database().WithName("A"),
            new SqlServer.Database().WithName("B")));
    }

    [Fact]
    public void OrdersUniqueIndexesBeforeDependentTablesAndDropsChildrenFirst()
    {
        var schema = Items(true, true, true).HasTable(t => t.WithName("Dependent")
            .HasColumn(c => c.WithName("Stock").OfType(SqlDbType.Int))
            .HasForeignKey("FK", ["Stock"], "Items", ["Stock"]));
        var series = new MigrationSeries().Add(0, new Sqlite.Database()).Add(1, schema);
        var sql = series.Script(0, 1);
        Assert.True(sql.IndexOf("CREATE UNIQUE INDEX", StringComparison.Ordinal) <
            sql.IndexOf("CREATE TABLE \"Dependent\"", StringComparison.Ordinal));
        var down = series.Script(1, 0, true);
        Assert.True(down.IndexOf("Dependent", StringComparison.Ordinal) < down.IndexOf("Items", StringComparison.Ordinal));
        Assert.Equal(ChangeKind.ChangeIndex, Assert.Single(SchemaDiff.Compare(Items(true, true), Items(true, true, true))).Kind);
    }

    [Fact]
    public void CannotDropAParentThatIsStillReferenced()
    {
        var series = new MigrationSeries().Add(1, AddChild(Items(true, true, true))).Add(2, AddChild(new Sqlite.Database()));
        Assert.Throws<InvalidOperationException>(() => series.Script(1, 2, allowDataLoss: true));

        static IDatabase AddChild(IDatabase database) => database.HasTable(t => t.WithName("Child")
            .HasColumn(c => c.WithName("Stock").OfType(SqlDbType.Int))
            .HasForeignKey("FK", ["Stock"], "Items", ["Stock"]));
    }

    [Theory]
    [MemberData(nameof(ValidationTests.Providers), MemberType = typeof(ValidationTests))]
    public void GeneratesAddAndDropForEachProvider(DatabaseType provider)
    {
        var series = new MigrationSeries().Add(1, Model(false)).Add(2, Model(true));
        Assert.Contains("ALTER TABLE", series.Script(1, 2));
        Assert.Contains("DROP INDEX", series.Script(2, 1, true));
        Assert.Contains("ALTER TABLE", series.Script(2, 1, true));

        IDatabase Model(bool add) => DatabaseFactory.Create(provider).HasTable(t =>
        {
            t.WithName("Items").HasColumn(c => c.WithName("Id").OfType(SqlDbType.Int));
            if (add)
                t.HasColumn(c => c.WithName("Count").OfType(SqlDbType.Int)).HasIndex("IX", ["Count"]);
        });
    }

    private static IDatabase Items(bool stock = false, bool index = false, bool unique = false) =>
        new Sqlite.Database().HasTable(t =>
        {
            t.WithName("Items").HasColumn(c => c.WithName("Id").OfType(SqlDbType.Int));
            if (stock)
                t.HasColumn(c => c.WithName("Stock").OfType(SqlDbType.Int).HasDefault(0)
                    .HasConstraint(k => k.OfType(ConstraintType.NotNull)));
            if (index)
                t.HasIndex("IX_Stock", ["Stock"], unique);
        });
}
