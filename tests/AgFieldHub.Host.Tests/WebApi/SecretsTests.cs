using System.Buffers.Binary;
using System.Text;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Password rules and the storage of passwords and API keys.</summary>
public sealed class SecretsTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    [Theory]
    [Requirement("ACC-04")]
    [InlineData("eleven char")]
    [InlineData("q1w2e3r4t5y6")]
    [InlineData("Q1W2E3R4T5Y6")]
    [InlineData("1qaz2wsx3edc")]
    public async Task Short_and_common_passwords_are_rejected(string password)
    {
        var result = await CreateUserAsync(password);

        Assert.False(result.Succeeded);
    }

    [Theory]
    [Requirement("ACC-04")]
    [InlineData("twelve chars")]
    [InlineData("alllowercaseletters")]
    public async Task Passwords_of_twelve_characters_need_no_particular_characters(string password)
    {
        var result = await CreateUserAsync(password);

        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(e => e.Code)));
    }

    [Fact]
    [Requirement("NFR-08")]
    public async Task The_database_holds_no_password_or_API_key_in_readable_form()
    {
        await using var ownFactory = new AgFieldHubFactory { CreateDatabase = true, HashPasswordsAsInProduction = true };
        var device = await ownFactory.AddUserWithDeviceAsync();
        using (var client = ownFactory.CreateClient(device))
        {
            // A request with the key, so that anything the server might store about it is written.
            await client.GetAsync("/api/fields", TestContext.Current.CancellationToken);
        }

        // Stop the server, so that the write-ahead log is merged into the database file.
        var databaseFile = new DataFolder(ownFactory.DataFolderPath).DatabaseFile;
        await ownFactory.DisposeServerAsync();
        var content = await ReadAllFilesAsync(databaseFile);

        Assert.DoesNotContain(AgFieldHubFactory.Password, content, StringComparison.Ordinal);
        Assert.DoesNotContain(device.ApiKey, content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(device.ApiKey["AgFieldHub-".Length..], content, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Other tests use a cheaper hash, so this one checks the real one, including a login with it.</summary>
    [Fact]
    [Requirement("NFR-08")]
    public async Task Passwords_are_hashed_with_many_iterations()
    {
        await using var ownFactory = new AgFieldHubFactory { HashPasswordsAsInProduction = true };
        var user = await ownFactory.AddUserAsync();
        using var browser = await ownFactory.CreateLoggedInClientAsync(user);

        await using var scope = ownFactory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>().FindByEmailAsync(user.Email);

        // The format of ASP.NET Core Identity: version 1, the hash function (2 is SHA-512), the iterations.
        var hash = Convert.FromBase64String(stored!.PasswordHash!);
        Assert.Equal(1, hash[0]);
        Assert.Equal(2u, BinaryPrimitives.ReadUInt32BigEndian(hash.AsSpan(1)));
        Assert.True(BinaryPrimitives.ReadUInt32BigEndian(hash.AsSpan(5)) >= 100_000);
    }

    private async Task<IdentityResult> CreateUserAsync(string password)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>();
        var email = $"{Guid.NewGuid():N}@example.com";
        return await users.CreateAsync(new AgFieldHubUser { Id = Guid.CreateVersion7(), UserName = email, Email = email }, password);
    }

    /// <summary>The database and its write-ahead log, read as text in both encodings SQLite may use.</summary>
    private static async Task<string> ReadAllFilesAsync(string databaseFile)
    {
        SqliteConnection.ClearAllPools();
        var builder = new StringBuilder();
        foreach (var file in new[] { databaseFile, databaseFile + "-wal" }.Where(File.Exists))
        {
            var bytes = await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken);
            builder.Append(Encoding.UTF8.GetString(bytes)).Append(Encoding.Unicode.GetString(bytes));
        }

        return builder.ToString();
    }
}
