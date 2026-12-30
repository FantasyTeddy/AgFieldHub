namespace AgFieldHub.Core.Operations;

/// <summary>
/// Limits the emails about the deletion of farms (FRM-08) and accounts (ACC-09), as a deletion can be cancelled and asked for again
/// any number of times, and an account can have an address that nobody has confirmed (FRM-03).
/// </summary>
public sealed class DeletionMailLimit(TimeProvider time)
{
    /// <summary>How many times within a day the deletion of the same farm or account is told.</summary>
    public const int Maximum = 3;

    /// <summary>How many emails a user can cause within a day.</summary>
    public const int MaximumOfUser = 50;

    /// <summary>How many emails all users together can cause within a day.</summary>
    public const int MaximumOfAll = 200;

    private readonly DailyLimit _deletions = new(time, Maximum);
    private readonly DailyLimit _mails = new(time, MaximumOfUser, MaximumOfAll);

    /// <summary>Counts one more deletion of the farm or account; false if it was told too often already.</summary>
    public bool TryTell(Guid farmOrAccountId) => _deletions.TryAdd(farmOrAccountId);

    /// <summary>Counts one more email the user causes; false if there were too many already, of this user or of all.</summary>
    public bool TryAdd(Guid userId) => _mails.TryAdd(userId);
}
