using System.Net;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using MailKit.Search;
using MailKit.Security;
using MimeKit;
using MimeKit.Cryptography;
using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Mail;

/// <summary>
/// <see cref="IMailTransport"/> with MailKit (D330): SMTP to send, the IMAP inbox of the reply mailbox to read. One
/// connection per call, a 30-second timeout, plain text only. The passwords go to the server and nowhere else.
/// </summary>
public sealed class MailKitTransport : IMailTransport
{
    private const int TimeoutMs = 30_000;

    /// <summary>An email up to this size is read whole; a larger one only by its headers and a small text part.</summary>
    public const int MaxWholeBytes = 1024 * 1024;

    /// <summary>The largest text part read from a larger email.</summary>
    public const int MaxTextPartBytes = 256 * 1024;

    public async Task SendAsync(MailConfig config, OutgoingMail mail, CancellationToken cancel)
    {
        if (config.SmtpHost is not { } host || config.FromAddress is not { } from) throw new InvalidOperationException("No mail server is set.");
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(config.FromName ?? "", from));
        message.To.Add(new MailboxAddress(mail.ToName ?? "", mail.To));
        if (mail.ReplyTo is not null) message.ReplyTo.Add(new MailboxAddress(config.FromName ?? "", mail.ReplyTo));
        if (mail.Automatic) message.Headers.Add("Auto-Submitted", "auto-generated");
        message.Subject = mail.Subject;
        var text = new TextPart("plain") { Text = mail.Body };
        if (mail.Attachment is { } file)
        {
            var builder = new BodyBuilder { TextBody = mail.Body };
            builder.Attachments.Add(Path.GetFileName(file.FileName), file.Data, ContentType.Parse(file.ContentType));
            message.Body = builder.ToMessageBody();
        }
        else message.Body = text;

