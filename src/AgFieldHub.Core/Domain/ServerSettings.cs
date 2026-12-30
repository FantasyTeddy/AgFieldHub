namespace AgFieldHub.Core.Domain;

/// <summary>
/// The settings of the server that the admin changes in the admin area (ADR-0019): one row. The texts of the
/// legal pages are stored on their own (<see cref="SiteText"/>).
/// </summary>
public sealed class ServerSettings
{
    /// <summary>The only row.</summary>
    public int Id { get; init; } = 1;

    /// <summary>
    /// The address people open AgFieldHub with, such as https://hub.example.com: links in mails lead there. Taken from the
    /// admin's browser at set-up, or on an earlier installation at the first visit of the admin area, and changeable there.
    /// Never taken from an anonymous request, whose Host header anyone can choose (review of M4 part 2).
    /// </summary>
    public string? ServerAddress { get; set; }

    /// <summary>
    /// The main language of the server, or null until an admin has set it up or opened the admin area. See
    /// <c>ServerLanguage</c>.
    /// </summary>
    public string? ServerLanguage { get; set; }

    /// <summary>
    /// How many days log files are kept (NFR-12): they contain IP addresses. From 1 to 30; 7 by default.
    /// </summary>
    public int LogRetentionDays { get; set; } = 7;

    /// <summary>Whether AgFieldHub asks once a day for new releases (OPS-06). On by default.</summary>
    public bool UpdateCheckEnabled { get; set; } = true;

    /// <summary>Whether anyone can sign up. By default, accounts are created by invitation only (ACC-02).</summary>
    public bool RegistrationOpen { get; set; }

    /// <summary>
    /// Whether someone without an account can create one with an invitation of an owner to a farm, while accounts are created by
    /// invitation only (ACC-02, FRM-03). On by default.
    /// </summary>
    public bool OwnersInviteNewAccounts { get; set; } = true;

    /// <summary>The SMTP server that sends mail (ACC-05), or null while email is not set up.</summary>
    public string? SmtpHost { get; set; }

    public int SmtpPort { get; set; } = 587;

    public SmtpSecurity SmtpSecurity { get; set; } = SmtpSecurity.StartTls;

    /// <summary>The user name at the SMTP server, or null to send without logging in.</summary>
    public string? SmtpUser { get; set; }

    /// <summary>
    /// The password at the SMTP server, encrypted with the keys in the data folder: it must be readable to send, so it
    /// cannot be a hash. Null without a password.
    /// </summary>
    public string? SmtpPasswordProtected { get; set; }

    /// <summary>The address that mails come from.</summary>
    public string? SenderAddress { get; set; }

    /// <summary>The name that mails come from, for example "AgFieldHub Hof Meier".</summary>
    public string? SenderName { get; set; }

    /// <summary>Whether email is set up: a server and a sender address.</summary>
    public bool EmailConfigured => SmtpHost is not null && SenderAddress is not null;
}

/// <summary>How the connection to the SMTP server is encrypted.</summary>
public enum SmtpSecurity
{
    /// <summary>Encrypted after connecting, usually on port 587.</summary>
    StartTls,

    /// <summary>Encrypted from the start, usually on port 465.</summary>
    Tls,

    /// <summary>Not encrypted; only for a mail server on the same network.</summary>
    None,
}
