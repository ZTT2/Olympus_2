using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>A connection security choice of the mail server card: the stored value and its label.</summary>
public sealed record MailSecurityChoice(string Value, string Label)
{
    public static IReadOnlyList<MailSecurityChoice> All { get; } =
    [
        new(MailSecurity.StartTls, "STARTTLS"),
        new(MailSecurity.Tls, "TLS"),
        new(MailSecurity.None, "None (not encrypted)")
    ];

    public static MailSecurityChoice Of(string? value) => All.FirstOrDefault(c => c.Value == value) ?? All[0];

    public override string ToString() => Label;
}

/// <summary>One line of the mail log on the mail server card.</summary>
public sealed record MailLogRow(MailLogItem Item)
{
    public string WhenText => Item.At.LocalDateTime.ToString("g", CultureInfo.CurrentCulture);

    /// <summary>"Message to rae@site.example: Sent", "Settings: Saved by Admin".</summary>
    public string Text => (Item.Recipient is { Length: > 0 } to ? $"{Item.Kind} · {to}" : Item.Kind) + $": {Item.Outcome}"
                          + (Item.By is { Length: > 0 } by ? $" ({by})" : "");
}

/// <summary>
/// Admin › Multi-user Sync › Mail server (MSG.20, SET.03, D330), administrators only: the SMTP server the sync service
/// sends with, the one IMAP mailbox replies come to, the hourly limit, a test email and the mail log. The passwords go to the
/// service once and are never read back (the boxes stay empty; leaving one empty keeps the stored password). Without a mail
/// server the app falls back to email drafts in the mail app.
/// </summary>
public sealed partial class MultiUserSyncViewModel
{
    private const string MailTitle = "Mail server";

    public IReadOnlyList<MailSecurityChoice> MailSecurityChoices => MailSecurityChoice.All;

    [ObservableProperty] private string _smtpHost = string.Empty;
    [ObservableProperty] private string _smtpPort = "587";
    [ObservableProperty] private MailSecurityChoice _smtpSecurity = MailSecurityChoice.Of(MailSecurity.StartTls);
    [ObservableProperty] private string _smtpUsername = string.Empty;

    /// <summary>Typed only to change it; empty keeps the stored password. Never kept on this computer.</summary>
    [ObservableProperty] private string _smtpPassword = string.Empty;

    [ObservableProperty] private string _fromAddress = string.Empty;
    [ObservableProperty] private string _fromName = "Olympus";
    [ObservableProperty] private string _imapHost = string.Empty;
    [ObservableProperty] private string _imapPort = "993";
    [ObservableProperty] private MailSecurityChoice _imapSecurity = MailSecurityChoice.Of(MailSecurity.Tls);
    [ObservableProperty] private string _imapUsername = string.Empty;
    [ObservableProperty] private string _imapPassword = string.Empty;
    [ObservableProperty] private string _replyAddress = string.Empty;

    /// <summary>The id the reply mailbox's mail server writes first in Authentication-Results; replies post only when it verified the sender.</summary>
    [ObservableProperty] private string _verifyingServer = string.Empty;

    /// <summary>Addresses and domains (<c>@practice.org</c>) a staff account may email scheduled lists and messages to, besides staff and site contacts; empty by default (Q34, Q80).</summary>
    [ObservableProperty] private string _allowedRecipients = string.Empty;
    [ObservableProperty] private string _mailPerHour = MailBridge.DefaultMaxPerHour.ToString(CultureInfo.InvariantCulture);

    /// <summary>"A password is stored." under a password box, or empty.</summary>
    [ObservableProperty] private string _smtpPasswordNote = string.Empty;

    [ObservableProperty] private string _imapPasswordNote = string.Empty;

    /// <summary>"Sends and receives email." / "Off: the app opens email drafts in the mail app instead."</summary>
    [ObservableProperty] private string _mailStatusText = string.Empty;

    /// <summary>What Send later and the scheduled exports do when no mail server works, and who they may write to (the service applies the same rule).</summary>
    public string MailScheduledText => MailBridge.WaitText + " " + MailBridge.RecipientRule;

