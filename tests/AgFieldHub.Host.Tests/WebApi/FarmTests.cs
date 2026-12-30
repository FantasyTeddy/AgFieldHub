using System.Net;
using System.Text.Json;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Fields and devices belong to a farm, and its members work with them together (ADR-0038).</summary>
public sealed class FarmTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    [Requirement("FRM-01")]
    [Requirement("ACC-08")]
    public async Task Members_of_a_farm_see_the_same_fields_and_devices_and_nobody_else_does()
    {
        var (owner, member, device) = await FarmWithTwoMembersAsync();
        using var tractor = factory.CreateClient(device);
        await AgShareUploads.FullUploadAsync(tractor, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("North"));
        using var ownerBrowser = await factory.CreateLoggedInClientAsync(owner);
        using var memberBrowser = await factory.CreateLoggedInClientAsync(member);
        using var strangerBrowser = await factory.CreateLoggedInClientAsync(await factory.AddUserAsync());

        foreach (var path in new[] { "/app/api/fields", "/app/api/devices" })
        {
            var seen = await ownerBrowser.GetJsonAsync<JsonElement>(path);
            Assert.Equal(1, seen.GetArrayLength());
            Assert.Equal(seen.GetRawText(), (await memberBrowser.GetJsonAsync<JsonElement>(path)).GetRawText());
            Assert.Equal(0, (await strangerBrowser.GetJsonAsync<JsonElement>(path)).GetArrayLength());
        }

        var field = (await memberBrowser.GetJsonAsync<JsonElement>("/app/api/fields"))[0].GetProperty("id").GetGuid();
        using (var response = await strangerBrowser.PostAsync($"/app/api/fields/{field}/trash", null))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        // What a member does concerns the whole farm, and the log names the member, not the device's uploads.
        using (var response = await memberBrowser.PostAsync($"/app/api/fields/{field}/trash", null))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal(1, (await ownerBrowser.GetJsonAsync<JsonElement>("/app/api/trash")).GetArrayLength());
        await using var scope = factory.Services.CreateAsyncScope();
        var activities = await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Activities
            .Where(activity => activity.FarmId == device.FarmId).ToListAsync(Cancellation);
        Assert.Equal(member.Id, Assert.Single(activities, activity => activity.Kind == ActivityKind.Deletion).UserId);
        Assert.Null(Assert.Single(activities, activity => activity.Kind == ActivityKind.Upload).UserId);
    }

    [Fact]
    [Requirement("FRM-01")]
    public async Task Devices_work_while_a_member_of_the_farm_has_an_active_account()
    {
        var (owner, member, device) = await FarmWithTwoMembersAsync();
        using var tractor = factory.CreateClient(device);
        async Task<HttpStatusCode> RequestAsync()
        {
            using var response = await tractor.GetAsync("/api/fields", Cancellation);
            return response.StatusCode;
        }

        await AccountsAsync(accounts => accounts.SetDisabledAsync(owner.Id, factory.Clock.GetUtcNow(), Cancellation));
        Assert.Equal(HttpStatusCode.OK, await RequestAsync());

        await AccountsAsync(accounts => accounts.SetDeletionAsync(member.Id, factory.Clock.GetUtcNow().AddDays(7), Cancellation));
        Assert.Equal(HttpStatusCode.Unauthorized, await RequestAsync());

        await AccountsAsync(accounts => accounts.SetDeletionAsync(member.Id, null, Cancellation));
        Assert.Equal(HttpStatusCode.OK, await RequestAsync());
    }

    [Fact]
    [Requirement("FRM-05")]
    public async Task A_farm_with_another_member_stays_when_an_account_is_deleted()
    {
        var (owner, member, device) = await FarmWithTwoMembersAsync();
        using var tractor = factory.CreateClient(device);
        await AgShareUploads.FullUploadAsync(tractor, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("North"));
        using var browser = await factory.CreateLoggedInClientAsync(member);
        var field = (await browser.GetJsonAsync<JsonElement>("/app/api/fields"))[0].GetProperty("id").GetGuid();
        (await browser.PostAsync($"/app/api/fields/{field}/trash", null)).Dispose();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAccountStore>().DeleteAccountAsync(member.Id, Cancellation);
        }

        using var ownerBrowser = await factory.CreateLoggedInClientAsync(owner);
        Assert.Equal(1, (await ownerBrowser.GetJsonAsync<JsonElement>("/app/api/trash")).GetArrayLength());
        Assert.Equal(1, (await ownerBrowser.GetJsonAsync<JsonElement>("/app/api/devices")).GetArrayLength());
        Assert.Equal(2, (await ownerBrowser.GetJsonAsync<JsonElement>("/app/api/dashboard")).GetProperty("activity").GetArrayLength());
        using var list = await tractor.GetAsync("/api/fields", Cancellation);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
    }

    [Fact]
    [Requirement("FRM-01")]
    public async Task Every_new_account_owns_a_farm_and_a_refused_one_leaves_none()
    {
        await using var server = new AgFieldHubFactory();
        await using (var scope = server.Services.CreateAsyncScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<IAccountStore>();
            Assert.Equal(AccountCreationResult.Created, (await accounts.CreateAsync("a@example.com", AgFieldHubFactory.Password, null, false, Cancellation)).Result);
            Assert.Equal(AccountCreationResult.EmailTaken, (await accounts.CreateAsync("a@example.com", AgFieldHubFactory.Password, null, false, Cancellation)).Result);
            Assert.Equal(AccountCreationResult.PasswordTooShort, (await accounts.CreateAsync("b@example.com", "short", null, false, Cancellation)).Result);
        }

        using var output = new StringWriter();
        using var error = new StringWriter();
        Assert.Equal(0, await new ManagementCommands(server.Services, output, error).InvokeAsync(["user", "add", "c@example.com"]));

        await using var check = server.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var members = await db.FarmMembers.ToListAsync(Cancellation);
        Assert.Equal((await db.Users.Select(user => user.Id).ToListAsync(Cancellation)).Order(), members.Select(member => member.UserId).Order());
        Assert.Equal((await db.Farms.Select(farm => farm.Id).ToListAsync(Cancellation)).Order(), members.Select(member => member.FarmId).Order());
        Assert.Equal(2, members.Count);
        Assert.All(members, member => Assert.Equal(FarmRole.Owner, member.Role));
    }

    /// <summary>Hashing a password is slow on purpose, above all on a Raspberry Pi. Devices upload meanwhile (NFR-03).</summary>
    [Fact]
    [Requirement("NFR-03")]
    public async Task Creating_an_account_does_not_lock_the_database_while_the_password_is_hashed()
    {
        var hasher = new WritingHasher();
        await using var server = new AgFieldHubFactory { TestServices = services => services.AddSingleton<IPasswordHasher<AgFieldHubUser>>(hasher) };
        _ = server.Services;
        hasher.Database = Path.Combine(server.DataFolderPath, "agfieldhub.db");

        await server.AddUserAsync();

        Assert.Equal(1, hasher.Writes);
    }

    /// <summary>Writes to the database over another connection while a password is hashed, and does not wait for a lock.</summary>
    private sealed class WritingHasher : PasswordHasher<AgFieldHubUser>
    {
        public string? Database { get; set; }

        public int Writes { get; private set; }

        public override string HashPassword(AgFieldHubUser user, string password)
        {
            using var connection = new SqliteConnection($"Data Source={Database};Default Timeout=1");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE Devices SET Name = Name; BEGIN IMMEDIATE; COMMIT;";
            command.ExecuteNonQuery();
            Writes++;
            return base.HashPassword(user, password);
        }
    }

    /// <summary>A farm with an owner, a member who is in no other farm, and a device.</summary>
    private async Task<(TestUser Owner, TestUser Member, TestDevice Device)> FarmWithTwoMembersAsync()
    {
        var owner = await factory.AddUserAsync();
        var member = await factory.AddUserAsync();
        var device = await factory.AddDeviceAsync(owner.Id, "Tractor");
        var own = await factory.FarmOfAsync(member.Id);
        await factory.AddMemberAsync(device.FarmId, member.Id);
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Farms.Where(farm => farm.Id == own).ExecuteDeleteAsync(Cancellation);
        return (owner, member, device);
    }

    private async Task AccountsAsync(Func<IAccountStore, Task<RoleChangeResult>> change)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(RoleChangeResult.Changed, await change(scope.ServiceProvider.GetRequiredService<IAccountStore>()));
    }
}
