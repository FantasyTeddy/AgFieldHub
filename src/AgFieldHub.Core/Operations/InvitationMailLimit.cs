namespace AgFieldHub.Core.Operations;

/// <summary>
/// Limits how many invitations a user can have sent by email, so that nobody uses the server to send mass emails (FRM-03):
/// the number of open invitations alone does not, as an invitation can be cancelled or sent again, and anyone can create farms.
/// All users together have a limit too: with invitations, someone can create any number of accounts.
/// </summary>
public sealed class InvitationMailLimit(TimeProvider time)
{
    /// <summary>How many a user can send within a day.</summary>
    public const int Maximum = 50;

    /// <summary>How many all users together can send within a day.</summary>
    public const int MaximumOfAll = 200;

    private readonly DailyLimit _sent = new(time, Maximum, MaximumOfAll);

    /// <summary>Counts one more email of the user; false if there were too many already, of this user or of all.</summary>
    public bool TryAdd(Guid userId) => _sent.TryAdd(userId);
}
