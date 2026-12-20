using System.Data;
using System.Text;
using AnyDataBaseFluent.EnumTypes;
using AnyDataBaseFluent.Interfaces;

namespace AnyDataBaseFluent.Tests;

public class BuilderFeatureTests
{
    private sealed record Product(int TenantId, string Code, int Stock);
    private sealed record Line(int TenantId, string Code, int? Units);

    [Theory]
    [MemberData(nameof(ValidationTests.Providers), MemberType = typeof(ValidationTests))]
    public async Task TypedCompositeKeysOrderParentsBeforeChildren(DatabaseType provider)
    {
        var db = DatabaseFactory.Create(provider)
            .HasTable<Line>(t => t
                .HasColumn(x => x.TenantId)
                .HasColumn(x => x.Code, size: 20)
                .HasColumn(x => x.Units, c => c.HasDefault(1))
                .HasForeignKey<Product>("FK_Lines", [x => x.TenantId, x => x.Code], [x => x.TenantId, x => x.Code]))
            .HasTable<Product>(t => t
                .HasColumn(x => x.TenantId)
                .HasColumn(x => x.Code, size: 20)
                .HasColumn(x => x.Stock)
                .HasPrimaryKey("PK_Products", x => x.TenantId, x => x.Code)
                .HasIndex("IX_Stock", [x => x.TenantId, x => x.Stock], unique: true));

        var sql = await Render(db);
        Assert.True(sql.IndexOf("Product", StringComparison.Ordinal) < sql.IndexOf("Line", StringComparison.Ordinal));
        Assert.Contains("PRIMARY KEY (", sql);
        Assert.Contains("FOREIGN KEY (", sql);
        Assert.Contains("CREATE UNIQUE INDEX", sql);
        Assert.Contains("DEFAULT 1", sql);
        using var stream = new MemoryStream();
        using (var writer = new StreamWriter(stream, leaveOpen: true))
            db.Write(writer);
        Assert.Equal(sql, Encoding.UTF8.GetString(stream.ToArray()));
    }

    [Fact]
    public void DoesNotExecuteSelectorsOrAcceptNestedMembers()
    {
        var db = new Sqlite.Database();
        Assert.Throws<ArgumentException>(() => db.HasTable<Product>(t => t.HasColumn(x => x.Code.Length)));
        Assert.Throws<ArgumentException>(() => db.HasTable<Product>(t => t.HasColumn(x => x.Code.ToUpper())));
        Assert.Throws<ArgumentException>(() => db.HasTable<Product>(t => t.HasColumn(x => 42)));
        Assert.Throws<ArgumentException>(() => db.HasTable<Product>(t => t.HasColumn(x => x.Stock, size: 10)));
    }

    [Fact]
    public async Task GeneratesEscapedTypedDefaultsAndNullFilters()
    {
        var db = new SqlServer.Database().HasTable(t => t.WithName("Products")
            .HasColumn(c => c.WithName("Title").OfType(SqlDbType.NVarChar, 50).HasDefault("O'Brien"))
            .HasColumn(c => c.WithName("Available").OfType(SqlDbType.Bit).HasDefault(true))
            .HasColumn(c => c.WithName("Day").OfType(SqlDbType.Date).HasDefault(new DateOnly(2026, 1, 2)))
            .HasIndex("IX_Title", ["Title"], true, "Title IS NOT NULL"));
        var sql = await Render(db);
        Assert.Contains("DEFAULT N'O''Brien'", sql);
        Assert.Contains("DEFAULT 1", sql);
        Assert.Contains("DEFAULT '2026-01-02'", sql);
        Assert.Contains("QUOTED_IDENTIFIER ON; SET NUMERIC_ROUNDABORT OFF;", sql);
        Assert.Contains("CREATE UNIQUE INDEX [IX_Title] ON [dbo].[Products] ([Title]) WHERE [Title] IS NOT NULL;", sql);
    }

    [Fact]
    public async Task TimestampDefaultsAreUnambiguousAndDoNotSilentlyLosePrecision()
    {
        var date = new DateTime(2026, 3, 10, 8, 30, 5);
        var db = new SqlServer.Database().HasTable(t => t.WithName("Events")
            .HasColumn(c => c.WithName("Start").OfType(SqlDbType.DateTime2).HasDefault(date)));
        Assert.Contains("DEFAULT '2026-03-10T08:30:05'", await Render(db));
        var column = new SqlServer.Column().OfType(SqlDbType.DateTime2);
        Assert.Throws<ArgumentException>(() => column.HasDefault(date.AddMilliseconds(1)));
        Assert.Throws<ArgumentException>(() => column.HasDefault(DateTime.SpecifyKind(date, DateTimeKind.Utc)));
    }

