using System.Text.Json;
using AnyDataBaseFluent.Cli;
using AnyDataBaseFluent.Schemas;
using Microsoft.Data.Sqlite;

namespace AnyDataBaseFluent.Tests;

public class SchemaToolTests
{
    private const string Example = """
        {
          "provider": "SQLITE",
          "tables": [{
            "name": "Products",
            "columns": [
              {"name": "Id", "type": "BigInt", "identity": true, "primaryKey": true},
              {"name": "Stock", "type": "Int", "default": 3, "check": "Stock >= 0"}
            ],
            "indexes": [{"name": "IX", "columns": ["Stock"], "filter": "Stock > 0"}]
          }]
        }
        """;

    [Fact]
    public async Task SchemaJsonRoundTripsIncludingZeroValuedEnums()
    {
        var data = SchemaDocument.Parse(Example);
        var expected = await BuilderFeatureTests.Render(data.ToDatabase());
        var copy = SchemaDocument.Parse(data.ToJson());
        Assert.Equal(expected, await BuilderFeatureTests.Render(copy.ToDatabase()));
        Assert.Contains(".HasDefault(3)", copy.ToFluentCode());
        Assert.Contains("WHERE \"Stock\" > 0", expected);
        Assert.Contains("INTEGER PRIMARY KEY AUTOINCREMENT", expected);
    }

    [Theory]
    [InlineData("""{"provider":"SQLITE","tables":[],"extra":1}""")]
    [InlineData("""{"provider":"SQLITE","provider":"SQLITE","tables":[]}""")]
    [InlineData("""{"provider":1,"tables":[]}""")]
    [InlineData("""{"provider":"SQLITE"}""")]
    [InlineData("""{"provider":"SQLITE","tables":null}""")]
    public void JsonRejectsAmbiguousOrIncompleteInput(string json) =>
        Assert.Throws<JsonException>(() => SchemaDocument.Parse(json));

    [Fact]
    public async Task ScaffoldsTypedDefaultsCompositeKeysAndFilteredIndexes()
    {
        using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True;Pooling=False");
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE Parent (A INTEGER, B TEXT, PRIMARY KEY(A, B));
            CREATE TABLE Child (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                A INTEGER NOT NULL, B TEXT DEFAULT 'O''Brien',
                Units INTEGER DEFAULT 1 CHECK ("Units" > 0),
                FOREIGN KEY(A, B) REFERENCES Parent(A, B)
            );
            CREATE UNIQUE INDEX IX_Units ON Child (A, Units) WHERE Units > 0;
            """;
        cmd.ExecuteNonQuery();

        var schema = SqliteScaffolder.Read(connection);
        Assert.Equal(System.Data.ConnectionState.Open, connection.State);
        var sql = await BuilderFeatureTests.Render(schema.ToDatabase());
        Assert.Contains("FOREIGN KEY (\"A\", \"B\") REFERENCES \"Parent\" (\"A\", \"B\")", sql);
        Assert.Contains("DEFAULT 'O''Brien'", sql);
        Assert.Contains("INTEGER PRIMARY KEY AUTOINCREMENT", sql);
        Assert.Contains("CREATE UNIQUE INDEX \"IX_Units\" ON \"Child\" (\"A\", \"Units\") WHERE \"Units\" > 0", sql);
        Assert.Contains("CHECK (\"Units\" > 0)", sql);
        Assert.Contains(".HasForeignKey(", schema.ToFluentCode());
        Assert.Equal(sql, await BuilderFeatureTests.Render(SchemaDocument.Parse(schema.ToJson()).ToDatabase()));
    }

    [Fact]
    public void UnsupportedCatalogFeaturesFailExplicitly()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "CREATE TABLE Items (Id INTEGER, Day TEXT DEFAULT CURRENT_DATE);";
        cmd.ExecuteNonQuery();
        Assert.Throws<NotSupportedException>(() => SqliteScaffolder.Read(connection));
    }

    [Fact]
    public async Task ScaffoldingReadsAnExistingFileWithoutModifyingItOrCreatingMissingFiles()
    {
        var path = Path.Combine(Path.GetTempPath(), $"adbf-{Guid.NewGuid():N}.sqlite");
        try
        {
            using var output = new StringWriter();
            using var errors = new StringWriter();
            Assert.Equal(1, await Commands.RunAsync(["scaffold", path], output, errors));
            Assert.False(File.Exists(path));
            var settings = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
            using (var connection = new SqliteConnection(settings.ConnectionString))
            {
                connection.Open();
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "CREATE TABLE Items (Id INTEGER PRIMARY KEY, Label VARCHAR(50) NOT NULL);";
                cmd.ExecuteNonQuery();
            }
            var original = File.ReadAllBytes(path);
            Assert.Equal(0, await Commands.RunAsync(["scaffold", path, "--json"], output, errors));
            var schema = SchemaDocument.Parse(output.ToString());
            Assert.Equal("Items", Assert.Single(schema.Tables).Name);
            Assert.Equal(original, File.ReadAllBytes(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void DoesNotTurnAnOrdinaryIntegerIndexIntoAnAutoGeneratedRowId()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "CREATE TABLE Items (Id INT PRIMARY KEY);";
        cmd.ExecuteNonQuery();
        Assert.Throws<NotSupportedException>(() => SqliteScaffolder.Read(connection));
    }

    [Fact]
    public async Task CliHandlesFilesAndRejectsUnsafeOperations()
    {
        var first = Path.GetTempFileName();
        var second = Path.GetTempFileName();
        try
        {
            File.WriteAllText(first, """{"provider":"SQLITE","tables":[]}""");
            File.WriteAllText(second, Example);
            using var output = new StringWriter();
            using var errors = new StringWriter();
            Assert.Equal(0, await Commands.RunAsync(["validate", second], output, errors));
            Assert.Equal(0, await Commands.RunAsync(["generate", second], output, errors));
            Assert.Equal(0, await Commands.RunAsync(["code", second], output, errors));
            Assert.Equal(0, await Commands.RunAsync(["diff", first, second], output, errors));
            Assert.Equal(0, await Commands.RunAsync(["migrate", "1", first, "2", second], output, errors));
            Assert.Contains("CREATE TABLE", output.ToString());
            Assert.Contains("AddTable", output.ToString());
            Assert.Contains("DatabaseFactory.Create", output.ToString());
            Assert.Empty(errors.ToString());
            output.GetStringBuilder().Clear();
            Assert.Equal(1, await Commands.RunAsync(["migrate", "2", second, "1", first], output, errors));
            Assert.Empty(output.ToString());
            Assert.Equal(0, await Commands.RunAsync(["migrate", "2", second, "1", first, "--allow-data-loss"], output, errors));
            Assert.Contains("DROP TABLE", output.ToString());
            File.WriteAllText(first, "{}");
            Assert.Equal(1, await Commands.RunAsync(["validate", first], output, errors));
            Assert.Equal(2, await Commands.RunAsync(["unknown"], output, errors));
            Assert.Equal(130, await Commands.RunAsync(["generate", second], output, errors, new CancellationToken(true)));
        }
        finally
        {
            File.Delete(first);
            File.Delete(second);
        }
    }
}
