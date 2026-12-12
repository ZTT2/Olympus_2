using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Mail;

/// <summary>
/// The service's mail server settings with the passwords (MSG.20, D-NEW-W6MAIL). Lives only in the service: read from
/// <see cref="MailSettingsStore"/>, given to <see cref="IMailTransport"/>, never sent to an app, never logged
/// (<see cref="ToString"/> names no value).
/// </summary>
public sealed record MailConfig(
    string? SmtpHost,
    int SmtpPort,
    string SmtpSecurity,
    string? SmtpUsername,
    string? SmtpPassword,
    string? FromAddress,
    string? FromName,
    string? ImapHost,
    int ImapPort,
    string ImapSecurity,
    string? ImapUsername,
    string? ImapPassword,
    string? ReplyAddress,
    int MaxPerHour)
{
    public static MailConfig Empty { get; } = new(null, 587, MailSecurity.StartTls, null, null, null, null, null, 993, MailSecurity.Tls, null, null, null,
        MailBridge.DefaultMaxPerHour);

    /// <summary>An SMTP server and a From address are set: the service sends email.</summary>
    public bool Sends => !string.IsNullOrWhiteSpace(SmtpHost) && MailBridge.IsAddress(FromAddress);

    /// <summary>It sends, and an IMAP mailbox with its reply address is set: replies come back into conversations.</summary>
    public bool Receives => Sends && !string.IsNullOrWhiteSpace(ImapHost) && !string.IsNullOrWhiteSpace(ImapUsername) && MailBridge.IsAddress(ReplyAddress);

    /// <summary>The settings an administrator sees: no password, only whether one is stored.</summary>
    public MailServerSettings ToSettings() => new(SmtpHost, SmtpPort, SmtpSecurity, SmtpUsername, !string.IsNullOrEmpty(SmtpPassword), FromAddress, FromName,
        ImapHost, ImapPort, ImapSecurity, ImapUsername, !string.IsNullOrEmpty(ImapPassword), ReplyAddress, MaxPerHour);

    /// <summary>Never the values: a record's default text would print the passwords into a log.</summary>
    public override string ToString() => $"MailConfig (sends: {Sends}, receives: {Receives})";

    /// <summary>
    /// The settings after an administrator's change, or the reason it is refused (<c>invalid_request</c>). A null password keeps
    /// the stored one; an empty one removes it.
    /// </summary>
    public static (MailConfig? Config, string? Problem) From(MailServerUpdate update, MailConfig stored)
    {
        if (MailBridge.UpdateProblem(update) is { } problem) return (null, problem);
        static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        return (new MailConfig(Clean(update.SmtpHost), update.SmtpPort, update.SmtpSecurity ?? MailSecurity.StartTls, Clean(update.SmtpUsername),
            update.SmtpPassword is null ? stored.SmtpPassword : Clean(update.SmtpPassword), Clean(update.FromAddress), Clean(update.FromName),
            Clean(update.ImapHost), update.ImapPort, update.ImapSecurity ?? MailSecurity.Tls, Clean(update.ImapUsername),
            update.ImapPassword is null ? stored.ImapPassword : Clean(update.ImapPassword), Clean(update.ReplyAddress), update.MaxPerHour), null);
    }
}

/// <summary>One email the service sends: to one address, plain text, with the address a reply goes to.</summary>
public sealed record OutgoingMail(string To, string? ToName, string Subject, string Body, string? ReplyTo);

/// <summary>
/// One email read from the reply mailbox: who sent it, the addresses it was sent to (where the reply code is), the subject and
/// the plain text. <see cref="IsAutomatic"/>: an out-of-office or a delivery failure (Auto-Submitted, a bounce).
/// </summary>
public sealed record IncomingMail(string FromAddress, string? FromName, IReadOnlyList<string> To, string Subject, string Body, bool IsAutomatic);

/// <summary>
/// The mail server behind the email bridge (D-NEW-W6MAIL): <see cref="MailKitTransport"/> in the service, a fake in the tests
/// (no test opens a network connection).
/// </summary>
public interface IMailTransport
{
    /// <summary>Sends one email by SMTP. Throws when the server refuses it or can't be reached.</summary>
    Task SendAsync(MailConfig config, OutgoingMail mail, CancellationToken cancel);

    /// <summary>The unread emails of the reply mailbox, at most <paramref name="max"/>; each one read is marked read there.</summary>
    Task<IReadOnlyList<IncomingMail>> FetchAsync(MailConfig config, int max, CancellationToken cancel);
}
