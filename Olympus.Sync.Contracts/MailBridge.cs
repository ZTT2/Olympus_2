using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Olympus.Sync.Contracts;

/// <summary>How the sync service connects to a mail server (MSG.20, D330): plain, STARTTLS after connecting, or TLS from the start.</summary>
public static class MailSecurity
{
    public const string None = "None", StartTls = "StartTls", Tls = "Tls";

    public static IReadOnlyList<string> All { get; } = [StartTls, Tls, None];

    public static bool IsValid(string? value) => value is None or StartTls or Tls;
}

/// <summary>
/// The mail server of the sync service as an administrator sees it (<c>GET /admin/mail</c>): the outgoing SMTP server, the one
/// IMAP mailbox replies come to, and the hourly limit. Passwords are never sent back, only whether one is stored.
/// </summary>
public sealed record MailServerSettings(
    string? SmtpHost,
    int SmtpPort,
    string SmtpSecurity,
    string? SmtpUsername,
    bool HasSmtpPassword,
    string? FromAddress,
    string? FromName,
    string? ImapHost,
    int ImapPort,
    string ImapSecurity,
    string? ImapUsername,
    bool HasImapPassword,
    string? ReplyAddress,
    int MaxPerHour,
    string? VerifyingServer = null,
    string? AllowedRecipients = null)
{
    /// <summary>Nothing is set: the app falls back to a draft in the mail app.</summary>
    public static MailServerSettings Empty { get; } = new(null, 587, MailSecurity.StartTls, null, false, null, null, null, 993, MailSecurity.Tls, null, false,
        null, MailBridge.DefaultMaxPerHour);
}

/// <summary>
/// An administrator's change to the mail server (<c>PUT /admin/mail</c>). A null password keeps the stored one; an empty one
/// removes it. The passwords stay on the service (never synced, never logged, never sent back). <see cref="VerifyingServer"/> is
/// the id the reply mailbox's own mail server writes first in its Authentication-Results (for example <c>mx.google.com</c>): only
/// that server's DMARC or DKIM pass lets a reply post without staff; without it every reply is held.
/// </summary>
public sealed record MailServerUpdate(
    string? SmtpHost,
    int SmtpPort,
    string? SmtpSecurity,
    string? SmtpUsername,
    string? SmtpPassword,
    string? FromAddress,
    string? FromName,
    string? ImapHost,
    int ImapPort,
    string? ImapSecurity,
    string? ImapUsername,
    string? ImapPassword,
    string? ReplyAddress,
    int MaxPerHour,
    string? VerifyingServer = null,
    string? AllowedRecipients = null);

/// <summary>What any staff account may know of the mail server (<c>GET /mail/status</c>): whether the service sends and reads email.</summary>
public sealed record MailStatus(bool Sends, bool Receives);

/// <summary>A notice the signed-in account routed to its email (SET.03, <c>POST /mail/notice</c>). <see cref="Key"/> sends each notice once.</summary>
public sealed record NoticeMailRequest(string? Key, string? Title, string? Text);

/// <summary>
/// An email the service did not post (<c>GET /mail/held</c>, staff only): an unknown sender, no reply code, an automatic reply or
/// a conversation that is gone. Staff post it into a conversation or discard it; a client never sees it.
/// </summary>
public sealed record HeldMailItem(long Id, DateTimeOffset ReceivedAt, string FromAddress, string? FromName, string Subject, string Body,
    string? ConversationUid, string Reason);

/// <summary>
/// Posts a held email into a conversation (<c>POST /mail/held/{id}/post</c>); null uses the one its reply code names. The service
/// refuses with <c>confirm_needed</c> until <see cref="Confirm"/> is true when the sender is not a contact of that conversation's site
/// or the conversation is not the one the reply code names: staff see where it goes before a site can read it.
/// </summary>
public sealed record HeldMailPost(string? ConversationUid, bool Confirm = false);

/// <summary>
/// The address notices go to (SET.03, <c>GET /mail/notice/address</c>): the account's profile email, and whether the account
/// confirmed it with a code sent there. Notices go only to a confirmed address.
/// </summary>
public sealed record NoticeAddress(string? Address, bool Confirmed);

/// <summary>The code from the confirmation email (<c>POST /mail/notice/address/confirm</c>).</summary>
public sealed record NoticeAddressConfirm(string? Code);

/// <summary>One line of the mail log (<c>GET /admin/mail/log</c>): each send, each email posted or held, each settings change.</summary>
public sealed record MailLogItem(DateTimeOffset At, string Kind, string? Recipient, string? ConversationUid, string Outcome, string? By);

/// <summary>Sends a test email to an address an administrator types (<c>POST /admin/mail/test</c>).</summary>
public sealed record MailTestRequest(string? To);

/// <summary>
/// The email bridge's shared rules (MSG.20, SET.03, D330): the reply code that brings a reply back to its conversation,
/// in the reply address (<c>olympus+k3m9q2x7tb@practice.example</c>) and in the subject (<c>[Olympus #k3m9q2x7tb]</c>), and the
/// cleaning of a reply's text. Pure.
/// </summary>
public static partial class MailBridge
{
    /// <summary>The value of <c>Messages.Via</c> for a message that came in by email.</summary>
    public const string ViaEmail = "Email";