    [Fact]
    public async Task MySqlIdentityMayLeadACompositePrimaryKey()
    {
        var db = new MySql.Database().HasTable(t => t.WithName("Items")
            .HasColumn(c => c.WithName("Id").OfType(SqlDbType.Int).IsAutoIncrementing())
            .HasColumn(c => c.WithName("Account").OfType(SqlDbType.Int))
            .HasPrimaryKey("PK_Items", "Id", "Account"));
        Assert.Contains("PRIMARY KEY (`Id`, `Account`)", await Render(db));
    }

    [Fact]
    public void RejectsUnsafeDefaultsAndFilters()
    {
        var c = new SqlServer.Column().WithName("Id").OfType(SqlDbType.Int);
        Assert.Throws<ArgumentException>(() => c.HasDefault("1"));
        Assert.Throws<ArgumentException>(() => c.OfType(SqlDbType.Float).HasDefault(double.NaN));
        var text = new SqlServer.Column().OfType(SqlDbType.VarChar, 20);
        foreach (string value in new[] { "a\nb", "a\0", "\\", "$(", new string('a', 21), "a\u2028b" })
            Assert.Throws<ArgumentException>(() => text.HasDefault(value));
        var table = new SqlServer.Table();
        Assert.Throws<ArgumentException>(() => table.HasIndex("IX", ["A"], filter: "A > 0;"));
        Assert.Throws<ArgumentException>(() => table.HasIndex("IX", ["A"], filter: "A > 0 OR A < 3"));
        Assert.Throws<ArgumentException>(() => table.HasIndex("IX", ["A"], filter: "A; IS NULL"));
        Assert.Throws<ArgumentException>(() => table.HasIndex("IX;", ["A"]));
        Assert.Throws<ArgumentException>(() => table.HasPrimaryKey("PK", "A", "a"));
        Assert.Throws<ArgumentException>(() => table.HasForeignKey("FK", ["A"], "T", ["A", "B"]));
        Assert.Throws<NotSupportedException>(() => new MySql.Table().HasIndex("IX", ["A"], filter: "A > 1"));
    }

    [Fact]
    public void ValidatesAllColumnsAndScopes()
    {
        AssertInvalid(t => t.HasIndex("IX", ["Missing"]));
        AssertInvalid(t => t.HasIndex("IX", ["Id"], filter: "Missing > 0"));
        AssertInvalid(t => t.HasUniqueKey("UQ", "Other"));
        AssertInvalid(t => t.HasPrimaryKey("PK", "Id").HasPrimaryKey("PK2", "Id"));
        AssertInvalid(t => t.HasIndex("IX", ["Id"]).HasIndex("IX", ["Id"]));
        var db = new Sqlite.Database()
            .HasTable(t => Single(t, "A").HasIndex("IX", ["Id"]))
            .HasTable(t => Single(t, "B").HasIndex("IX", ["Id"]));
        Assert.Throws<InvalidOperationException>(() => db.Validate());
        var badTarget = new Sqlite.Database()
            .HasTable(t => Single(t, "A").HasForeignKey("FK", ["Id"], "B", ["Id"]))
            .HasTable(t => Single(t, "B"));
        Assert.Throws<InvalidOperationException>(() => badTarget.Validate());

        static void AssertInvalid(Action<ITable> action) =>
            Assert.Throws<InvalidOperationException>(() => new Sqlite.Database()
                .HasTable(t => action(Single(t, "T"))).Validate());
    }

    [Fact]
    public async Task SelfReferencesAreAllowedButCyclesFailBeforeWriting()
    {
        IDatabase db = new SqlServer.Database().WithName("Shop");
        Add("A", "A");
        Assert.Contains("REFERENCES [dbo].[A]", await Render(db));
        Add("B", "C");
        Add("C", "B");
        using var output = new StringWriter();
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.WriteAsync(output));
        Assert.Empty(output.ToString());

        void Add(string table, string reference) =>
            db.HasTable(t => Single(t, table).HasPrimaryKey("PK_" + table, "Id")
                .HasForeignKey("FK_" + table, ["Id"], reference, ["Id"]));
    }

    [Fact]
    public async Task SupportsPreCancellationAndStopsBetweenTables()
    {
        var db = new Sqlite.Database().HasTable(t => Single(t, "First")).HasTable(t => Single(t, "Second"));
        using var cts = new CancellationTokenSource();
        using var writer = new CancellingWriter(cts);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => db.WriteAsync(writer, new CancellationToken(true)));
        Assert.Empty(writer.ToString());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => db.WriteAsync(writer, cts.Token));
        Assert.Contains("First", writer.ToString());
        Assert.DoesNotContain("Second", writer.ToString());
        writer.Write("still open");
    }

    private sealed class CancellingWriter(CancellationTokenSource source) : StringWriter
    {
        public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
        {
            Write(buffer.Span);
            source.Cancel();
            return Task.CompletedTask;
        }
    }

    private static ITable Single(ITable t, string name) =>
        t.WithName(name).HasColumn(c => c.WithName("Id").OfType(SqlDbType.Int));

    internal static async Task<string> Render(IDatabase db)
    {
        using var output = new StringWriter();
        await db.WriteAsync(output);
        return output.ToString();
    }
}
