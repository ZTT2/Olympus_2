using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Messages;

/// <summary>
/// The email bridge on the Messages page (MSG.20, D-NEW-W6MAIL), staff only. The sync service emails practice messages to the
/// site contacts who receive Messages and posts their replies; the emails it could not place (an unknown sender, no reply code)
/// are held and listed here to post into a conversation or discard. Without a mail server on the service, Email Draft opens a
/// draft to those contacts in the mail app instead.
/// </summary>
public sealed partial class MessagesViewModel
{
    private MailStatus? _mailStatus;

    /// <summary>The held emails (newest first).</summary>
    public ObservableCollection<HeldMailRow> HeldMail { get; } = [];

    public bool HasHeldMail => HeldMail.Count > 0;

    /// <summary>"Held email (2)" on the header button.</summary>
    public string HeldMailText => $"Held email ({HeldMail.Count})";

    /// <summary>The held email list is open.</summary>
    [ObservableProperty] private bool _showsHeldMail;

    /// <summary>Why the held emails could not be read; empty when they were.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasHeldMailProblem))] private string _heldMailProblem = string.Empty;

    public bool HasHeldMailProblem => HeldMailProblem.Length > 0;

    /// <summary>Opens a <c>mailto:</c> draft in the mail app (the view does it, with its window).</summary>
    public event Action<Uri>? OpenMailDraftRequested;

    /// <summary>
    /// Email Draft: staff, a conversation is open and the sync service does not send email itself. The draft goes to the site's
    /// contacts who receive Messages (else its primary contact), with the conversation's subject.
    /// </summary>
    public bool CanEmailDraft => IsStaff && Selected?.Entry.Conversation is not null && _mailStatus is not { Sends: true };

    /// <summary>The service emails this site's contacts itself: a line under the composer says so.</summary>
    public bool EmailsContacts => IsStaff && Selected?.Entry.Conversation is not null && _mailStatus is { Sends: true };

    /// <summary>Reads whether the sync service sends and receives email, and its held emails (staff).</summary>
    internal async Task LoadEmailAsync()
    {
        if (!IsStaff) return;
        _mailStatus = await EmailBridge.Current.StatusAsync();
        if (_mailStatus is { Receives: true })
        {
            var (items, problem) = await EmailBridge.Current.HeldAsync();
            HeldMail.Clear();
            foreach (var item in items) HeldMail.Add(new HeldMailRow(item, item.ConversationUid is { } uid ? Conversations.SubjectOf(uid) : null));
            HeldMailProblem = problem ?? string.Empty;
        }
        else
        {
            HeldMail.Clear();
            HeldMailProblem = string.Empty;
        }
        if (HeldMail.Count == 0) ShowsHeldMail = false;
        NotifyEmailChanged();
    }

    private void NotifyEmailChanged()
    {
        OnPropertyChanged(nameof(HasHeldMail));
        OnPropertyChanged(nameof(HeldMailText));
        OnPropertyChanged(nameof(CanEmailDraft));
        OnPropertyChanged(nameof(EmailsContacts));
    }

    [RelayCommand]
    private void ToggleHeldMail() => ShowsHeldMail = !ShowsHeldMail;

    /// <summary>Posts a held email into the conversation its reply code names, else into the open conversation.</summary>
    [RelayCommand]
    private Task PostHeldMail(HeldMailRow? row) => PostHeldAsync(row, confirm: false);

    /// <summary>Post Anyway: the user read where the held email goes and agreed (the sender is not a contact, or there is no code).</summary>
    [RelayCommand]
    private Task PostHeldMailAnyway(HeldMailRow? row) => PostHeldAsync(row, confirm: true);

    [RelayCommand]
#pragma warning disable CA1822 // a command of the page
    private void CancelHeldMailPost(HeldMailRow? row)
#pragma warning restore CA1822
    {
        if (row is not null) row.NeedsConfirm = false;
    }

