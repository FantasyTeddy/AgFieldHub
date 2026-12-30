using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>
/// Deleting an account (ACC-09): locked at once, deleted for good after 7 days with all its data; cancelled until then by its
/// user at login or by an admin.
/// </summary>
[Requirement("ACC-09")]
public sealed class AccountDeletionTests : IAsyncLifetime
{
    private readonly AgFieldHubFactory _factory = new();
    private readonly FakeSmtpServer _smtp = new();
    private TestUser _adminUser = null!;
    private WebClient _admin = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _adminUser = await _factory.AddUserAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(_adminUser.Id, true, Cancellation);
        }

        _admin = await _factory.CreateLoggedInClientAsync(_adminUser);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    /// <summary>The user deletes their account, and with it their farm, which has no other member.</summary>
    private async Task<HttpResponseMessage> DeleteOwnAsync(WebClient browser, TestUser user) =>
        await browser.PostAsync("/app/api/account/deletion", new
        {
            currentPassword = AgFieldHubFactory.Password,
            farms = new[] { new { farmId = await _factory.FarmOfAsync(user.Id), delete = true } },
        });

    [Fact]
    public async Task A_user_deletes_their_account_with_the_password_and_it_is_locked_at_once()
    {
        var (user, device) = await UserWithFieldAsync();
        using var browser = await _factory.CreateLoggedInClientAsync(user);

        using var response = await DeleteOwnAsync(browser, user);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var info = (await response.Content.ReadFromJsonAsync<DeletionDto>(WebClient.Json, Cancellation))!;
        Assert.Equal(_factory.Clock.GetUtcNow() + TimeSpan.FromDays(7), info.DueAt);

        // The session has ended; logging in says when the account will be deleted; its devices are refused.
        Assert.Null((await browser.OpenAsync()).Account);
        using (var login = await browser.LoginAsync(user.Email, AgFieldHubFactory.Password))
        {
            Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
            var error = (await login.Content.ReadFromJsonAsync<ErrorDto>(WebClient.Json, Cancellation))!;
            Assert.Equal("DeletionScheduled", error.Code);
            Assert.Equal(info.DueAt, DateTimeOffset.Parse(error.Detail!, System.Globalization.CultureInfo.InvariantCulture));
        }

        using var refused = await _factory.CreateClient(device).GetAsync("/api/fields", Cancellation);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);

        // A wrong password says nothing about the deletion.
        using var wrong = await browser.LoginAsync(user.Email, "a wrong password of some length");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
    }

    [Fact]
    public async Task The_deletion_ends_the_sessions_of_the_account_in_other_browsers()
    {
        var (user, _) = await UserWithFieldAsync();
        using var otherBrowser = await _factory.CreateLoggedInClientAsync(user);

        (await _admin.PostAsync($"/app/api/admin/users/{user.Id}/deletion", null)).Dispose();

        Assert.Null((await otherBrowser.OpenAsync()).Account);
        await using var scope = _factory.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Sessions
            .AnyAsync(session => session.UserId == user.Id, Cancellation));
    }

    /// <summary>A session that is still stored, for example of a login checked at that moment, is refused too.</summary>
    [Fact]
    public async Task A_remaining_session_of_an_account_to_be_deleted_is_refused()
    {
        var (user, _) = await UserWithFieldAsync();
        using var browser = await _factory.CreateLoggedInClientAsync(user);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            // Only the account is marked, as if its sessions had not been removed yet.
            await scope.ServiceProvider.GetRequiredService<AgFieldHub.Core.Ports.IAccountStore>()
                .SetDeletionAsync(user.Id, _factory.Clock.GetUtcNow() + TimeSpan.FromDays(7), Cancellation);
        }

        Assert.Null((await browser.OpenAsync()).Account);
    }

    [Fact]
    public async Task A_wrong_password_deletes_nothing()
    {
        var (user, _) = await UserWithFieldAsync();
        using var browser = await _factory.CreateLoggedInClientAsync(user);

        using var response = await browser.PostAsync("/app/api/account/deletion", new { currentPassword = "a wrong password of some length" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("WrongPassword", (await response.Content.ReadFromJsonAsync<ErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.Equal(user.Email, (await browser.OpenAsync()).Account!.Email);
        Assert.Null((await UserAsync(user.Email)).DeletionDueAt);
    }

    [Fact]
    public async Task The_user_cancels_the_deletion_at_login_and_everything_is_as_before()
    {
        var (user, device) = await UserWithFieldAsync();
        using var browser = await _factory.CreateLoggedInClientAsync(user);
        (await DeleteOwnAsync(browser, user)).Dispose();
        await browser.OpenAsync();

        using (var wrong = await browser.PostAsync("/app/api/session", new { email = user.Email, password = "a wrong password of some length", cancelDeletion = true }))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        Assert.NotNull((await UserAsync(user.Email)).DeletionDueAt);

        using (var cancelled = await browser.PostAsync("/app/api/session", new { email = user.Email, password = AgFieldHubFactory.Password, cancelDeletion = true }))
        {
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        }

        Assert.Equal(user.Email, (await browser.OpenAsync()).Account!.Email);
        Assert.Null((await UserAsync(user.Email)).DeletionDueAt);
        using var accepted = await _factory.CreateClient(device).GetAsync("/api/fields", Cancellation);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        // Cancelled within the period, nothing is deleted after it.
        _factory.Clock.Advance(TimeSpan.FromDays(8));
        await DailyRunAsync();
        Assert.Single(await browser.GetJsonAsync<object[]>("~/fields"));
    }

    /// <summary>
    /// An account with everything an account can have: two devices, a field in conflict, a pair marked as not the same field,
    /// a field in the trash; and another account, which keeps all of its own.
    /// </summary>
    [Fact]
    public async Task After_seven_days_the_account_and_all_its_data_are_gone_and_others_stay()
    {
        var (user, first) = await UserWithFieldAsync();
        var second = await _factory.AddDeviceAsync(user.Id, "Second tractor");
        var firstClient = _factory.CreateClient(first);
        var secondClient = _factory.CreateClient(second);
        var north = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(firstClient, _factory.Clock, north, AgShareUploads.Field("North", east: 5_000));
        (await secondClient.GetAsync($"/api/fields/{north}", Cancellation)).Dispose();
        _factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(firstClient, _factory.Clock, north, AgShareUploads.Field("North", side: 120, east: 5_000));
        await AgShareUploads.PatchBoundaryAsync(secondClient, north, AgShareUploads.Field("North", side: 150, east: 5_000));
        await AgShareUploads.FullUploadAsync(firstClient, _factory.Clock, Guid.NewGuid(), AgShareUploads.Field("East", east: 10_000));
        await AgShareUploads.FullUploadAsync(firstClient, _factory.Clock, Guid.NewGuid(), AgShareUploads.Field("East copy", east: 10_050));
        var gone = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(firstClient, _factory.Clock, gone, AgShareUploads.Field("Gone", east: 20_000));
        (await firstClient.DeleteAsync($"/api/fields/{gone}", Cancellation)).Dispose();
        var (_, otherDevice) = await UserWithFieldAsync();
        using (var browser = await _factory.CreateLoggedInClientAsync(user))
        {
            var pair = Assert.Single((await browser.GetJsonAsync<DashboardDto>("~/dashboard")).PossibleDuplicates);
            (await browser.PostAsync($"~/fields/{pair.FieldId}/duplicates/{pair.OtherFieldId}/dismiss", null)).Dispose();
            Assert.NotEmpty((await browser.GetJsonAsync<DashboardDto>("~/dashboard")).Conflicts);
            (await DeleteOwnAsync(browser, user)).Dispose();
        }

        List<Guid> ownFields;
        List<string?> ownOriginals;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            ownFields = await db.Fields.Where(field => field.FarmId == first.FarmId).Select(field => field.Id).ToListAsync(Cancellation);
            ownOriginals = await db.Versions.Where(version => ownFields.Contains(version.FieldId))
                .Select(version => version.OriginalHash).ToListAsync(Cancellation);
            Assert.Equal(5, ownFields.Count);
            Assert.True(await db.Conflicts.AnyAsync(conflict => ownFields.Contains(conflict.FieldId), Cancellation));
            Assert.True(await db.DismissedDuplicates.AnyAsync(row => row.FarmId == first.FarmId, Cancellation));
            Assert.True(await db.DeviceBases.AnyAsync(deviceBase => ownFields.Contains(deviceBase.FieldId), Cancellation));
        }

        Assert.NotEmpty(ownOriginals);

        _factory.Clock.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        await DailyRunAsync();
        Assert.NotNull(await FindUserAsync(user.Email));

        _factory.Clock.Advance(TimeSpan.FromMinutes(2));
        await DailyRunAsync();

        Assert.Null(await FindUserAsync(user.Email));
        var devices = new[] { first.DeviceId, second.DeviceId };
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            Assert.False(await db.Fields.AnyAsync(field => field.FarmId == first.FarmId, Cancellation));
            Assert.False(await db.Versions.AnyAsync(version => ownFields.Contains(version.FieldId), Cancellation));
            Assert.False(await db.Receipts.AnyAsync(receipt => ownFields.Contains(receipt.FieldId) || devices.Contains(receipt.DeviceId), Cancellation));
            Assert.False(await db.DeviceBases.AnyAsync(row => ownFields.Contains(row.FieldId) || devices.Contains(row.DeviceId), Cancellation));
            Assert.False(await db.Conflicts.AnyAsync(conflict => ownFields.Contains(conflict.FieldId), Cancellation));
            Assert.False(await db.DismissedDuplicates.AnyAsync(row => row.FarmId == first.FarmId, Cancellation));
            Assert.False(await db.Activities.AnyAsync(activity => activity.FarmId == first.FarmId || activity.UserId == user.Id, Cancellation));
            Assert.False(await db.Devices.AnyAsync(device => device.FarmId == first.FarmId, Cancellation));
            Assert.False(await db.Sessions.AnyAsync(session => session.UserId == user.Id, Cancellation));
            Assert.False(await db.FarmMembers.AnyAsync(member => member.UserId == user.Id, Cancellation));
            Assert.False(await db.Farms.AnyAsync(farm => farm.Id == first.FarmId, Cancellation));

            // The other account keeps its field, and the original files still referred to stay; the rest are cleaned up.
            Assert.True(await db.Fields.AnyAsync(field => field.FarmId == otherDevice.FarmId, Cancellation));
            var originals = await db.Originals.Select(original => original.Hash).ToListAsync(Cancellation);
            var files = Directory.GetFiles(Path.Combine(_factory.DataFolderPath, "originals"), "*", SearchOption.AllDirectories);
            Assert.Equal(originals.Order(StringComparer.Ordinal), files.Select(Path.GetFileName).Order(StringComparer.Ordinal));
            Assert.NotEmpty(originals);

            // The deleted account's original files are cleaned up in the same run.
            Assert.DoesNotContain(originals, ownOriginals.Contains);
        }

        // The address is free again: an admin can invite it.
        using var invited = await _admin.PostAsync("/app/api/admin/invitations", new { email = user.Email });
        Assert.Equal(HttpStatusCode.OK, invited.StatusCode);
    }

    /// <summary>Open invitations of a deleted admin stay valid.</summary>
    [Fact]
    [Requirement("ACC-05")]
    public async Task Invitations_of_a_deleted_admin_stay_valid()
    {
        var other = await _factory.AddUserAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(other.Id, true, Cancellation);
        }

        using (var otherAdmin = await _factory.CreateLoggedInClientAsync(other))
        {
            (await otherAdmin.PostAsync("/app/api/admin/invitations", new { email = "lea@example.com" })).Dispose();
        }

        // An invitation lasts as long as a deletion takes; it outlives its admin when another admin renews it meanwhile.
        (await _admin.PostAsync($"/app/api/admin/users/{other.Id}/deletion", null)).Dispose();
        _factory.Clock.Advance(TimeSpan.FromDays(6));
        var invitation = Assert.Single(await _admin.GetJsonAsync<InvitationDto[]>("/app/api/admin/invitations"));
        string link;
        using (var renewed = await _admin.PostAsync($"/app/api/admin/invitations/{invitation.Id}/renew?send=false", null))
        {
            link = (await renewed.Content.ReadFromJsonAsync<NewInvitationDto>(WebClient.Json, Cancellation))!.Link;
        }

        _factory.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        await DailyRunAsync();
        Assert.Null(await FindUserAsync(other.Email));

        Assert.Equal("lea@example.com", Assert.Single(await _admin.GetJsonAsync<InvitationDto[]>("/app/api/admin/invitations")).Email);
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        var token = link[(link.IndexOf("#token=", StringComparison.Ordinal) + "#token=".Length)..];
        using var accepted = await visitor.PostAsync("/app/api/invitation/accept", new { name = "Ann Newcomer", token, password = "the password of the invited farmer" });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    /// <summary>
    /// An unconfirmed account stays unconfirmed: cancelling its deletion at login does not log in to an address nobody
    /// confirmed (review of M4 part 3).
    /// </summary>
    [Fact]
    [Requirement("ACC-02")]
    public async Task Cancelling_the_deletion_of_an_unconfirmed_account_does_not_log_in()
    {
        Guid id;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var creation = await scope.ServiceProvider.GetRequiredService<AgFieldHub.Core.Ports.IAccountStore>()
                .CreateAsync("squatter@example.com", AgFieldHubFactory.Password, "Ann Newcomer", isAdmin: false, Cancellation, confirmationPending: true);
            id = creation.Account!.Id;
        }

        (await _admin.PostAsync($"/app/api/admin/users/{id}/deletion", null)).Dispose();
        using var browser = _factory.CreateWebClient();
        await browser.OpenAsync();

        using var response = await browser.PostAsync(
            "/app/api/session", new { email = "squatter@example.com", password = AgFieldHubFactory.Password, cancelDeletion = true });

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "EmailNotConfirmed");
        Assert.Null((await browser.OpenAsync()).Account);
        Assert.NotNull((await UserAsync("squatter@example.com")).DeletionDueAt);
    }

    /// <summary>The password check of the deletion respects the lockout, as for the other changes (NFR-10).</summary>
    [Fact]
    [Requirement("NFR-10")]
    public async Task A_locked_account_cannot_ask_for_its_deletion()
    {
        var (user, _) = await UserWithFieldAsync();
        using var browser = await _factory.CreateLoggedInClientAsync(user);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<AgFieldHubUser>>();
            await users.SetLockoutEndDateAsync((await users.FindByIdAsync(user.Id.ToString()))!, _factory.Clock.GetUtcNow().AddMinutes(5));
        }

        using var response = await browser.PostAsync("/app/api/account/deletion", new { currentPassword = AgFieldHubFactory.Password });

        await AssertProblemAsync(response, HttpStatusCode.TooManyRequests, "TooManyAttempts");
        Assert.Null((await UserAsync(user.Email)).DeletionDueAt);
    }

    /// <summary>An account that cannot be deleted is tried again later; the others are deleted all the same.</summary>
    [Fact]
    public async Task One_account_that_cannot_be_deleted_does_not_keep_the_others()
    {
        var (stuck, _) = await UserWithFieldAsync();
        var (user, _) = await UserWithFieldAsync();
        foreach (var id in new[] { stuck.Id, user.Id })
        {
            (await _admin.PostAsync($"/app/api/admin/users/{id}/deletion", null)).Dispose();
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            // A database that refuses to delete one of them, whatever the reason.
            var sql = "CREATE TRIGGER refuse BEFORE DELETE ON AspNetUsers WHEN old.Email = '" + stuck.Email
                + "' BEGIN SELECT RAISE(ABORT, 'refused'); END";
            await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Database.ExecuteSqlRawAsync(sql, Cancellation);
        }

        _factory.Clock.Advance(TimeSpan.FromDays(8));
        await DailyRunAsync();

        Assert.Null(await FindUserAsync(user.Email));
        Assert.NotNull(await FindUserAsync(stuck.Email));
    }

    [Fact]
    public async Task An_admin_deletes_an_account_and_cancels_it_again()
    {
        var (user, _) = await UserWithFieldAsync();

        using (var response = await _admin.PostAsync($"/app/api/admin/users/{user.Id}/deletion", null))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(_factory.Clock.GetUtcNow() + TimeSpan.FromDays(7), (await AdminRowAsync(user.Email)).DeletionDueAt);
        using (var again = await _admin.PostAsync($"/app/api/admin/users/{user.Id}/deletion", null))
        {
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        }

        using (var cancel = await _admin.DeleteAsync($"/app/api/admin/users/{user.Id}/deletion"))
        {
            Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        }

        Assert.Null((await AdminRowAsync(user.Email)).DeletionDueAt);
        using var login = await _factory.CreateWebClient().LoginAsync(user.Email, AgFieldHubFactory.Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    [Requirement("ACC-03")]
    public async Task The_last_active_admin_cannot_be_deleted()
    {
        var other = await _factory.AddUserAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(other.Id, true, Cancellation);
        }

        // An admin whose deletion is scheduled no longer counts as active.
        using (var scheduled = await _admin.PostAsync($"/app/api/admin/users/{other.Id}/deletion", null))
        {
            Assert.Equal(HttpStatusCode.OK, scheduled.StatusCode);
        }

        using (var own = await _admin.PostAsync($"/app/api/admin/users/{_adminUser.Id}/deletion", null))
        {
            await AssertProblemAsync(own, HttpStatusCode.BadRequest, "OwnAccount");
        }

        var farms = (await _admin.GetJsonAsync<FarmDto[]>("/app/api/farms")).Select(farm => new { farmId = farm.Id, delete = true });
        using var last = await _admin.PostAsync("/app/api/account/deletion", new { currentPassword = AgFieldHubFactory.Password, farms });
        await AssertProblemAsync(last, HttpStatusCode.Conflict, "LastAdmin");
        Assert.Null((await UserAsync(_adminUser.Email)).DeletionDueAt);
    }

    [Fact]
    [Requirement("ACC-03")]
    public async Task Only_admins_delete_other_accounts()
    {
        var (user, _) = await UserWithFieldAsync();
        var stranger = await _factory.AddUserAsync();
        using var browser = await _factory.CreateLoggedInClientAsync(stranger);

        using (var response = await browser.PostAsync($"/app/api/admin/users/{user.Id}/deletion", null))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Null((await UserAsync(user.Email)).DeletionDueAt);
    }

    [Theory]
    [InlineData("de", "en")]
    [InlineData(null, "de")]
    [Requirement("ACC-05")]
    public async Task With_email_set_up_the_account_is_told_in_its_language_or_the_servers(string? chosen, string serverLanguage)
    {
        using (var response = await _admin.PutAsync("/app/api/admin/settings/email", new
        {
            host = "127.0.0.1",
            port = _smtp.Port,
            security = "None",
            senderAddress = "hub@example.com",
        }))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        var (user, _) = await UserWithFieldAsync();
        (await _admin.PutAsync("/app/api/admin/settings/server-language", new { language = serverLanguage })).Dispose();
        if (chosen is not null)
        {
            using var browser = await _factory.CreateLoggedInClientAsync(user);
            (await browser.PutAsync("/app/api/account/preferences", new { language = chosen, unitSystem = "Metric", colorScheme = "Auto" })).Dispose();
        }

        (await _admin.PostAsync($"/app/api/admin/users/{user.Id}/deletion", null)).Dispose();

        var mail = await MailToAsync(user.Email);
        Assert.Equal("Ihr AgFieldHub-Konto wird gelöscht", mail.Subject);
        Assert.Contains("http://localhost", mail.Text, StringComparison.Ordinal);
        Assert.Contains("Löschung abbrechen", mail.Text, StringComparison.Ordinal);
    }

    private async Task<(TestUser User, TestDevice Device)> UserWithFieldAsync()
    {
        var user = await _factory.AddUserAsync();
        var device = await _factory.AddDeviceAsync(user.Id, "Tractor");
        await AgShareUploads.FullUploadAsync(_factory.CreateClient(device), _factory.Clock, Guid.NewGuid(), AgShareUploads.Field("North of " + user.Email));
        return (user, device);
    }

    private async Task DailyRunAsync()
    {
        var service = new MaintenanceService(
            _factory.Services, _factory.Services.GetRequiredService<DataFolder>(), _factory.Clock,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MaintenanceService>.Instance);
        await service.RunAsync(Cancellation);
    }

    private async Task<AgFieldHubUser?> FindUserAsync(string email)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Users.AsNoTracking()
            .SingleOrDefaultAsync(user => user.Email == email, Cancellation);
    }

    private async Task<AgFieldHubUser> UserAsync(string email) => (await FindUserAsync(email))!;

    private async Task<AdminUserDto> AdminRowAsync(string email) =>
        Assert.Single((await _admin.GetJsonAsync<AdminUserPageDto>($"/app/api/admin/users?search={Uri.EscapeDataString(email)}")).Users);

    private async Task<ReceivedMail> MailToAsync(string address)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (_smtp.Mails.FirstOrDefault(mail => mail.To.Contains(address)) is { } mail)
            {
                return mail;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), Cancellation);
        }

        throw new InvalidOperationException($"No mail to {address} arrived.");
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    private sealed record DeletionDto(DateTimeOffset DueAt);

    private sealed record PairDto(Guid FieldId, Guid OtherFieldId);

    private sealed record InvitationDto(Guid Id, string Email);

    private sealed record NewInvitationDto(string Link);

    private sealed record DashboardDto(PairDto[] PossibleDuplicates, object[] Conflicts);

    private sealed record ErrorDto(string Code, string? Detail);

    private sealed record AdminUserDto(Guid Id, string Email, DateTimeOffset? DeletionDueAt);

    private sealed record AdminUserPageDto(AdminUserDto[] Users);
}
