using AgFieldHub.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Host.Tests;

/// <summary>
/// An empty database with all migrations, made once per test run. Test servers start with a copy of it, as running every
/// migration for each server took a large part of the test time.
/// </summary>
internal static class TemplateDatabase
{
    private static readonly Lazy<string> File = new(Create);

    /// <summary>Puts a copy of the database into a new data folder.</summary>
    public static void CopyTo(string dataFolder)
    {
        Directory.CreateDirectory(dataFolder);
        System.IO.File.Copy(File.Value, new DataFolder(dataFolder).DatabaseFile);
    }

    private static string Create()
    {
        var folder = Path.Combine(Path.GetTempPath(), "agfieldhub-tests", $"template-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(folder, recursive: true);

        var file = new DataFolder(folder).DatabaseFile;
        var connection = new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString();
        using var db = new AgFieldHubDbContext(new DbContextOptionsBuilder<AgFieldHubDbContext>().UseSqlite(connection).Options);
        db.Database.Migrate();
        return file;
    }
}