    /// <summary>Why the last load, save or test failed; empty when it worked.</summary>
    [ObservableProperty] private string _mailProblem = string.Empty;

    /// <summary>The address Send Test Email writes to (the administrator's own by default).</summary>
    [ObservableProperty] private string _mailTestAddress = string.Empty;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SaveMailCommand), nameof(TurnOffMailCommand), nameof(SendTestMailCommand))]
    private bool _isMailBusy;

    public ObservableCollection<MailLogRow> MailLog { get; } = new();

    /// <summary>The card shows for an administrator on a connected, joined installation.</summary>
    public bool ShowsMailServer => IsSyncing && IsAdministrator;

    /// <summary>The mail server card's load <see cref="Load"/> started (tests wait on it).</summary>
    internal Task MailRefresh { get; private set; } = Task.CompletedTask;

    private void LoadMailIfShown()
    {
        OnPropertyChanged(nameof(ShowsMailServer));
        SaveMailCommand.NotifyCanExecuteChanged();
        TurnOffMailCommand.NotifyCanExecuteChanged();
        SendTestMailCommand.NotifyCanExecuteChanged();
        if (ShowsMailServer) MailRefresh = RefreshMailAsync();
    }

    private bool CanUseMail => ShowsMailServer && !IsMailBusy;

    [RelayCommand]
    private Task RefreshMail() => RefreshMailAsync();

    private async Task RefreshMailAsync()
    {
        if (AppSyncSetup.ContextFor(_user(), _connectionString(), _assetsRoot()) is not { } context) return;
        var client = new SyncClient(context);
        MailServerSettings? settings = null;
        IReadOnlyList<MailLogItem> log = [];
        MailProblem = await CallServiceAsync(async () =>
        {
            settings = await client.MailSettingsAsync(CancellationToken.None);
            log = await client.MailLogAsync(30, CancellationToken.None);
        }, "mail settings") ?? string.Empty;
        if (settings is null) return;
        ShowMailSettings(settings);
        MailLog.Clear();
        foreach (var item in log) MailLog.Add(new MailLogRow(item));
        if (MailTestAddress.Length == 0) MailTestAddress = _user()?.EMail ?? string.Empty;
    }

    internal void ShowMailSettings(MailServerSettings s)
    {
        SmtpHost = s.SmtpHost ?? string.Empty;
        SmtpPort = s.SmtpPort.ToString(CultureInfo.InvariantCulture);
        SmtpSecurity = MailSecurityChoice.Of(s.SmtpSecurity);
        SmtpUsername = s.SmtpUsername ?? string.Empty;
        SmtpPassword = string.Empty;
        SmtpPasswordNote = s.HasSmtpPassword ? "A password is stored. Leave the box empty to keep it." : string.Empty;
        FromAddress = s.FromAddress ?? string.Empty;
        FromName = s.FromName ?? string.Empty;
        ImapHost = s.ImapHost ?? string.Empty;
        ImapPort = s.ImapPort.ToString(CultureInfo.InvariantCulture);
        ImapSecurity = MailSecurityChoice.Of(s.ImapSecurity);
        ImapUsername = s.ImapUsername ?? string.Empty;
        ImapPassword = string.Empty;
        ImapPasswordNote = s.HasImapPassword ? "A password is stored. Leave the box empty to keep it." : string.Empty;
        ReplyAddress = s.ReplyAddress ?? string.Empty;
        VerifyingServer = s.VerifyingServer ?? string.Empty;
        AllowedRecipients = s.AllowedRecipients ?? string.Empty;
        MailPerHour = s.MaxPerHour.ToString(CultureInfo.InvariantCulture);
        var sends = !string.IsNullOrWhiteSpace(s.SmtpHost) && MailBridge.IsAddress(s.FromAddress);
        MailStatusText = !sends ? "Off: the app opens email drafts in the mail app instead."
            : !string.IsNullOrWhiteSpace(s.ImapHost) && MailBridge.IsAddress(s.ReplyAddress) ? "On: the sync service sends email and reads replies."
            : "On: the sync service sends email. Replies are not read (no reply mailbox).";
    }

    /// <summary>The form as a change for the service; null with <see cref="MailProblem"/> set when a box is wrong.</summary>
    internal MailServerUpdate? MailUpdate()
    {
        static int? Number(string text) => int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
        if (Number(SmtpPort) is not { } smtpPort || Number(ImapPort) is not { } imapPort)
        {
            MailProblem = "A port is a number from 1 to 65535.";
            return null;
        }
        if (Number(MailPerHour) is not { } perHour)
        {
            MailProblem = $"The hourly limit is a number from 1 to {MailBridge.MaxMaxPerHour}.";
            return null;
        }
        var update = new MailServerUpdate(SmtpHost, smtpPort, SmtpSecurity.Value, SmtpUsername, SmtpPassword.Length == 0 ? null : SmtpPassword, FromAddress,
            FromName, ImapHost, imapPort, ImapSecurity.Value, ImapUsername, ImapPassword.Length == 0 ? null : ImapPassword, ReplyAddress, perHour,
            VerifyingServer, AllowedRecipients);
        if (MailBridge.UpdateProblem(update) is { } problem)
        {
            MailProblem = problem;
            return null;
        }
        return update;
    }

    [RelayCommand(CanExecute = nameof(CanUseMail))]
    private async Task SaveMail()
    {
        if (MailUpdate() is not { } update || AppSyncSetup.ContextFor(_user(), _connectionString(), _assetsRoot()) is not { } context) return;
        IsMailBusy = true;
        try
        {
            MailServerSettings? saved = null;
            MailProblem = await CallServiceAsync(async () => saved = await new SyncClient(context).SaveMailSettingsAsync(update, CancellationToken.None),
                "save mail settings") ?? string.Empty;
            if (saved is null) return;
            NotifyUser(MailTitle, "The mail server settings are saved on the sync service.");
        }
        finally
        {
            IsMailBusy = false;
        }
        await RefreshMailAsync();
    }

    /// <summary>Turn Off: the service forgets the mail server and its passwords; the app goes back to email drafts.</summary>
    [RelayCommand(CanExecute = nameof(CanUseMail))]
    private void TurnOffMail() =>
        _confirm("Turn off email?",
            "The sync service forgets the mail server and its passwords. Practice messages and notices are no longer emailed, and replies are not read.",
            "Turn Off", () => MailRefresh = TurnOffMailAsync());

    private async Task TurnOffMailAsync()
    {
        if (AppSyncSetup.ContextFor(_user(), _connectionString(), _assetsRoot()) is not { } context) return;
        IsMailBusy = true;
        try
        {
            MailProblem = await CallServiceAsync(() => new SyncClient(context).ClearMailSettingsAsync(CancellationToken.None), "turn off mail") ?? string.Empty;
            if (MailProblem.Length == 0) NotifyUser(MailTitle, "Email is off. The app opens email drafts in the mail app instead.");
        }
        finally
        {
            IsMailBusy = false;
        }
        await RefreshMailAsync();
    }

    [RelayCommand(CanExecute = nameof(CanUseMail))]
    private async Task SendTestMail()
    {
        if (AppSyncSetup.ContextFor(_user(), _connectionString(), _assetsRoot()) is not { } context) return;
        if (!MailBridge.IsAddress(MailTestAddress.Trim()))
        {
            MailProblem = "Enter one email address to send the test email to.";
            return;
        }
        IsMailBusy = true;
        try
        {
            MailProblem = await CallServiceAsync(() => new SyncClient(context).SendTestMailAsync(MailTestAddress.Trim(), CancellationToken.None), "test mail")
                          ?? string.Empty;
            if (MailProblem.Length == 0) NotifyUser(MailTitle, $"A test email went to {MailTestAddress.Trim()}.");
        }
        finally
        {
            IsMailBusy = false;
        }
        await RefreshMailAsync();
    }
}
