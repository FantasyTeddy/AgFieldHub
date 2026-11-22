namespace AgFieldHub.Core.Domain;

/// <summary>
/// The settings of the server that the admin changes in the admin area (ADR-0019): one row. Email, the map provider, the
/// legal pages, the log retention and the update check follow with their parts of milestone M4.
/// </summary>
public sealed class ServerSettings
{
    /// <summary>The only row.</summary>
    public int Id { get; init; } = 1;

    /// <summary>Whether anyone can sign up. By default, accounts are created by invitation only (ACC-02).</summary>
    public bool RegistrationOpen { get; set; }
}