    /// <summary>The kind in <c>SiteContacts.Receives</c> of a contact who gets a site's practice messages by email and may answer by email.</summary>
    public const string MessagesKind = "Messages";

    public const int DefaultMaxPerHour = 60, MaxMaxPerHour = 1000;

    /// <summary>Scheduled emails (Send later, Q34, Q80): the most one account sends in an hour, the most it keeps queued, and the part of the hourly limit all scheduled mail may use together (the rest is left to client messages and address codes).</summary>
    public const int ScheduledPerAccountPerHour = 20, MaxQueuedEmailsPerAccount = 10;

    /// <summary>The rule for who a scheduled email may go to, in words (the service applies it; the app shows it). Three ways in, nothing else.</summary>
    public const string RecipientRule = "A scheduled email goes only to (1) the address a staff account confirmed by a code in Settings, (2) an address or domain on the administrator's approved list, or (3) a site contact an administrator added or last changed.";

    /// <summary>How long an email waits when no mail server works (or the hour's limit is used up) before it is marked Failed.</summary>
    public const string WaitText = "With no working mail server the email waits, and is marked Failed after 7 days.";

    /// <summary>True when <paramref name="address"/> is on the administrator's approved list: a whole address (one per entry) or a domain written <c>@practice.org</c> or <c>practice.org</c>.</summary>
    public static bool IsListed(string address, string? list)
    {
        if (string.IsNullOrWhiteSpace(list)) return false;
        var at = address.LastIndexOf('@');
        var domain = at < 0 ? "" : address[(at + 1)..];
        foreach (var entry in list.Split([',', ';', '\n', '\r', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (entry.Contains('@') && !entry.StartsWith('@')) { if (string.Equals(entry, address, StringComparison.OrdinalIgnoreCase)) return true; }
            else if (string.Equals(entry.TrimStart('@'), domain, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    /// <summary>Notices one account may send itself in an hour.</summary>
    public const int NoticesPerAccountPerHour = 20;

    /// <summary>Confirmation codes one account may ask for in an hour; a code works for <see cref="AddressCodeMinutes"/> and <see cref="AddressCodeTries"/> tries.</summary>
    public const int AddressCodesPerAccountPerHour = 3, AddressCodeMinutes = 30, AddressCodeTries = 5, AddressCodeLength = 6;

    /// <summary>A new six-digit confirmation code for a notice address.</summary>
    public static string NewAddressCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The sender name of a held email that staff post although the sender is not a contact of the site: never its own display name.</summary>
    public static string NotContactName(string address) => $"{address.Trim()} (not a site contact)";

    /// <summary>The sender name of a held email whose sender the mail server did not verify: the address, marked, never a contact's name.</summary>
    public static string NotVerifiedName(string address) => $"{address.Trim()} (not verified)";

    /// <summary>The line added to a reply whose attachments were not brought in, or empty.</summary>
    public static string AttachmentNote(int attachments) => attachments switch
    {
        <= 0 => "",
        1 => "\n\n(1 attachment was not added. Ask the site to send it another way.)",
        _ => $"\n\n({attachments} attachments were not added. Ask the site to send them another way.)"
    };

    public const int TokenLength = 10;

    // Lower-case letters and digits without the look-alikes 0, 1, l and o: a code survives being read aloud or retyped.
    private const string Alphabet = "abcdefghijkmnpqrstuvwxyz23456789";

    /// <summary>A new random reply code.</summary>
    public static string NewToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenLength);
        var text = new StringBuilder(TokenLength);
        foreach (var b in bytes) text.Append(Alphabet[b % Alphabet.Length]);
        return text.ToString();
    }

    public static bool IsToken(string? text) => text is { Length: TokenLength } && text.All(c => Alphabet.Contains(c));

    /// <summary>"[Olympus #k3m9q2x7tb]".</summary>
    public static string SubjectTag(string token) => $"[Olympus #{token}]";

    /// <summary>The subject with its reply code at the end, once.</summary>
    public static string Subject(string subject, string token)
    {
        var plain = TagPattern().Replace(subject ?? "", "").Trim();
        return plain.Length == 0 ? SubjectTag(token) : $"{plain} {SubjectTag(token)}";
    }

    /// <summary>The reply mailbox with the code after a plus: <c>olympus+k3m9q2x7tb@practice.example</c>; null when the mailbox is not an address.</summary>
    public static string? ReplyAddress(string? mailbox, string token)
    {
        if (!IsAddress(mailbox)) return null;
        var at = mailbox!.LastIndexOf('@');
        var local = mailbox[..at];
        var plus = local.IndexOf('+');
        if (plus >= 0) local = local[..plus];
        return $"{local}+{token}{mailbox[at..]}";
    }

    /// <summary>The reply code of an incoming email: from a recipient address (<c>+code@</c>) first, else from the subject; null when none.</summary>
    public static string? FindToken(IEnumerable<string?> recipients, string? subject)
    {
        foreach (var address in recipients)
        {
            if (address is null) continue;
            var match = AddressPattern().Match(address);
            if (match.Success && IsToken(match.Groups[1].Value.ToLowerInvariant())) return match.Groups[1].Value.ToLowerInvariant();
        }

        var tag = TagPattern().Match(subject ?? "");
        return tag.Success && IsToken(tag.Groups[1].Value.ToLowerInvariant()) ? tag.Groups[1].Value.ToLowerInvariant() : null;
    }

    /// <summary>Why an administrator's mail server change can't be saved, or null. The app checks it before sending; the service again.</summary>
    public static string? UpdateProblem(MailServerUpdate update)
    {
        static bool Blank(string? text) => string.IsNullOrWhiteSpace(text);
        static bool HasLineBreak(string? text) => text is not null && (text.Contains('\r') || text.Contains('\n'));
        if (!MailSecurity.IsValid(update.SmtpSecurity ?? MailSecurity.StartTls) || !MailSecurity.IsValid(update.ImapSecurity ?? MailSecurity.Tls))
            return "Choose a connection security.";
        if (update.SmtpPort is < 1 or > 65535 || update.ImapPort is < 1 or > 65535) return "A port is a number from 1 to 65535.";
        if (update.AllowedRecipients is { Length: > 4000 }) return "The approved recipients list is too long.";
        if (update.MaxPerHour is < 1 or > MaxMaxPerHour) return $"The hourly limit is a number from 1 to {MaxMaxPerHour}.";
        if (!Blank(update.SmtpHost) && !IsAddress(update.FromAddress?.Trim())) return "Enter the From address as one email address.";
        if (!Blank(update.ReplyAddress) && !IsAddress(update.ReplyAddress!.Trim())) return "Enter the reply mailbox as one email address.";
        if (!Blank(update.ImapHost) && Blank(update.ReplyAddress)) return "Enter the reply mailbox address that the IMAP account reads.";
        if (new[] { update.SmtpHost, update.SmtpUsername, update.FromName, update.ImapHost, update.ImapUsername, update.VerifyingServer }.Any(HasLineBreak))
            return "A setting can't hold a line break.";
        return null;
    }

    /// <summary>True for one plain email address (no display name, no list).</summary>
    public static bool IsAddress(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 254 || text.Any(char.IsWhiteSpace) || text.Contains(',') || text.Contains(';')) return false;
        try
        {
            var parsed = new MailAddress(text!);
            return string.Equals(parsed.Address, text, StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(parsed.DisplayName);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>True when two addresses are the same mailbox (case and a <c>+tag</c> ignored).</summary>
    public static bool SameAddress(string? a, string? b) =>
        a is not null && b is not null && string.Equals(Mailbox(a), Mailbox(b), StringComparison.OrdinalIgnoreCase);

    private static string Mailbox(string address)
    {
        var trimmed = address.Trim();
        var at = trimmed.LastIndexOf('@');
        if (at < 0) return trimmed;
        var local = trimmed[..at];
        var plus = local.IndexOf('+');
        return (plus >= 0 ? local[..plus] : local) + trimmed[at..];
    }

    /// <summary>True when a contact's <c>Receives</c> text names <see cref="MessagesKind"/>.</summary>
    public static bool ReceivesMessages(string? receives) =>
        receives is not null && receives.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(MessagesKind, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The new part of a reply: the text above the quoted earlier message ("On … wrote:", "-----Original Message-----", "From: …",
    /// lines starting with "&gt;"), trimmed and cut to <see cref="ClientWrites.MaxBodyLength"/>. Empty when nothing is above the quote:
    /// the email is then held, so a quoted thread never goes into a conversation.
    /// </summary>
    public static string ReplyText(string? body)
    {
        var lines = (body ?? "").ReplaceLineEndings("\n").Split('\n');
        var kept = new List<string>();
        foreach (var line in lines)
        {
            var t = line.Trim();
            if (t.StartsWith('>') || QuoteHeaderPattern().IsMatch(t)) break;
            kept.Add(line.TrimEnd());
        }

        var text = string.Join("\n", kept).Trim();
        return text.Length <= ClientWrites.MaxBodyLength ? text : text[..(ClientWrites.MaxBodyLength - 1)] + "…";
    }

    /// <summary>The text of an outgoing practice message: the message, then how to answer.</summary>
    public static string MessageBody(string body, string? sender, bool canReply) =>
        body.TrimEnd() + "\n\n-- \n" + (string.IsNullOrWhiteSpace(sender) ? "" : sender.Trim() + "\n")
        + (canReply ? "Reply to this email to answer in Olympus. Keep the code in brackets in the subject." : "Sent from Olympus. Replies to this email are not read.");

    [GeneratedRegex(@"\[Olympus #([A-Za-z0-9]+)\]")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"^[^@+\s]+\+([A-Za-z0-9]+)@")]
    private static partial Regex AddressPattern();

    [GeneratedRegex(@"^(On .+wrote:|-{2,}\s*Original Message\s*-{2,}|From:\s.+|_{5,})$", RegexOptions.IgnoreCase)]
    private static partial Regex QuoteHeaderPattern();
}