        using var client = new SmtpClient { Timeout = TimeoutMs };
        await client.ConnectAsync(host, config.SmtpPort, Options(config.SmtpSecurity), cancel).ConfigureAwait(false);
        // No password: no sign-in, so a user name never crosses a plain connection on its own.
        if (!string.IsNullOrEmpty(config.SmtpUsername) && !string.IsNullOrEmpty(config.SmtpPassword))
            await client.AuthenticateAsync(config.SmtpUsername, config.SmtpPassword, cancel).ConfigureAwait(false);
        await client.SendAsync(message, cancel).ConfigureAwait(false);
        await client.DisconnectAsync(true, cancel).ConfigureAwait(false);
    }

    public async Task<int> ReceiveAsync(MailConfig config, int max, Action<IncomingMail> handle, CancellationToken cancel)
    {
        if (config.ImapHost is not { } host || config.ImapUsername is not { } user) throw new InvalidOperationException("No reply mailbox is set.");
        using var client = new ImapClient { Timeout = TimeoutMs };
        await client.ConnectAsync(host, config.ImapPort, Options(config.ImapSecurity), cancel).ConfigureAwait(false);
        await client.AuthenticateAsync(user, config.ImapPassword ?? "", cancel).ConfigureAwait(false);
        var inbox = client.Inbox;
        await inbox.OpenAsync(FolderAccess.ReadWrite, cancel).ConfigureAwait(false);
        var unread = (await inbox.SearchAsync(SearchQuery.NotSeen, cancel).ConfigureAwait(false)).Take(max).ToList();
        var handled = 0;
        if (unread.Count > 0)
        {
            // The sizes and structure first: a large email is never downloaded whole into memory.
            var summaries = await inbox.FetchAsync(unread, new FetchRequest(MessageSummaryItems.UniqueId | MessageSummaryItems.Size
                | MessageSummaryItems.BodyStructure | MessageSummaryItems.Envelope), cancel).ConfigureAwait(false);
            foreach (var summary in summaries.OrderBy(s => s.UniqueId.Id))
            {
                IncomingMail mail;
                try
                {
                    mail = summary.Size is { } size && size <= MaxWholeBytes
                        ? Read(await inbox.GetMessageAsync(summary.UniqueId, cancel).ConfigureAwait(false), config.VerifyingServer)
                        : await ReadLargeAsync(inbox, summary, config.VerifyingServer, cancel).ConfigureAwait(false);
                }
                catch (Exception e) when (e is FormatException or ParseException or InvalidOperationException or ImapCommandException or NotSupportedException)
                {
                    // One broken email must not stop the mailbox: it is held from its envelope and marked read.
                    mail = FromEnvelope(summary.Envelope);
                }

                handle(mail);
                await inbox.AddFlagsAsync(summary.UniqueId, MessageFlags.Seen, true, cancel).ConfigureAwait(false);
                handled++;
            }
        }

        await client.DisconnectAsync(true, cancel).ConfigureAwait(false);
        return handled;
    }

    private static IncomingMail FromEnvelope(Envelope? envelope)
    {
        var from = envelope?.From.Mailboxes.FirstOrDefault();
        var to = envelope is null ? [] : envelope.To.Mailboxes.Concat(envelope.Cc.Mailboxes).Select(m => m.Address).ToList();
        return new IncomingMail(from?.Address ?? "", string.IsNullOrWhiteSpace(from?.Name) ? null : from!.Name, to, envelope?.Subject ?? "", "", false)
            { Unreadable = true };
    }

    /// <summary>A large email: its headers, and its text part only when that part is small; else it is held without text.</summary>
    private static async Task<IncomingMail> ReadLargeAsync(IMailFolder inbox, IMessageSummary summary, string? verifyingServer, CancellationToken cancel)
    {
        var headers = await inbox.GetHeadersAsync(summary.UniqueId, cancel).ConfigureAwait(false);
        string? text = null, html = null;
        if (summary.TextBody is { Octets: <= MaxTextPartBytes } textPart
            && await inbox.GetBodyPartAsync(summary.UniqueId, textPart, cancel).ConfigureAwait(false) is TextPart t)
            text = t.Text;
        else if (summary.HtmlBody is { Octets: <= MaxTextPartBytes } htmlPart
                 && await inbox.GetBodyPartAsync(summary.UniqueId, htmlPart, cancel).ConfigureAwait(false) is TextPart h)
            html = h.Text;
        var report = summary.Body is BodyPartMultipart { ContentType.MediaSubtype: var subtype } && subtype.Equals("report", StringComparison.OrdinalIgnoreCase);
        return Read(headers, text, html, summary.Attachments.Count(), report, verifyingServer) with { TooLarge = text is null && html is null };
    }

    private static IncomingMail Read(MimeMessage message, string? verifyingServer) =>
        Read(message.Headers, message.TextBody, message.HtmlBody, message.Attachments.Count(), message.Body is MultipartReport, verifyingServer);

    public static IncomingMail Read(HeaderList headers, string? text, string? html, int attachments, bool isReport, string? verifyingServer)
    {
        var from = Mailboxes(headers, HeaderId.From).FirstOrDefault();
        var to = Mailboxes(headers, HeaderId.To).Concat(Mailboxes(headers, HeaderId.Cc)).Select(m => m.Address)
            .Concat(new[] { headers["Delivered-To"], headers["X-Original-To"] }.OfType<string>().Where(h => h.Trim().Length > 0).Select(h => h.Trim()))
            .ToList();
        var body = text ?? (html is not null ? HtmlText(html) : "");
        return new IncomingMail(from?.Address ?? "", string.IsNullOrWhiteSpace(from?.Name) ? null : from!.Name, to, headers[HeaderId.Subject]?.Trim() ?? "", body, IsAutomatic(headers, from?.Address, isReport))
        {
            MessageId = headers[HeaderId.MessageId]?.Trim() is { Length: > 0 } id ? id : null,
            SenderVerified = SenderVerified(headers, from?.Address, verifyingServer),
            Attachments = attachments
        };
    }

    /// <summary>
    /// An out-of-office, a list or a delivery failure: Auto-Submitted other than "no", Precedence bulk/junk/list, the X-Autoreply
    /// family, a list (List-Id), an empty Return-Path, a mailer-daemon or postmaster sender, or a delivery report.
    /// </summary>
    public static bool IsAutomatic(HeaderList headers, string? fromAddress, bool isReport)
    {
        static bool Has(HeaderList h, string name) => h[name] is { } v && v.Trim().Length > 0;
        return headers["Auto-Submitted"] is { } submitted && !submitted.Trim().Equals("no", StringComparison.OrdinalIgnoreCase)
               || headers["Precedence"] is { } precedence && precedence.Trim().ToLowerInvariant() is "bulk" or "junk" or "list" or "auto_reply"
               || Has(headers, "X-Autoreply") || Has(headers, "X-Autorespond")
               || Has(headers, "List-Id") || Has(headers, "List-Unsubscribe")
               || headers["Return-Path"] is { } returnPath && returnPath.Trim() == "<>"
               || fromAddress is { } a && (a.StartsWith("mailer-daemon@", StringComparison.OrdinalIgnoreCase) || a.StartsWith("postmaster@", StringComparison.OrdinalIgnoreCase))
               || isReport;
    }

    /// <summary>
    /// The first Authentication-Results header written by <paramref name="verifyingServer"/> (the reply mailbox's own server, set by
    /// an administrator) shows <c>dmarc=pass</c> for the From domain, or <c>dkim=pass</c> with a signing domain that is the From
    /// domain or its parent. A header from any other id is the sender's own text and never counts; no server set, no pass.
    /// </summary>
    public static bool SenderVerified(HeaderList headers, string? fromAddress, string? verifyingServer)
    {
        var at = fromAddress?.LastIndexOf('@') ?? -1;
        if (at < 0 || string.IsNullOrWhiteSpace(verifyingServer)) return false;
        var domain = fromAddress![(at + 1)..].Trim().TrimEnd('.').ToLowerInvariant();
        AuthenticationResults? results = null;
        foreach (var header in headers.Where(h => h.Id == HeaderId.AuthenticationResults))
        {
            if (AuthenticationResults.TryParse(header.RawValue, out var parsed)
                && string.Equals(parsed.AuthenticationServiceIdentifier?.Trim(), verifyingServer.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                results = parsed;   // the receiving server adds its header above the ones the sender wrote: the first is its own
                break;
            }
        }

        if (results is null) return false;
        foreach (var result in results.Results)
        {
            if (!string.Equals(result.Result, "pass", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(result.Method, "dmarc", StringComparison.OrdinalIgnoreCase))
            {
                var headerFrom = result.Properties.FirstOrDefault(p => p.PropertyType == "header" && p.Property == "from")?.Value;
                if (headerFrom is null || Aligned(headerFrom, domain)) return true;
            }
            else if (string.Equals(result.Method, "dkim", StringComparison.OrdinalIgnoreCase)
                     && result.Properties.Any(p => p.PropertyType == "header" && p.Property is "d" or "i" && Aligned(p.Value, domain)))
                return true;
        }

        return false;
    }

    /// <summary>The signing domain is the From domain or a parent of it (relaxed alignment); an <c>i=</c> value counts by its domain.</summary>
    private static bool Aligned(string value, string fromDomain)
    {
        var signer = value.Trim().Trim('"').TrimEnd('.').ToLowerInvariant();
        var at = signer.LastIndexOf('@');
        if (at >= 0) signer = signer[(at + 1)..];
        return signer.Length > 0 && signer.Contains('.') && (fromDomain == signer || fromDomain.EndsWith("." + signer, StringComparison.Ordinal));
    }

    private static IEnumerable<MailboxAddress> Mailboxes(HeaderList headers, HeaderId id) =>
        headers.FirstOrDefault(h => h.Id == id) is { } header && InternetAddressList.TryParse(header.RawValue, out var list) ? list.Mailboxes : [];

    /// <summary>
    /// HTML to plain text in one pass (no regular expression, so no slow pattern on a hostile email): script, style, head and
    /// comment blocks are dropped, a line break for br, /p and /div, other tags dropped; entities decoded once, at the end. Cut to
    /// <see cref="MaxTextPartBytes"/> characters first.
    /// </summary>
    public static string HtmlText(string html)
    {
        if (html.Length > MaxTextPartBytes) html = html[..MaxTextPartBytes];
        var text = new System.Text.StringBuilder(html.Length);
        var i = 0;
        while (i < html.Length)
        {
            var open = html.IndexOf('<', i);
            if (open < 0)
            {
                text.Append(html, i, html.Length - i);
                break;
            }

            text.Append(html, i, open - i);
            if (string.CompareOrdinal(html, open, "<!--", 0, 4) == 0)
            {
                var end = html.IndexOf("-->", open + 4, StringComparison.Ordinal);
                i = end < 0 ? html.Length : end + 3;
                continue;
            }

            var close = html.IndexOf('>', open + 1);
            if (close < 0) break;   // an unclosed tag: the rest is markup
            var name = TagName(html, open + 1, close);
            if (name is "script" or "style" or "head")
            {
                var end = html.IndexOf("</" + name, close + 1, StringComparison.OrdinalIgnoreCase);
                var after = end < 0 ? -1 : html.IndexOf('>', end);
                i = after < 0 ? html.Length : after + 1;
                continue;
            }

            if (name is "br" or "/p" or "/div") text.Append('\n');
            i = close + 1;
        }

        return WebUtility.HtmlDecode(text.ToString());
    }

    /// <summary>The tag's name in lower case ("br", "/p"), from just after the &lt; to before the &gt;.</summary>
    private static string TagName(string html, int start, int end)
    {
        var s = start;
        while (s < end && char.IsWhiteSpace(html[s])) s++;
        var e = s;
        if (e < end && html[e] == '/') e++;
        while (e < end && char.IsAsciiLetterOrDigit(html[e])) e++;
        return html[s..e].ToLowerInvariant();
    }

    private static SecureSocketOptions Options(string security) => security switch
    {
        MailSecurity.None => SecureSocketOptions.None,
        MailSecurity.Tls => SecureSocketOptions.SslOnConnect,
        _ => SecureSocketOptions.StartTls
    };
}