using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>What owners and members of a farm may do (FRM-02), and how someone stops being a member (FRM-04).</summary>
public sealed partial class FarmMemberTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    /// <summary>What only owners may do. Everything else in a farm is open to members.</summary>
    private static readonly string[] ForOwners =
    [
        "PUT name",
        "POST deletion",
        "DELETE deletion",
        "PUT members/{userId:guid}/role",
        "GET invitations",
        "POST invitations",
        "POST invitations/{id:guid}/renew",
        "DELETE invitations/{id:guid}",
        "POST devices",
        "PUT devices/{id:guid}/name",
        "POST devices/{id:guid}/revoke",
        "POST devices/{id:guid}/key",
        "DELETE devices/{id:guid}",
        "DELETE fields/{id:guid}",
        "POST trash/empty",
    ];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>Goes through every address of a farm, so that a new one has to be decided here.</summary>
    [Fact]
    [Requirement("FRM-02")]
    public async Task Members_are_refused_exactly_what_only_owners_may_do()
    {
        var farm = await CreateFarmAsync();
        const string start = "/app/api/farms/{farmId:guid}/";
        var refused = new List<string>();
        var asked = 0;
        foreach (var endpoint in factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            var path = "/" + endpoint.RoutePattern.RawText!.TrimStart('/');
            if (!path.StartsWith(start, StringComparison.Ordinal))
            {
                continue;
            }

            var method = new HttpMethod(endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods[0]);
            // The ids do not exist, so that no request changes anything.
            var address = Parameter().Replace(
                path.Replace("{farmId:guid}", $"{farm.Id}", StringComparison.Ordinal),
                match => match.Value == "{kind}" ? "Notice" : $"{Guid.NewGuid()}");
            async Task<(HttpStatusCode Status, string Body)> AskAsync(WebClient browser)
            {
                using var response = await browser.SendAsync(method, address, method == HttpMethod.Get ? null : new { name = "" });
                return (response.StatusCode, await response.Content.ReadAsStringAsync(Cancellation));
            }

            var member = await AskAsync(farm.MemberBrowser);
            var owner = await AskAsync(farm.OwnerBrowser);
            Assert.True(owner.Status != HttpStatusCode.Forbidden, $"{method} {path} refuses an owner");
            if (member.Status == HttpStatusCode.Forbidden && member.Body.Contains("OwnerRequired", StringComparison.Ordinal))
            {
                refused.Add($"{method} {path[start.Length..].TrimEnd('/')}");
            }
            else
            {
                Assert.Equal(owner.Status, member.Status);
            }

            asked++;
        }

        // Removing others is refused too, but not to leave: the address is the same.
        Assert.Equal(ForOwners.Append("DELETE members/{userId:guid}").Order(StringComparer.Ordinal), refused.Order(StringComparer.Ordinal));
        Assert.True(asked > 20, $"Only {asked} addresses were tried.");
    }

    [Fact]
    [Requirement("FRM-02")]
    [Requirement("DEL-03")]
    public async Task A_member_trashes_and_restores_fields_and_an_owner_deletes_them_permanently()
    {
        var farm = await CreateFarmAsync();
        var field = (await farm.MemberBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/fields"))[0].GetProperty("id").GetGuid();
        async Task<DateTimeOffset> TrashAsync()
        {
            await ExpectAsync(HttpStatusCode.NoContent, farm.MemberBrowser.PostAsync($"{farm.Path}/fields/{field}/trash", null));
            return (await farm.MemberBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/trash"))[0].GetProperty("trashedAt").GetDateTimeOffset();
        }

        await TrashAsync();
        await ExpectAsync(HttpStatusCode.NoContent, farm.MemberBrowser.PostAsync($"{farm.Path}/fields/{field}/restore-from-trash", null));
        var seen = await TrashAsync();
        var one = $"{farm.Path}/fields/{field}?trashedAt={Uri.EscapeDataString(seen.ToString("O", System.Globalization.CultureInfo.InvariantCulture))}";
        var all = new { fields = new[] { new { id = field, trashedAt = seen } } };

        await ExpectAsync(HttpStatusCode.Forbidden, farm.MemberBrowser.DeleteAsync(one), "OwnerRequired");
        await ExpectAsync(HttpStatusCode.Forbidden, farm.MemberBrowser.PostAsync($"{farm.Path}/trash/empty", all), "OwnerRequired");
        Assert.Equal(1, (await farm.OwnerBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/trash")).GetArrayLength());

        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.DeleteAsync(one));
        Assert.Equal(0, (await farm.MemberBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/trash")).GetArrayLength());
    }

    [Fact]
    [Requirement("FRM-07")]
    [Requirement("DEL-01")]
    public async Task The_trash_says_who_deleted_a_field_last()
    {
        var farm = await CreateFarmAsync();
        var field = (await farm.OwnerBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/fields"))[0].GetProperty("id").GetGuid();
        // The owner deletes and restores it before the member deletes it.
        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.PostAsync($"{farm.Path}/fields/{field}/trash", null));
        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.PostAsync($"{farm.Path}/fields/{field}/restore-from-trash", null));
        Assert.Equal(JsonValueKind.Null, (await farm.OwnerBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/fields/{field}")).GetProperty("trashedBy").ValueKind);
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await ExpectAsync(HttpStatusCode.NoContent, farm.MemberBrowser.PostAsync($"{farm.Path}/fields/{field}/trash", null));

        foreach (var (browser, isYou) in new[] { (farm.OwnerBrowser, false), (farm.MemberBrowser, true) })
        {
            var name = (await browser.GetJsonAsync<FarmMemberDto[]>($"{farm.Path}/members")).Single(person => person.UserId == farm.Member.Id);
            foreach (var shown in new[]
            {
                (await browser.GetJsonAsync<JsonElement>($"{farm.Path}/trash"))[0],
                await browser.GetJsonAsync<JsonElement>($"{farm.Path}/fields/{field}"),
            })
            {
                Assert.Equal(name.Name ?? name.Email, shown.GetProperty("trashedBy").GetProperty("name").GetString());
                Assert.Equal(isYou, shown.GetProperty("trashedBy").GetProperty("isYou").GetBoolean());
                Assert.Equal(JsonValueKind.Null, shown.GetProperty("trashedByDeviceId").ValueKind);
            }
        }

        // A device deletes the next one: no person did it.
        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.PostAsync($"{farm.Path}/fields/{field}/restore-from-trash", null));
        (await farm.Tractor.DeleteAsync($"/api/fields/{farm.External}", Cancellation)).EnsureSuccessStatusCode();
        var byDevice = (await farm.OwnerBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/trash"))[0];
        Assert.Equal(JsonValueKind.Null, byDevice.GetProperty("trashedBy").ValueKind);
        Assert.Equal("Tractor", byDevice.GetProperty("trashedByDeviceName").GetString());
    }

    [Fact]
    [Requirement("FRM-02")]
    [Requirement("FRM-06")]
    public async Task Everyone_in_the_farm_sees_its_members()
    {
        var farm = await CreateFarmAsync();
        foreach (var (browser, you) in new[] { (farm.OwnerBrowser, farm.Owner), (farm.MemberBrowser, farm.Member) })
        {
            var members = await browser.GetJsonAsync<FarmMemberDto[]>($"{farm.Path}/members");
            Assert.Equal(
                new[] { (farm.Owner.Id, farm.Owner.Email, "Owner"), (farm.Member.Id, farm.Member.Email, "Member") }.Order(),
                members.Select(person => (person.UserId, person.Email, person.Role)).Order());
            Assert.Equal(you.Id, Assert.Single(members, person => person.IsYou).UserId);
            Assert.Equal(members.OrderBy(person => person.Name ?? person.Email, StringComparer.CurrentCulture), members);
        }
    }

    [Fact]
    [Requirement("FRM-02")]
    public async Task An_owner_changes_roles_and_the_last_owner_stays()
    {
        var farm = await CreateFarmAsync();
        var roleOf = (TestUser user) => $"{farm.Path}/members/{user.Id}/role";

        // The only owner keeps the role and the farm.
        await ExpectAsync(HttpStatusCode.Conflict, farm.OwnerBrowser.PutAsync(roleOf(farm.Owner), new { role = "Member" }), "LastOwner");
        await ExpectAsync(HttpStatusCode.Conflict, farm.OwnerBrowser.DeleteAsync($"{farm.Path}/members/{farm.Owner.Id}"), "LastOwner");
        // Setting the role someone has already changes nothing.
        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.PutAsync(roleOf(farm.Owner), new { role = "Owner" }));

        foreach (var wrong in new object[] { new { }, new { role = (string?)null }, new { role = 7 } })
        {
            await ExpectAsync(HttpStatusCode.BadRequest, farm.OwnerBrowser.PutAsync(roleOf(farm.Member), wrong));
        }

        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.PutAsync(roleOf(farm.Member), new { role = "Owner" }));
        await ExpectAsync(HttpStatusCode.Created, farm.MemberBrowser.PostAsync($"{farm.Path}/devices", new { name = "Second" }));

        // Now each can take the role from the other.
        await ExpectAsync(HttpStatusCode.NoContent, farm.MemberBrowser.PutAsync(roleOf(farm.Owner), new { role = "Member" }));
        await ExpectAsync(HttpStatusCode.Forbidden, farm.OwnerBrowser.PutAsync(roleOf(farm.Member), new { role = "Member" }), "OwnerRequired");
        Assert.Equal("Member", Assert.Single(await farm.OwnerBrowser.GetJsonAsync<FarmDto[]>("/app/api/farms"), shown => shown.Id == farm.Id).Role);
        Assert.Equal(
            "Member",
            (await farm.OwnerBrowser.GetJsonAsync<JsonElement>("/app/api/attention")).GetProperty("farms").EnumerateArray()
                .Single(shown => shown.GetProperty("farmId").GetGuid() == farm.Id).GetProperty("role").GetString());
    }

    [Fact]
    [Requirement("FRM-04")]
    public async Task Nothing_in_the_farm_changes_when_a_member_leaves_or_is_removed()
    {
        foreach (var leaves in new[] { true, false })
        {
            var farm = await CreateFarmAsync();
            var field = (await farm.MemberBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/fields"))[0].GetProperty("id").GetGuid();
            await ExpectAsync(HttpStatusCode.NoContent, farm.MemberBrowser.PostAsync($"{farm.Path}/fields/{field}/trash", null));
            async Task<string> ContentAsync()
            {
                var parts = new List<string>();
                foreach (var part in new[] { "fields", $"fields/{field}", "trash", "devices", "dashboard" })
                {
                    parts.Add((await farm.OwnerBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/{part}")).GetRawText());
                }

                return string.Join('\n', parts);
            }

            var before = await ContentAsync();
            var address = $"{farm.Path}/members/{farm.Member.Id}";
            await ExpectAsync(HttpStatusCode.NoContent, (leaves ? farm.MemberBrowser : farm.OwnerBrowser).DeleteAsync(address));

            Assert.DoesNotContain(await farm.MemberBrowser.GetJsonAsync<FarmDto[]>("/app/api/farms"), shown => shown.Id == farm.Id);
            await ExpectAsync(HttpStatusCode.NotFound, farm.MemberBrowser.GetAsync($"{farm.Path}/fields"));
            Assert.Equal(before, await ContentAsync());
            using var list = await farm.Tractor.GetAsync("/api/fields", Cancellation);
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);

            // The other tab of an owner does not know yet.
            await ExpectAsync(HttpStatusCode.NotFound, farm.OwnerBrowser.DeleteAsync(address), "NotAMember");
            await ExpectAsync(HttpStatusCode.NotFound, farm.OwnerBrowser.PutAsync($"{address}/role", new { role = "Owner" }), "NotAMember");
        }
    }

    [Fact]
    [Requirement("FRM-02")]
    public async Task Owners_of_one_farm_cannot_change_the_members_of_another()
    {
        var farm = await CreateFarmAsync();
        var other = await CreateFarmAsync();
        await ExpectAsync(HttpStatusCode.NotFound, other.OwnerBrowser.DeleteAsync($"{farm.Path}/members/{farm.Member.Id}"));
        await ExpectAsync(HttpStatusCode.NotFound, other.OwnerBrowser.DeleteAsync($"{other.Path}/members/{farm.Member.Id}"), "NotAMember");
        await ExpectAsync(
            HttpStatusCode.NotFound, other.OwnerBrowser.PutAsync($"{other.Path}/members/{farm.Member.Id}/role", new { role = "Owner" }), "NotAMember");

        var members = await farm.OwnerBrowser.GetJsonAsync<FarmMemberDto[]>($"{farm.Path}/members");
        Assert.Equal("Member", Assert.Single(members, person => person.UserId == farm.Member.Id).Role);
    }

    /// <summary>
    /// The check in front of the address has read the role before the write lock is free. Two owners who both got past it must
    /// not leave the farm without an owner.
    /// </summary>
    [Theory]
    [InlineData("each takes the role of the other")]
    [InlineData("each gives up the own role")]
    [InlineData("each removes the other")]
    [InlineData("both leave")]
    [Requirement("FRM-02")]
    public async Task Two_owners_at_the_same_time_leave_one(string what)
    {
        var farm = await CreateFarmAsync();
        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.PutAsync($"{farm.Path}/members/{farm.Member.Id}/role", new { role = "Owner" }));

        // Null: the lock refused it, because the person has just lost the right.
        async Task<MembershipChange?> ActAsync(Guid actor, Guid other)
        {
            // As the check in front of the address read it.
            var access = new FarmAccess(farm.Id, actor, FarmRole.Owner);
            await using var scope = factory.Services.CreateAsyncScope();
            var farms = scope.ServiceProvider.GetRequiredService<FarmOperations>();
            try
            {
                return what switch
                {
                    "each takes the role of the other" => await farms.SetRoleAsync(access, other, FarmRole.Member, Cancellation),
                    "each gives up the own role" => await farms.SetRoleAsync(access, actor, FarmRole.Member, Cancellation),
                    "each removes the other" => await farms.RemoveMemberAsync(access, other, Cancellation),
                    _ => await farms.RemoveMemberAsync(access, actor, Cancellation),
                };
            }
            catch (FarmAccessLostException)
            {
                return null;
            }
        }

        Task<MembershipChange?[]> both;
        using (await factory.Services.GetRequiredService<WriteLock>().AcquireAsync(Cancellation))
        {
            both = Task.WhenAll(ActAsync(farm.Owner.Id, farm.Member.Id), ActAsync(farm.Member.Id, farm.Owner.Id));
            // Without waiting for the lock, both would be done by now.
            await Task.Delay(TimeSpan.FromMilliseconds(300), Cancellation);
            Assert.False(both.IsCompleted);
        }

        var results = await both;

        Assert.Single(results, MembershipChange.Done);
        await using var check = factory.Services.CreateAsyncScope();
        var members = await check.ServiceProvider.GetRequiredService<FarmOperations>().ListMembersAsync(farm.Id, Cancellation);
        Assert.Single(members, person => person.Role == FarmRole.Owner);
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex Parameter();

    private static async Task ExpectAsync(HttpStatusCode status, Task<HttpResponseMessage> request, string? code = null)
    {
        using var response = await request;
        Assert.Equal(status, response.StatusCode);
        if (code is not null)
        {
            Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        }
    }

    /// <summary>A farm with an owner, a member, a tractor and a field.</summary>
    private async Task<TestFarm> CreateFarmAsync()
    {
        var owner = await factory.AddUserAsync();
        var member = await factory.AddUserAsync();
        var device = await factory.AddDeviceAsync(owner.Id, "Tractor");
        await factory.AddMemberAsync(device.FarmId, member.Id);
        var tractor = factory.CreateClient(device);
        var external = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(tractor, factory.Clock, external, AgShareUploads.Field("North"));
        return new TestFarm(
            device.FarmId, owner, member, await factory.CreateLoggedInClientAsync(owner), await factory.CreateLoggedInClientAsync(member), tractor, external);
    }

    /// <remarks><c>External</c> is the id of the field in AgOpenGPS.</remarks>
    private sealed record TestFarm(
        Guid Id, TestUser Owner, TestUser Member, WebClient OwnerBrowser, WebClient MemberBrowser, HttpClient Tractor, Guid External)
    {
        public string Path => $"/app/api/farms/{Id}";
    }
}