    private async Task PostHeldAsync(HeldMailRow? row, bool confirm)
    {
        if (row is null) return;
        var target = row.Item.ConversationUid is null && Selected?.Entry.Conversation is { } open ? Conversations.UidOf(open.Id) : null;
        if (row.Item.ConversationUid is null && target is null)
        {
            NotifyUser("Held email", "Open the conversation to post it in first.", success: false);
            return;
        }
        var result = await EmailBridge.Current.PostHeldAsync(row.Item.Id, target, confirm);
        if (result.NeedsConfirm)
        {
            var subject = target is null ? row.ConversationSubject : Selected?.Entry.Conversation?.Subject;
            row.ConfirmText = $"Post it into \u201c{subject ?? "this conversation"}\u201d? The sender is not a contact of that site, or the email has no reply code for "
                              + "this conversation. The site can read the post. It shows the sender's address, not the name in the email.";
            row.NeedsConfirm = true;
            return;
        }
        if (result.Problem is { } problem)
        {
            NotifyUser("Held email", problem, success: false);
            return;
        }
        NotifyUser("Held email", "Posted. It shows in the conversation after the next sync.");
        await LoadEmailAsync();
    }

    [RelayCommand]
    private async Task DiscardHeldMail(HeldMailRow? row)
    {
        if (row is null) return;
        if (await EmailBridge.Current.DiscardHeldAsync(row.Item.Id) is { } problem)
        {
            NotifyUser("Held email", problem, success: false);
            return;
        }
        await LoadEmailAsync();
    }

    /// <summary>Email Draft: the mail app opens a draft to the site's contacts with the conversation's subject (no message text).</summary>
    [RelayCommand]
    private void EmailDraft()
    {
        if (Selected?.Entry.Conversation is not { } conversation) return;
        System.Collections.Generic.List<SiteContact>? contacts = null;
        if (Attempt(() => contacts = SiteContacts.ForSite(conversation.SiteId), "Could not read the site's contacts.") is { } failure)
        {
            NotifyUser("Email draft", failure, success: false);
            return;
        }
        if (EmailBridge.Mailto(ContactNotices.RecipientsFor(contacts!, ContactNotices.Messages).Select(c => c.Email), conversation.Subject) is not { } link)
        {
            NotifyUser("Email draft", "No contact of this site has an email address. Add one under the site's contacts.", success: false);
            return;
        }
        OpenMailDraftRequested?.Invoke(link);
    }
}

/// <summary>One held email on the Messages page: who sent it, why it was held and where its reply code points.</summary>
public sealed partial class HeldMailRow(HeldMailItem item, string? conversationSubject) : ObservableObject
{
    public HeldMailItem Item { get; } = item;

    /// <summary>The subject of the conversation the reply code names, or null.</summary>
    public string? ConversationSubject => conversationSubject;

    /// <summary>The service asked the user to agree before this email is posted: the question and Post Anyway show.</summary>
    [ObservableProperty] private bool _needsConfirm;

    [ObservableProperty] private string _confirmText = string.Empty;

    public string FromText => Item.FromName is { Length: > 0 } name ? $"{name} <{Item.FromAddress}>" : Item.FromAddress;

    public string Subject => Item.Subject.Length > 0 ? Item.Subject : "(no subject)";

    /// <summary>"Sender is not a contact of the site · 11 Dec 14:02".</summary>
    public string ReasonText => $"{Item.Reason} · {Item.ReceivedAt.LocalDateTime.ToString("d MMM HH:mm", System.Globalization.CultureInfo.CurrentCulture)}";

    public string Preview => Line(Item.Body);

    /// <summary>"For: Room 2 door" when the reply code names a conversation this computer has.</summary>
    public string? ConversationText => conversationSubject is null ? null : "For: " + conversationSubject;

    public bool HasConversation => ConversationText is not null;

    /// <summary>Post goes to the coded conversation; without one, to the conversation that is open.</summary>
    public string PostText => Item.ConversationUid is null ? "Post to open conversation" : "Post to conversation";

    private static string Line(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= 160 ? line : line[..157].TrimEnd() + "…";
    }
}
