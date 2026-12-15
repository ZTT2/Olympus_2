using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Mail;

/// <summary>
/// The service's mail server settings with the passwords (MSG.20, D330). Lives only in the service: read from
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
    int MaxPerHour,
    string? VerifyingServer = null,
    string? AllowedRecipients = null)
{
    public static MailConfig Empty { get; } = new(null, 587, MailSecurity.StartTls, null, null, null, null, null, 993, MailSecurity.Tls, null, null, null,
        MailBridge.DefaultMaxPerHour);

    /// <summary>An SMTP server and a From address are set: the service sends email.</summary>
    public bool Sends => !string.IsNullOrWhiteSpace(SmtpHost) && MailBridge.IsAddress(FromAddress);

    /// <summary>It sends, and an IMAP mailbox with its reply address is set: replies come back into conversations.</summary>
    public bool Receives => Sends && !string.IsNullOrWhiteSpace(ImapHost) && !string.IsNullOrWhiteSpace(ImapUsername) && MailBridge.IsAddress(ReplyAddress);

    /// <summary>The settings an administrator sees: no password, only whether one is stored.</summary>
    public MailServerSettings ToSettings() => new(SmtpHost, SmtpPort, SmtpSecurity, SmtpUsername, !string.IsNullOrEmpty(SmtpPassword), FromAddress, FromName,
        ImapHost, ImapPort, ImapSecurity, ImapUsername, !string.IsNullOrEmpty(ImapPassword), ReplyAddress, MaxPerHour, VerifyingServer, AllowedRecipients);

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
        static bool Same(string? a, string? b) => string.Equals(Clean(a), Clean(b), StringComparison.OrdinalIgnoreCase);
        var smtpSecurity = update.SmtpSecurity ?? MailSecurity.StartTls;
        var imapSecurity = update.ImapSecurity ?? MailSecurity.Tls;
        // A stored password is kept only for the same server, port, user and security: a changed server never receives it.
        var smtpPassword = update.SmtpPassword is not null ? Clean(update.SmtpPassword)
            : Same(update.SmtpHost, stored.SmtpHost) && update.SmtpPort == stored.SmtpPort && Same(update.SmtpUsername, stored.SmtpUsername)
              && smtpSecurity == stored.SmtpSecurity ? stored.SmtpPassword : null;
        var imapPassword = update.ImapPassword is not null ? Clean(update.ImapPassword)
            : Same(update.ImapHost, stored.ImapHost) && update.ImapPort == stored.ImapPort && Same(update.ImapUsername, stored.ImapUsername)
              && imapSecurity == stored.ImapSecurity ? stored.ImapPassword : null;
        if ((smtpPassword is not null && smtpSecurity == MailSecurity.None) || (imapPassword is not null && imapSecurity == MailSecurity.None))
            return (null, "A password is sent only over STARTTLS or TLS. Choose one, or remove the password.");
        return (new MailConfig(Clean(update.SmtpHost), update.SmtpPort, smtpSecurity, Clean(update.SmtpUsername), smtpPassword, Clean(update.FromAddress),
            Clean(update.FromName), Clean(update.ImapHost), update.ImapPort, imapSecurity, Clean(update.ImapUsername), imapPassword,
            Clean(update.ReplyAddress), update.MaxPerHour, Clean(update.VerifyingServer), update.AllowedRecipients is null ? stored.AllowedRecipients : Clean(update.AllowedRecipients)), null);
    }
}

/// <summary>
/// One email the service sends: to one address, plain text, with the address a reply goes to. <see cref="Automatic"/> (a notice, a
/// test, a confirmation code) carries <c>Auto-Submitted: auto-generated</c>, so an out-of-office does not answer it.
/// </summary>
public sealed record OutgoingMail(string To, string? ToName, string Subject, string Body, string? ReplyTo, bool Automatic = false, MailAttachment? Attachment = null);

/// <summary>The one file an email carries (a scheduled export, Q80): a plain file name, its content type (application/pdf or text/csv) and the bytes.</summary>
public sealed record MailAttachment(string FileName, string ContentType, byte[] Data);

/// <summary>
/// One email read from the reply mailbox: who sent it, the addresses it was sent to (where the reply code is), the subject and
/// the plain text. <see cref="IsAutomatic"/>: an out-of-office, a list or a delivery failure (Auto-Submitted, Precedence, a bounce).
/// </summary>
public sealed record IncomingMail(string FromAddress, string? FromName, IReadOnlyList<string> To, string Subject, string Body, bool IsAutomatic)
{
    /// <summary>The Message-ID header: an email read twice (marked unread again in the mailbox) is handled once.</summary>
    public string? MessageId { get; init; }

    /// <summary>
    /// The receiving mail server's Authentication-Results (the top one) shows DMARC pass, or a DKIM pass for the From domain. Only
    /// then can a reply go into a conversation without staff: the From header alone is easy to fake.
    /// </summary>
    public bool SenderVerified { get; init; }

    /// <summary>Attachments that were not read (the bridge brings in text only).</summary>
    public int Attachments { get; init; }

    /// <summary>The email is larger than the bridge reads and has no small text part: it is held without its text.</summary>
    public bool TooLarge { get; init; }

    /// <summary>The email could not be read (a broken MIME structure): it is held from its envelope, so the mailbox does not stop on it.</summary>
    public bool Unreadable { get; init; }
}

/// <summary>
/// The mail server behind the email bridge (D330): <see cref="MailKitTransport"/> in the service, a fake in the tests
/// (no test opens a network connection).
/// </summary>
public interface IMailTransport
{
    /// <summary>Sends one email by SMTP. Throws when the server refuses it or can't be reached.</summary>
    Task SendAsync(MailConfig config, OutgoingMail mail, CancellationToken cancel);

    /// <summary>
    /// Reads the unread emails of the reply mailbox, at most <paramref name="max"/>, and gives each to <paramref name="handle"/> in
    /// turn. An email is marked read only after <paramref name="handle"/> returns: when it throws, that email and the ones after
    /// it stay unread for the next pass and the exception goes to the caller. Returns the emails handled.
    /// </summary>
    Task<int> ReceiveAsync(MailConfig config, int max, Action<IncomingMail> handle, CancellationToken cancel);
}
