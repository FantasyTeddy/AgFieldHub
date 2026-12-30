using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Fields and devices belong to a farm, and its members work with them together (ADR-0038).</summary>
public sealed partial class FarmTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>Farms someone is only a member of do not count: others decide about those.</summary>
    [Fact]
    [Requirement("FRM-01")]
    public async Task Someone_who_owns_50_farms_cannot_create_another_one()
    {
        var user = await factory.AddUserAsync();
        using var browser = await factory.CreateLoggedInClientAsync(user);
        await factory.AddMemberAsync(await factory.FarmOfAsync((await factory.AddUserAsync()).Id), user.Id);
        // The first one came with the account.
        for (var i = 1; i < 50; i++)
        {
            using var created = await browser.PostAsync("/app/api/farms", new { name = $"Farm {i}" });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        using var refused = await browser.PostAsync("/app/api/farms", new { name = "One more" });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("TooManyFarms", (await refused.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.Equal(51, (await browser.GetJsonAsync<FarmDto[]>("/app/api/farms")).Length);
    }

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

        foreach (var path in new[] { "~/fields", "~/devices" })
        {
            var seen = await ownerBrowser.GetJsonAsync<JsonElement>(path);
            Assert.Equal(1, seen.GetArrayLength());
            Assert.Equal(seen.GetRawText(), (await memberBrowser.GetJsonAsync<JsonElement>(path)).GetRawText());
            Assert.Equal(0, (await strangerBrowser.GetJsonAsync<JsonElement>(path)).GetArrayLength());
        }

        var field = (await memberBrowser.GetJsonAsync<JsonElement>("~/fields"))[0].GetProperty("id").GetGuid();
        using (var response = await strangerBrowser.PostAsync($"~/fields/{field}/trash", null))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        // What a member does concerns the whole farm, and the log names the member, not the device's uploads.
        using (var response = await memberBrowser.PostAsync($"~/fields/{field}/trash", null))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal(1, (await ownerBrowser.GetJsonAsync<JsonElement>("~/trash")).GetArrayLength());
        await using var scope = factory.Services.CreateAsyncScope();
        var activities = await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Activities
            .Where(activity => activity.FarmId == device.FarmId).ToListAsync(Cancellation);
        Assert.Equal(member.Id, Assert.Single(activities, activity => activity.Kind == ActivityKind.Deletion).UserId);
        Assert.Null(Assert.Single(activities, activity => activity.Kind == ActivityKind.Upload).UserId);
    }

    /// <summary>
    /// Goes through every address of the web API that needs a login, so that a new one without the check of the farm fails. A farm
    /// of others and one that does not exist give the same answer.
    /// </summary>
    [Fact]
    [Requirement("FRM-01")]
    [Requirement("ACC-08")]
    public async Task A_stranger_gets_the_same_answer_for_a_farm_of_others_and_for_none()
    {
        var (owner, _, device) = await FarmWithTwoMembersAsync();
        using var tractor = factory.CreateClient(device);
        await AgShareUploads.FullUploadAsync(tractor, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("North"));
        using var ownerBrowser = await factory.CreateLoggedInClientAsync(owner);
        var field = (await ownerBrowser.GetJsonAsync<JsonElement>("~/fields"))[0].GetProperty("id").GetGuid();
        using var stranger = await factory.CreateLoggedInClientAsync(await factory.AddUserAsync());
        var strangersFarm = await stranger.FirstFarmAsync();

        var asked = 0;
        foreach (var endpoint in factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            var path = "/" + endpoint.RoutePattern.RawText!.TrimStart('/');
            if (!path.StartsWith("/app/api/", StringComparison.Ordinal) || endpoint.Metadata.GetMetadata<IAuthorizeData>() is null)
            {
                continue;
            }

            if (!path.StartsWith("/app/api/farms/{farmId:guid}/", StringComparison.Ordinal))
            {
                // Nothing here is about one farm. Joining one is decided by the token of the invitation, not by its address.
                Assert.Matches("^/app/api/(account/.*|admin/.*|farms|attention|invitation/join)$", path);
                continue;
            }

            var method = new HttpMethod(endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods[0]);
            async Task<(HttpStatusCode, string)> AskAsync(Guid farmId)
            {
                var address = Parameter().Replace(path.Replace("{farmId:guid}", $"{farmId}", StringComparison.Ordinal), match => match.Value switch
                {
                    "{id:guid}" => $"{(path.Contains("/devices/", StringComparison.Ordinal) ? device.DeviceId : field)}",
                    "{kind}" => "Notice",
                    _ => $"{Guid.NewGuid()}",
                });
                using var response = await stranger.SendAsync(method, address, method == HttpMethod.Get ? null : new { name = "Taken over", fields = Array.Empty<object>() });
                return (response.StatusCode, await response.Content.ReadAsStringAsync(Cancellation));
            }

            var ofOthers = await AskAsync(device.FarmId);
            Assert.True(ofOthers.Item1 == HttpStatusCode.NotFound, $"{method} {path}: {ofOthers.Item1}");
            Assert.Equal(await AskAsync(Guid.NewGuid()), ofOthers);

            // Nor does the own farm lead to them. The ids below a field are made up here; the tests of versions, conflicts and entries use real ones.
            if (path.Contains("{id:guid}", StringComparison.Ordinal))
            {
                Assert.NotInRange((int)(await AskAsync(strangersFarm)).Item1, 200, 299);
            }

            asked++;
        }

        Assert.True(asked > 20, $"Only {asked} addresses were tried.");
        Assert.Equal(1, (await ownerBrowser.GetJsonAsync<JsonElement>("~/fields")).GetArrayLength());
        Assert.Equal("Tractor", (await ownerBrowser.GetJsonAsync<JsonElement>("~/devices"))[0].GetProperty("name").GetString());
        Assert.Null(Assert.Single(await ownerBrowser.GetJsonAsync<FarmDto[]>("/app/api/farms")).Name);
    }

    [Fact]
    [Requirement("FRM-01")]
    public async Task A_person_can_create_farms_and_each_has_its_own_fields_and_devices()
    {
        var user = await factory.AddUserAsync();
        using var browser = await factory.CreateLoggedInClientAsync(user);
        var first = Assert.Single(await browser.GetJsonAsync<FarmDto[]>("/app/api/farms"));
        Assert.Null(first.Name);
        // The farms are in the order in which the person joined them.
        factory.Clock.Advance(TimeSpan.FromMinutes(1));

        FarmDto second;
        using (var response = await browser.PostAsync("/app/api/farms", new { name = "  Baker  &  Sons " }))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            second = (await response.Content.ReadFromJsonAsync<FarmDto>(WebClient.Json, Cancellation))!;
        }

        Assert.Equal(("Baker & Sons", "Owner"), (second.Name, second.Role));
        Assert.Equal([first, second], await browser.GetJsonAsync<FarmDto[]>("/app/api/farms"));

        // The same field, as AgOpenGPS identifies it, in both: a tractor that got a key of the other farm uploads it again.
        var external = Guid.NewGuid();
        foreach (var (farm, name) in new[] { (first.Id, "In the first"), (second.Id, "In the second") })
        {
            using var tractor = factory.CreateClient(await factory.AddDeviceToFarmAsync(farm, name));
            await AgShareUploads.FullUploadAsync(tractor, factory.Clock, external, AgShareUploads.Field(name));
        }

        foreach (var (farm, name) in new[] { (first.Id, "In the first"), (second.Id, "In the second") })
        {
            foreach (var list in new[] { "fields", "devices" })
            {
                var items = await browser.GetJsonAsync<JsonElement>($"/app/api/farms/{farm}/{list}");
                Assert.Equal(1, items.GetArrayLength());
                Assert.Equal(name, items[0].GetProperty("name").GetString());
            }
        }

        // A field of one farm is not found in the address of the other, though the person is a member of both.
        var field = (await browser.GetJsonAsync<JsonElement>($"/app/api/farms/{first.Id}/fields"))[0].GetProperty("id").GetGuid();
        using var mixed = await browser.GetAsync($"/app/api/farms/{second.Id}/fields/{field}");
        Assert.Equal(HttpStatusCode.NotFound, mixed.StatusCode);
    }

    /// <summary>
    /// A tractor gets a key of another farm and uploads the field it has: it starts there with a new history. What happens to it there
    /// does not affect the former farm, whose other tractor goes on as before.
    /// </summary>
    [Fact]
    [Requirement("FRM-01")]
    [Requirement("FRM-04")]
    public async Task A_device_that_moves_to_another_farm_starts_there_anew_and_leaves_the_former_farm_as_it_was()
    {
        var user = await factory.AddUserAsync();
        using var browser = await factory.CreateLoggedInClientAsync(user);
        var former = await factory.FarmOfAsync(user.Id);
        var contractor = await factory.AddUserAsync();
        var other = await factory.FarmOfAsync(contractor.Id);
        using var stays = factory.CreateClient(await factory.AddDeviceToFarmAsync(former, "Stays"));
        using var moves = factory.CreateClient(await factory.AddDeviceToFarmAsync(former, "Moves"));
        var external = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(stays, factory.Clock, external, AgShareUploads.Field("North", 100, lines: ("AB 1", 10)));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(moves, factory.Clock, external, AgShareUploads.Field("North", 120, lines: ("AB 1", 10)));
        var before = (await browser.GetJsonAsync<JsonElement>("~/fields")).GetRawText();

        // The new key. Its farm does not know the field: the list is empty, and reading it before the upload gives 404.
        using var moved = factory.CreateClient(await factory.AddDeviceToFarmAsync(other, "Moved"));
        Assert.Equal("[]", await moved.GetStringAsync("/api/fields", Cancellation));
        using (var unknown = await moved.GetAsync($"/api/fields/{external}", Cancellation))
        {
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        }

        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(moved, factory.Clock, external, AgShareUploads.Field("North", 120, lines: ("AB 1", 10)));
        await AgShareUploads.FullUploadAsync(moved, factory.Clock, external, AgShareUploads.Field("North", 150, lines: ("AB 1", 40)));
        (await moved.DeleteAsync($"/api/fields/{external}", Cancellation)).Dispose();

        Assert.Equal(before, (await browser.GetJsonAsync<JsonElement>("~/fields")).GetRawText());
        using var otherBrowser = await factory.CreateLoggedInClientAsync(contractor);
        await AgShareUploads.FullUploadAsync(moved, factory.Clock, external, AgShareUploads.Field("North", 160, lines: ("AB 1", 40)));
        var there = Assert.Single((await otherBrowser.GetJsonAsync<JsonElement>("~/fields")).EnumerateArray().ToArray()).GetProperty("id").GetGuid();
        Assert.Equal(3, await VersionsAsync(otherBrowser, there));

        // In the former farm, the other tractor downloads and changes the field. Neither is a conflict anywhere.
        (await stays.GetAsync("/api/fields", Cancellation)).Dispose();
        (await stays.GetAsync($"/api/fields/{external}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromSeconds(5));
        (await stays.GetAsync($"/api/fields/{external}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(stays, factory.Clock, external, AgShareUploads.Field("North", 120, lines: ("AB 1", 20)));
        var here = (await browser.GetJsonAsync<JsonElement>("~/fields"))[0].GetProperty("id").GetGuid();
        Assert.Equal(3, await VersionsAsync(browser, here));
        Assert.Equal(0, (await browser.GetJsonAsync<JsonElement>("~/conflicts")).GetArrayLength());
        Assert.Equal(0, (await otherBrowser.GetJsonAsync<JsonElement>("~/conflicts")).GetArrayLength());

        static async Task<int> VersionsAsync(WebClient browser, Guid field) =>
            (await browser.GetJsonAsync<JsonElement>($"~/fields/{field}")).GetProperty("history").EnumerateArray()
                .Sum(group => group.GetProperty("versions").GetArrayLength());
    }

    [Fact]
    [Requirement("FRM-01")]
    [Requirement("FRM-02")]
    public async Task Owners_rename_a_farm_and_members_do_not()
    {
        var (owner, member, device) = await FarmWithTwoMembersAsync();
        using var ownerBrowser = await factory.CreateLoggedInClientAsync(owner);
        using var memberBrowser = await factory.CreateLoggedInClientAsync(member);
        var address = $"/app/api/farms/{device.FarmId}/name";

        using (var renamed = await ownerBrowser.PutAsync(address, new { name = "Miller Farm" }))
        {
            Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        }

        using (var refused = await memberBrowser.PutAsync(address, new { name = "Other" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal("OwnerRequired", (await refused.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        }

        foreach (var name in new[] { "", " ", "a\u0007b", new string('x', 101) })
        {
            using var renamed = await ownerBrowser.PutAsync(address, new { name });
            using var created = await ownerBrowser.PostAsync("/app/api/farms", new { name });
            foreach (var refused in new[] { renamed, created })
            {
                Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
                Assert.Equal("InvalidName", (await refused.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
            }
        }

        Assert.Equal(new FarmDto(device.FarmId, "Miller Farm", "Owner"), Assert.Single(await ownerBrowser.GetJsonAsync<FarmDto[]>("/app/api/farms")));
        Assert.Equal(new FarmDto(device.FarmId, "Miller Farm", "Member"), Assert.Single(await memberBrowser.GetJsonAsync<FarmDto[]>("/app/api/farms")));
    }

    [Fact]
    [Requirement("FRM-06")]
    [Requirement("UI-03")]
    public async Task The_bell_covers_all_farms_of_the_person_and_no_others()
    {
        var user = await factory.AddUserAsync();
        using var browser = await factory.CreateLoggedInClientAsync(user);
        (await browser.PostAsync("/app/api/farms", new { name = "Baker & Sons" })).Dispose();
        var farms = await browser.GetJsonAsync<FarmDto[]>("/app/api/farms");
        var stranger = await factory.AddUserAsync();
        foreach (var farm in new[] { farms[1].Id, await factory.FarmOfAsync(stranger.Id) })
        {
            // Two fields of the same name may be the same field.
            using var tractor = factory.CreateClient(await factory.AddDeviceToFarmAsync(farm, "Tractor"));
            await AgShareUploads.FullUploadAsync(tractor, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("North"));
            await AgShareUploads.FullUploadAsync(tractor, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("North"));
        }

        var shown = (await browser.GetJsonAsync<JsonElement>("/app/api/attention")).GetProperty("farms").EnumerateArray().ToList();

        Assert.Equal(farms.Select(farm => (farm.Id, farm.Name)), shown.Select(farm => (farm.GetProperty("farmId").GetGuid(), farm.GetProperty("farmName").GetString())));
        Assert.Equal([0, 1], shown.Select(farm => farm.GetProperty("possibleDuplicates").GetArrayLength()));
    }

    /// <summary>An admin sees problems of the server in the bell, whether or not they are in a farm.</summary>
    [Fact]
    [Requirement("FRM-06")]
    public async Task Someone_without_a_farm_can_use_the_bell_and_create_a_farm()
    {
        var user = await factory.AddUserAsync();
        var own = await factory.FarmOfAsync(user.Id);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Farms.Where(farm => farm.Id == own).ExecuteDeleteAsync(Cancellation);
        }

        using var browser = await factory.CreateLoggedInClientAsync(user);
        Assert.Empty(await browser.GetJsonAsync<FarmDto[]>("/app/api/farms"));
        Assert.Equal(0, (await browser.GetJsonAsync<JsonElement>("/app/api/attention")).GetProperty("farms").GetArrayLength());

        (await browser.PostAsync("/app/api/farms", new { name = "New start" })).Dispose();

        Assert.Equal(0, (await browser.GetJsonAsync<JsonElement>("~/fields")).GetArrayLength());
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
        var field = (await browser.GetJsonAsync<JsonElement>("~/fields"))[0].GetProperty("id").GetGuid();
        (await browser.PostAsync($"~/fields/{field}/trash", null)).Dispose();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAccountStore>().DeleteAccountAsync(member.Id, Cancellation);
        }

        using var ownerBrowser = await factory.CreateLoggedInClientAsync(owner);
        Assert.Equal(1, (await ownerBrowser.GetJsonAsync<JsonElement>("~/trash")).GetArrayLength());
        Assert.Equal(1, (await ownerBrowser.GetJsonAsync<JsonElement>("~/devices")).GetArrayLength());
        Assert.Equal(2, (await ownerBrowser.GetJsonAsync<JsonElement>("~/dashboard")).GetProperty("activity").GetArrayLength());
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

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex Parameter();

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
