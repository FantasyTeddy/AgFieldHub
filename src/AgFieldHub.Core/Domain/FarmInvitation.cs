namespace AgFieldHub.Core.Domain;

/// <summary>
/// An invitation of an owner to join a farm (FRM-03). Its link follows the rules of <see cref="Invitation"/>: it works once, for
/// 7 days, and only its hash is stored. One address can be invited by several farms, and by an admin.
/// </summary>
public sealed class FarmInvitation
{
    /// <summary>How many invitations of a farm can be open at the same time.</summary>
    public const int MaximumOpen = 20;

    public required Guid Id { get; init; }

    public required Guid FarmId { get; init; }

    /// <summary>
    /// The address the invitation is for. A new account gets it; someone who has an account can join with that, whatever its
    /// address.
    /// </summary>
    public required string Email { get; init; }

    /// <summary>The address as <see cref="Invitation.Normalize"/> returns it: a farm invites an address once.</summary>
    public required string NormalizedEmail { get; init; }

    /// <summary>What the person joins as.</summary>
    public required FarmRole Role { get; init; }

    public required string TokenHash { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; set; }

    /// <summary>
    /// The owner who made it or its newest link. It ends when that person stops being an owner of the farm: someone who was
    /// removed could otherwise come back with it.
    /// </summary>
    public required Guid CreatedBy { get; set; }
}
