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
