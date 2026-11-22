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

    /// <summary>The SMTP server that sends mail (ACC-05), or null while email is not set up.</summary>
    public string? SmtpHost { get; set; }

    public int SmtpPort { get; set; } = 587;

    public SmtpSecurity SmtpSecurity { get; set; } = SmtpSecurity.StartTls;

    /// <summary>The user name at the SMTP server, or null to send without logging in.</summary>
    public string? SmtpUser { get; set; }

    /// <summary>
    /// The password at the SMTP server, encrypted with the keys in the data folder: it must be readable to send, so it
    /// cannot be a hash (user's choice, M4). Null without a password.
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
