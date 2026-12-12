using System.Net;
using System.Text.RegularExpressions;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using MailKit.Search;
using MailKit.Security;
using MimeKit;
using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Mail;

/// <summary>
/// <see cref="IMailTransport"/> with MailKit (D-NEW-W6MAIL): SMTP to send, the IMAP inbox of the reply mailbox to read. One
/// connection per call, a 30-second timeout, plain text only. The passwords go to the server and nowhere else.
/// </summary>
public sealed partial class MailKitTransport : IMailTransport
{
    private const int TimeoutMs = 30_000;

    public async Task SendAsync(MailConfig config, OutgoingMail mail, CancellationToken cancel)
    {
        if (config.SmtpHost is not { } host || config.FromAddress is not { } from) throw new InvalidOperationException("No mail server is set.");
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(config.FromName ?? "", from));
        message.To.Add(new MailboxAddress(mail.ToName ?? "", mail.To));
        if (mail.ReplyTo is not null) message.ReplyTo.Add(new MailboxAddress(config.FromName ?? "", mail.ReplyTo));
        message.Subject = mail.Subject;
        message.Body = new TextPart("plain") { Text = mail.Body };

        using var client = new SmtpClient { Timeout = TimeoutMs };
        await client.ConnectAsync(host, config.SmtpPort, Options(config.SmtpSecurity), cancel).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(config.SmtpUsername))
            await client.AuthenticateAsync(config.SmtpUsername, config.SmtpPassword ?? "", cancel).ConfigureAwait(false);
        await client.SendAsync(message, cancel).ConfigureAwait(false);
        await client.DisconnectAsync(true, cancel).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<IncomingMail>> FetchAsync(MailConfig config, int max, CancellationToken cancel)
    {
        if (config.ImapHost is not { } host || config.ImapUsername is not { } user) throw new InvalidOperationException("No reply mailbox is set.");
        using var client = new ImapClient { Timeout = TimeoutMs };
        await client.ConnectAsync(host, config.ImapPort, Options(config.ImapSecurity), cancel).ConfigureAwait(false);
        await client.AuthenticateAsync(user, config.ImapPassword ?? "", cancel).ConfigureAwait(false);
        var inbox = client.Inbox;
        await inbox.OpenAsync(FolderAccess.ReadWrite, cancel).ConfigureAwait(false);
        var unread = await inbox.SearchAsync(SearchQuery.NotSeen, cancel).ConfigureAwait(false);
        var mails = new List<IncomingMail>();
        foreach (var uid in unread.Take(max))
        {
            var message = await inbox.GetMessageAsync(uid, cancel).ConfigureAwait(false);
            await inbox.AddFlagsAsync(uid, MessageFlags.Seen, true, cancel).ConfigureAwait(false);
            mails.Add(Read(message));
        }

        await client.DisconnectAsync(true, cancel).ConfigureAwait(false);
        return mails;
    }

    private static IncomingMail Read(MimeMessage message)
    {
        var from = message.From.Mailboxes.FirstOrDefault();
        var to = message.To.Mailboxes.Concat(message.Cc.Mailboxes).Select(m => m.Address)
            .Concat(new[] { message.Headers["Delivered-To"], message.Headers["X-Original-To"] }.OfType<string>().Where(h => h.Trim().Length > 0))
            .ToList();
        var auto = message.Headers["Auto-Submitted"] is { } submitted && !submitted.Trim().Equals("no", StringComparison.OrdinalIgnoreCase)
                   || from?.Address is { } a && (a.StartsWith("mailer-daemon@", StringComparison.OrdinalIgnoreCase) || a.StartsWith("postmaster@", StringComparison.OrdinalIgnoreCase))
                   || message.Body is MultipartReport;
        var body = message.TextBody ?? (message.HtmlBody is { } html ? WebUtility.HtmlDecode(TagPattern().Replace(BreakPattern().Replace(html, "\n"), "")) : "");
        return new IncomingMail(from?.Address ?? "", string.IsNullOrWhiteSpace(from?.Name) ? null : from!.Name, to, message.Subject ?? "", body, auto);
    }

    private static SecureSocketOptions Options(string security) => security switch
    {
        MailSecurity.None => SecureSocketOptions.None,
        MailSecurity.Tls => SecureSocketOptions.SslOnConnect,
        _ => SecureSocketOptions.StartTls
    };

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"<\s*(br|/p|/div)\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex BreakPattern();
}
