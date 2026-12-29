using System.Text;
using System.Text.Json.Serialization;
using AgFieldHub.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Host.Tests;

/// <summary>
/// Some columns hold documents and names of enum values, which can change without a change of the tables. An older version
/// could then not read the database and would not notice, and no backup would be made before the update. Each such change
/// therefore needs a migration (ADR-0015).
/// </summary>
public sealed class StoredDataTests
{
    private const string FileName = "StoredData.txt";

    [Fact]
    public void Changed_documents_and_enums_come_with_a_migration()
    {
        var options = new DbContextOptionsBuilder<AgFieldHubDbContext>().UseSqlite(new SqliteConnection()).Options;
        using var db = new AgFieldHubDbContext(options);
        var stored = db.Model.GetEntityTypes()
            .SelectMany(entity => entity.GetProperties(), (entity, property) => (Entity: entity, Property: property))
            .Where(item => (item.Property.GetTypeMapping().Converter?.ProviderClrType ?? item.Property.ClrType) == typeof(string)
                && item.Property.ClrType != typeof(string))
            .OrderBy(item => item.Entity.ClrType.Name, StringComparer.Ordinal).ThenBy(item => item.Property.Name, StringComparer.Ordinal)
            .ToList();
        Assert.Contains(stored, item => item.Property.Name == "State");

        var text = new StringBuilder();
        var types = new SortedDictionary<string, Type>(StringComparer.Ordinal);
        foreach (var (entity, property) in stored)
        {
            text.Append(entity.ClrType.Name).Append('.').Append(property.Name).Append(": ").Append(Describe(property.ClrType, types)).Append('\n');
        }

        var described = new HashSet<string>(StringComparer.Ordinal);
        while (types.Keys.FirstOrDefault(name => !described.Contains(name)) is { } next)
        {
            described.Add(next);
            text.Append('\n').Append(next).Append('\n');
            var type = types[next];
            foreach (var line in type.IsEnum
                ? Enum.GetNames(type)
                : type.GetProperties().Where(property => !property.IsDefined(typeof(JsonIgnoreAttribute), inherit: true) && property.GetMethod is { IsStatic: false })
                    .Select(property => $"{property.Name}: {Describe(property.PropertyType, types)}"))
            {
                text.Append("  ").Append(line).Append('\n');
            }
        }

        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", FileName));
        var expected = File.Exists(path) ? File.ReadAllText(path).ReplaceLineEndings("\n") : string.Empty;
        if (Environment.GetEnvironmentVariable("UPDATE_STORED_DATA") == "1")
        {
            File.WriteAllText(path, text.ToString());
            return;
        }

        Assert.True(expected == text.ToString(), $"""
            What is stored in documents or as enum names has changed. Add a migration in the same change, also if it has nothing to do, so
            that older versions refuse the database and a backup is made before the update. Stored data of earlier versions must stay
            readable. Then run this test once with UPDATE_STORED_DATA=1 to update {FileName}.

            {text}
            """);
    }

    private static string Describe(Type type, SortedDictionary<string, Type> types)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return Describe(underlying, types) + "?";
        }

        if (type.IsGenericType)
        {
            return $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", type.GetGenericArguments().Select(argument => Describe(argument, types)))}>";
        }

        if (type.Namespace!.StartsWith("AgFieldHub", StringComparison.Ordinal))
        {
            types[type.Name] = type;
        }

        return type.Name;
    }
}
