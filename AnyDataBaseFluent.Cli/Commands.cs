using System.Globalization;
using System.Text.Json;
using AnyDataBaseFluent.Exception;
using AnyDataBaseFluent.Interfaces;
using AnyDataBaseFluent.Migrations;
using AnyDataBaseFluent.Schemas;
using Microsoft.Data.Sqlite;

namespace AnyDataBaseFluent.Cli;

internal static class Commands
{
    private const string Usage = """
        adbf validate <schema.json>
        adbf generate <schema.json>
        adbf code <schema.json>
        adbf diff <old.json> <new.json>
        adbf migrate <from-version> <from.json> <to-version> <to.json> [--allow-data-loss]
        adbf scaffold <database.sqlite> [--json]
        """;

    internal static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error,
        CancellationToken token = default)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            switch (args)
            {
                case ["--help"] or ["-h"]:
                    output.WriteLine(Usage);
                    break;
                case ["validate", var path]:
                    Load(path).ToDatabase().Validate();
                    output.WriteLine("Valid schema.");
                    break;
                case ["generate", var path]:
                    await Load(path).ToDatabase().WriteAsync(output, token);
                    break;
                case ["code", var path]:
                    output.Write(Load(path).ToFluentCode());
                    break;
                case ["diff", var oldPath, var newPath]:
                    var diff = SchemaDiff.Compare(Load(oldPath).ToDatabase(), Load(newPath).ToDatabase());
                    foreach (var change in diff)
                        output.WriteLine($"{change.Kind} {change.Table}{(change.Member is null ? "" : "." + change.Member)}");
                    break;
                case ["migrate", _, _, _, _] or ["migrate", _, _, _, _, "--allow-data-loss"]:
                    output.Write(Migration(args));
                    break;
                case ["scaffold", _] or ["scaffold", _, "--json"]:
                    var schema = Scaffold(args[1]);
                    if (args.Length == 3)
                        output.WriteLine(schema.ToJson());
                    else
                        output.Write(schema.ToFluentCode());
                    break;
                default:
                    error.WriteLine(Usage);
                    return 2;
            }
            return 0;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return 130;
        }
        catch (JsonException ex)
        {
            error.WriteLine($"Invalid schema JSON at line {ex.LineNumber + 1}, byte {ex.BytePositionInLine}.");
        }
        catch (System.Exception ex) when (ex is ArgumentException or InvalidOperationException or
            AnyDatabaseFluentDatabaseException or NotSupportedException or FormatException or OverflowException or
            System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            error.WriteLine(ex.Message.ReplaceLineEndings(" "));
        }
        catch (System.Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
        {
            error.WriteLine("Cannot read the schema or write the output. Check the file format and permissions.");
        }
        return 1;
    }

    private static SchemaDocument Load(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > 16 * 1024 * 1024)
            throw new ArgumentException("Schema JSON exceeds 16 MiB.");
        using var reader = new StreamReader(file);
        return SchemaDocument.Parse(reader.ReadToEnd());
    }

    private static string Migration(string[] args)
    {
        if (!long.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out long from) ||
            !long.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out long to) || from == to)
            throw new ArgumentException("Specify two different nonnegative integer versions.");
        IDatabase initial = Load(args[2]).ToDatabase(), final = Load(args[4]).ToDatabase();
        var series = new MigrationSeries();
        if (from < to)
            series.Add(from, initial).Add(to, final);
        else
            series.Add(to, final).Add(from, initial);
        return series.Script(from, to, allowDataLoss: args.Length == 6);
    }

    private static SchemaDocument Scaffold(string path)
    {
        var settings = new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(path),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        };
        using var connection = new SqliteConnection(settings.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA trusted_schema=OFF; PRAGMA query_only=ON;";
        command.ExecuteNonQuery();
        return SqliteScaffolder.Read(connection);
    }
}
