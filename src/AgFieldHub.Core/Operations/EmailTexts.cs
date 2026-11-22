using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// The texts of the mails, in English and German like the web interface (ADR-0010). Each mail is a record of both
/// languages, so that a missing translation does not compile (LANG-02).
/// </summary>
public static class EmailTexts
{
    private sealed record Text(string Subject, string Body);

    private sealed record Translated(Text English, Text German)
    {
        public Text In(string? language) => language == Languages.German ? German : English;
    }

    private static readonly Translated Test = new(
        new("AgFieldHub test email", "This email confirms that AgFieldHub at {server} can send email.\n\nNothing else needs to be done."),
        new("Test-E-Mail von AgFieldHub", "Diese E-Mail bestätigt, dass AgFieldHub unter {server} E-Mails versenden kann.\n\nSonst ist nichts zu tun."));

    private static readonly Translated Invitation = new(
        new(
            "Your invitation to AgFieldHub",
            "{inviter} invites you to AgFieldHub at {server}, where your field boundaries and guidance lines are kept and shared between your AgOpenGPS devices.\n\nOpen this link to create your account with the address {email}:\n\n{link}\n\nThe link works once, until {expires}."),
        new(
            "Ihre Einladung zu AgFieldHub",
            "{inviter} lädt Sie zu AgFieldHub unter {server} ein. Dort werden Ihre Feldgrenzen und Führungslinien aufbewahrt und zwischen Ihren AgOpenGPS-Geräten ausgetauscht.\n\nÖffnen Sie diesen Link, um Ihr Konto mit der Adresse {email} zu erstellen:\n\n{link}\n\nDer Link funktioniert einmal, bis {expires}."));

    private static readonly Translated PasswordReset = new(
        new(
            "Set a new AgFieldHub password",
            "Open this link to set a new password for your AgFieldHub account {email} at {server}:\n\n{link}\n\nThe link works once, until {expires}. If you did not ask for it, you can ignore this email; your password stays as it is."),
        new(
            "Neues Passwort für AgFieldHub",
            "Öffnen Sie diesen Link, um ein neues Passwort für Ihr AgFieldHub-Konto {email} unter {server} festzulegen:\n\n{link}\n\nDer Link funktioniert einmal, bis {expires}. Wenn Sie ihn nicht angefordert haben, können Sie diese E-Mail ignorieren; Ihr Passwort bleibt, wie es ist."));

    /// <summary>An invitation (ACC-05), in the language of the inviting admin: the invited person has none yet.</summary>
    public static EmailMessage InvitationMail(
        string to, string inviter, string server, string link, DateTimeOffset expires, TimeZoneInfo timeZone, string? language) =>
        Compose(Invitation, to, language, ("inviter", inviter), ("server", server), ("email", to), ("link", link),
            ("expires", FormatTime(expires, timeZone, language)));

    /// <summary>A password reset link (ACC-05).</summary>
    public static EmailMessage PasswordResetMail(
        string to, string server, string link, DateTimeOffset expires, TimeZoneInfo timeZone, string? language) =>
        Compose(PasswordReset, to, language, ("server", server), ("email", to), ("link", link),
            ("expires", FormatTime(expires, timeZone, language)));

    /// <summary>A time as people of the language write it, in the server's time zone, for example "29 November 2026, 07:50".</summary>
    private static string FormatTime(DateTimeOffset time, TimeZoneInfo timeZone, string? language)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo(language == Languages.German ? "de-CH" : "en-GB");
        var local = TimeZoneInfo.ConvertTime(time, timeZone);
        return local.ToString(language == Languages.German ? "d. MMMM yyyy, HH:mm" : "d MMMM yyyy, HH:mm", culture);
    }

    /// <summary>The test mail of the admin area.</summary>
    public static EmailMessage TestMail(string to, string server, string? language) =>
        Compose(Test, to, language, ("server", server));

    private static EmailMessage Compose(Translated texts, string to, string? language, params (string Name, string Value)[] values)
    {
        var text = texts.In(language);
        var body = text.Body;
        var subject = text.Subject;
        foreach (var (name, value) in values)
        {
            body = body.Replace("{" + name + "}", value, StringComparison.Ordinal);
            subject = subject.Replace("{" + name + "}", value, StringComparison.Ordinal);
        }

        return new EmailMessage(to, subject, body + "\n\n-- \nAgFieldHub");
    }
}
