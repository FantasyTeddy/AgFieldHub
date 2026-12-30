using System.Text.RegularExpressions;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// The texts of the mails, in English and German like the web interface (ADR-0010). Each mail is a record of both
/// languages, so that a missing translation does not compile (LANG-02).
/// </summary>
public static partial class EmailTexts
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

    private static readonly Translated FarmInvitation = new(
        new(
            "{inviter} invites you to {farm}",
            "{inviter} invites you to the farm “{farm}” in AgFieldHub at {server}. The members of a farm share its field boundaries and guidance lines.\n\nOpen this link to join, with your account or a new one:\n\n{link}\n\nThe link works once, until {expires}."),
        new(
            "{inviter} lädt Sie zu {farm} ein",
            "{inviter} lädt Sie zum Betrieb „{farm}“ in AgFieldHub unter {server} ein. Die Mitglieder eines Betriebs teilen dessen Feldgrenzen und Führungslinien.\n\nÖffnen Sie diesen Link, um beizutreten, mit Ihrem Konto oder einem neuen:\n\n{link}\n\nDer Link funktioniert einmal, bis {expires}."));

    private static readonly Translated PasswordReset = new(
        new(
            "Set a new AgFieldHub password",
            "Open this link to set a new password for your AgFieldHub account {email} at {server}:\n\n{link}\n\nThe link works once, until {expires}. If you did not ask for it, you can ignore this email; your password stays as it is."),
        new(
            "Neues Passwort für AgFieldHub",
            "Öffnen Sie diesen Link, um ein neues Passwort für Ihr AgFieldHub-Konto {email} unter {server} festzulegen:\n\n{link}\n\nDer Link funktioniert einmal, bis {expires}. Wenn Sie ihn nicht angefordert haben, können Sie diese E-Mail ignorieren; Ihr Passwort bleibt, wie es ist."));

    private static readonly Translated Confirmation = new(
        new(
            "Confirm your AgFieldHub account",
            "An account with the address {email} was created at AgFieldHub at {server}. Open this link to confirm the address and use the account:\n\n{link}\n\nThe link works until {expires}. If you did not create the account, you can ignore this email; without the confirmation, the account cannot be used."),
        new(
            "Bestätigen Sie Ihr AgFieldHub-Konto",
            "Bei AgFieldHub unter {server} wurde ein Konto mit der Adresse {email} erstellt. Öffnen Sie diesen Link, um die Adresse zu bestätigen und das Konto zu nutzen:\n\n{link}\n\nDer Link funktioniert bis {expires}. Wenn Sie das Konto nicht erstellt haben, können Sie diese E-Mail ignorieren; ohne Bestätigung kann das Konto nicht genutzt werden."));

    private static readonly Translated EmailChange = new(
        new(
            "Confirm your new email address for AgFieldHub",
            "The address of the AgFieldHub account {old} at {server} is to be changed to {email}. Open this link and enter the password of the account to change it:\n\n{link}\n\nThe link works once, until {expires}. Until then, the account keeps its present address. If you did not ask for this, you can ignore this email."),
        new(
            "Bestätigen Sie Ihre neue E-Mail-Adresse für AgFieldHub",
            "Die Adresse des AgFieldHub-Kontos {old} unter {server} soll auf {email} geändert werden. Öffnen Sie diesen Link und geben Sie das Passwort des Kontos ein, um sie zu ändern:\n\n{link}\n\nDer Link funktioniert einmal, bis {expires}. Bis dahin behält das Konto seine bisherige Adresse. Wenn Sie das nicht angefordert haben, können Sie diese E-Mail ignorieren."));

    /// <summary>The confirmation of a new address of an account (UI-09), sent to the new address.</summary>
    public static EmailMessage EmailChangeMail(
        string to, string old, string server, string link, DateTimeOffset expires, TimeZoneInfo timeZone, string? language) =>
        Compose(EmailChange, to, language, ("old", old), ("server", server), ("email", to), ("link", link),
            ("expires", FormatTime(expires, timeZone, language)));

    private static readonly Translated EmailChanged = new(
        new(
            "The email address of your AgFieldHub account was changed",
            "The address of your AgFieldHub account at {server} was changed from {old} to {email}. From now on, you log in with the new address, and emails about the account go there.\n\nIf you did not change it, contact the person who runs the server."),
        new(
            "Die E-Mail-Adresse Ihres AgFieldHub-Kontos wurde geändert",
            "Die Adresse Ihres AgFieldHub-Kontos unter {server} wurde von {old} auf {email} geändert. Ab jetzt melden Sie sich mit der neuen Adresse an, und E-Mails zum Konto gehen dorthin.\n\nWenn Sie sie nicht geändert haben, wenden Sie sich an die Person, die den Server betreibt."));

    /// <summary>The address of an account was changed (UI-09), sent to the old address.</summary>
    public static EmailMessage EmailChangedMail(string old, string email, string server, string? language) =>
        Compose(EmailChanged, old, language, ("old", old), ("server", server), ("email", email));

    private static readonly Translated Deletion = new(
        new(
            "Your AgFieldHub account will be deleted",
            "Your account {email} at AgFieldHub at {server} will be deleted on {due}{farms}. Until then it is locked.\n\nTo keep it, log in at {server} before then with your password and choose \"Cancel the deletion and log in\", or ask the person who runs the server.\n\nData in backups disappears as old backups are deleted."),
        new(
            "Ihr AgFieldHub-Konto wird gelöscht",
            "Ihr Konto {email} bei AgFieldHub unter {server} wird am {due} gelöscht{farms}. Bis dahin ist es gesperrt.\n\nUm es zu behalten, melden Sie sich vorher unter {server} mit Ihrem Passwort an und wählen „Löschung abbrechen und anmelden“, oder wenden Sie sich an die Person, die den Server betreibt.\n\nDaten in Sicherungen verschwinden, wenn alte Sicherungen gelöscht werden."));

    /// <summary>
    /// The deletion of an account was asked for (ACC-09): when it happens, which farms are deleted with it, and how to keep them.
    /// </summary>
    public static EmailMessage DeletionMail(
        string to, string server, DateTimeOffset due, IReadOnlyList<string?> farms, TimeZoneInfo timeZone, string? language)
    {
        var names = farms.Select(name => FarmName(name, language)).ToList();
        var german = language == Languages.German;
        var with = names.Count switch
        {
            0 => string.Empty,
            1 => german ? $", zusammen mit dem Betrieb „{names[0]}“" : $", together with the farm “{names[0]}”",
            _ => (german ? ", zusammen mit diesen Betrieben: " : ", together with these farms: ") + string.Join(", ", names),
        };
        return Compose(Deletion, to, language, ("server", server), ("email", to), ("due", FormatTime(due, timeZone, language)), ("farms", with));
    }

    private static readonly Translated FarmDeleted = new(
        new(
            "{farm} will be deleted",
            "{person} has deleted the farm “{farm}” in AgFieldHub at {server}.\n\nThe farm is locked. It will be deleted for good on {due}, with all its fields, versions and devices. Until then, its devices cannot synchronize.\n\nUntil then, an owner of the farm can cancel the deletion:\n\n{link}"),
        new(
            "{farm} wird gelöscht",
            "{person} hat den Betrieb „{farm}“ in AgFieldHub unter {server} gelöscht.\n\nDer Betrieb ist gesperrt. Er wird am {due} endgültig gelöscht, mit allen Feldern, Versionen und Geräten. Bis dahin können seine Geräte nicht synchronisieren.\n\nBis dahin kann ein Besitzer des Betriebs die Löschung abbrechen:\n\n{link}"));

    /// <summary>An owner deleted a farm (FRM-08), sent to its other members.</summary>
    public static EmailMessage FarmDeletedMail(
        string to, string person, string? farm, string server, string link, DateTimeOffset due, TimeZoneInfo timeZone, string? language) =>
        Compose(FarmDeleted, to, language, ("person", WithoutLinks(person)), ("farm", FarmName(farm, language)), ("server", server),
            ("link", link), ("due", FormatDate(due, timeZone, language)));

    /// <summary>The name of a farm in a mail; one without a name is called as in the web interface.</summary>
    private static string FarmName(string? name, string? language) =>
        name is null ? (language == Languages.German ? "Mein Betrieb" : "My farm") : WithoutLinks(name);

    private static readonly Translated AccountExists = new(
        new(
            "Your AgFieldHub account",
            "Someone tried to create an account at AgFieldHub at {server} with your address {email}. You already have an account there.\n\nIf that was you, log in at {server}. If you do not know your password any more, use \"Forgot your password?\" on the login page.\n\nIf it was not you, you can ignore this email; nothing has changed."),
        new(
            "Ihr AgFieldHub-Konto",
            "Jemand wollte bei AgFieldHub unter {server} ein Konto mit Ihrer Adresse {email} erstellen. Sie haben dort bereits ein Konto.\n\nFalls Sie das waren, melden Sie sich unter {server} an. Wenn Sie Ihr Passwort nicht mehr wissen, nutzen Sie „Passwort vergessen?“ auf der Anmeldeseite.\n\nFalls nicht, können Sie diese E-Mail ignorieren; es hat sich nichts geändert."));

    /// <summary>
    /// A sign-up with an address that has an account (ACC-02): its owner is told instead of the visitor, so that sign-up does
    /// not show which addresses have an account.
    /// </summary>
    public static EmailMessage AccountExistsMail(string to, string server, string? language) =>
        Compose(AccountExists, to, language, ("server", server), ("email", to));

    /// <summary>The confirmation of a signed-up address (ACC-02), in the language of the sign-up page.</summary>
    public static EmailMessage ConfirmationMail(
        string to, string server, string link, DateTimeOffset expires, TimeZoneInfo timeZone, string? language) =>
        Compose(Confirmation, to, language, ("server", server), ("email", to), ("link", link),
            ("expires", FormatTime(expires, timeZone, language)));

    /// <summary>An invitation (ACC-05), in the language of the inviting admin: the invited person has none yet.</summary>
    public static EmailMessage InvitationMail(
        string to, string inviter, string server, string link, DateTimeOffset expires, TimeZoneInfo timeZone, string? language) =>
        Compose(Invitation, to, language, ("inviter", inviter), ("server", server), ("email", to), ("link", link),
            ("expires", FormatTime(expires, timeZone, language)));

    /// <summary>
    /// An invitation to a farm (FRM-03). Any owner can have it sent to any address, so the names in it must not become links.
    /// </summary>
    public static EmailMessage FarmInvitationMail(
        string to, string inviter, string farm, string server, string link, DateTimeOffset expires, TimeZoneInfo timeZone, string? language) =>
        Compose(FarmInvitation, to, language, ("inviter", WithoutLinks(inviter)), ("farm", WithoutLinks(farm)), ("server", server),
            ("link", link), ("expires", FormatTime(expires, timeZone, language)));

    /// <summary>
    /// A name that mail programs do not show as a link: "evil.example" and "https://evil.example" need the dot or colon directly
    /// before what follows.
    /// </summary>
    private static string WithoutLinks(string name) => LinkCharacter().Replace(name, "$0 ");

    [GeneratedRegex(@"[.:。．｡](?=\S)|/(?=/)")]
    private static partial Regex LinkCharacter();

    /// <summary>A password reset link (ACC-05).</summary>
    public static EmailMessage PasswordResetMail(
        string to, string server, string link, DateTimeOffset expires, TimeZoneInfo timeZone, string? language) =>
        Compose(PasswordReset, to, language, ("server", server), ("email", to), ("link", link),
            ("expires", FormatTime(expires, timeZone, language)));

    /// <summary>A time as people of the language write it, in the server's time zone, for example "29 November 2026, 07:50".</summary>
    private static string FormatTime(DateTimeOffset time, TimeZoneInfo timeZone, string? language) =>
        Format(time, timeZone, language, ", HH:mm");

    /// <summary>The day only, for example "29 November 2026".</summary>
    private static string FormatDate(DateTimeOffset time, TimeZoneInfo timeZone, string? language) =>
        Format(time, timeZone, language, string.Empty);

    private static string Format(DateTimeOffset time, TimeZoneInfo timeZone, string? language, string hours)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo(language == Languages.German ? "de-DE" : "en-GB");
        var local = TimeZoneInfo.ConvertTime(time, timeZone);
        return local.ToString((language == Languages.German ? "d. MMMM yyyy" : "d MMMM yyyy") + hours, culture);
    }

    /// <summary>The test mail of the admin area.</summary>
    public static EmailMessage TestMail(string to, string server, string? language) =>
        Compose(Test, to, language, ("server", server));

    private static EmailMessage Compose(Translated texts, string to, string? language, params (string Name, string Value)[] values)
    {
        // In one pass, so that a name with "{link}" in it stays as it is.
        var byName = values.ToDictionary(value => value.Name, value => value.Value, StringComparer.Ordinal);
        string Fill(string text) => Placeholder().Replace(text, match => byName[match.Groups[1].Value]);
        var text = texts.In(language);
        return new EmailMessage(to, Fill(text.Subject), Fill(text.Body) + "\n\n-- \nAgFieldHub");
    }

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Placeholder();
}
