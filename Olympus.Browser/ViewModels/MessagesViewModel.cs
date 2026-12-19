using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Browser.Services;
using Olympus.Look;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.ViewModels;

/// <summary>One conversation in the list.</summary>
public sealed partial class ConversationRow(ClientConversation conversation, DateTime now, Func<string, Task> open) : ObservableObject
{
    public string Uid => conversation.ConversationUid;
    public string Subject => conversation.Subject;
    public string SiteName => conversation.SiteName;
    public string Preview => conversation.LastPreview ?? "";
    public string When { get; } = PageFormat.Time(conversation.LastActivity, now);
    public bool HasUnread => conversation.Unread > 0;
    public string UnreadText => $"{conversation.Unread} new";

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task OpenAsync() => open(Uid);
}

/// <summary>One message of the open conversation.</summary>
public sealed record MessageRow(string Author, string When, string Body, bool IsMine, bool IsNew, string SeenBy)
{
    public bool HasSeenBy => SeenBy.Length > 0;
}

/// <summary>The conversations of the account's sites and the open one, with its reply box.</summary>
public sealed partial class MessagesViewModel(ClientSession session) : PageViewModel
{
    /// <summary>Replies not sent yet, per conversation, so reading another one loses nothing.</summary>
    private readonly Dictionary<string, string> _drafts = [];
    private int _open;

    public override BrowserPage BrowserPage => BrowserPage.Messages;
    public override string Title => ClientText.Get("Messages.Title");
    public override string Lead => ClientText.Get("Messages.Lead");
    public override string EmptyText => ClientText.Get("Messages.Empty");

    [ObservableProperty]
    public partial IReadOnlyList<ConversationRow> Conversations { get; private set; } = [];

    /// <summary>Messages the account has not read, in all conversations (the number beside Messages in the navigation).</summary>
    [ObservableProperty]
    public partial int Unread { get; private set; }

    /// <summary>The open conversation; null: none, and a phone shows the list.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen), nameof(IsClosed))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string? OpenUid { get; private set; }

    public bool IsOpen => OpenUid is not null;
    public bool IsClosed => OpenUid is null;

    [ObservableProperty]
    public partial string Subject { get; private set; } = "";

    [ObservableProperty]
    public partial string SiteName { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<MessageRow> Messages { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsThreadLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasThreadProblem))]
    public partial string? ThreadProblem { get; private set; }

    public bool HasThreadProblem => ThreadProblem is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string Reply { get; set; } = "";

    /// <summary>The word the phone's keyboard is still composing: Send is on already, and the press puts the word into <see cref="Reply"/> first (keyboard.js).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string ComposingText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    [NotifyPropertyChangedFor(nameof(SendText))]
    public partial bool IsSending { get; private set; }

    public string SendText => ClientText.Get(IsSending ? "Messages.Sending" : "Messages.Send");

    public int MaxReplyLength => ClientWrites.MaxBodyLength;

    protected override async Task<bool> ReadAsync(Func<bool> isCurrent)
    {
        var list = await session.ConversationsAsync();
        if (!isCurrent()) return false;
        var now = DateTime.Now;
        Conversations = list.Conversations.Select(c => new ConversationRow(c, now, OpenAsync) { IsSelected = c.ConversationUid == OpenUid }).ToList();
        Unread = list.Unread;
        return list.Conversations.Count > 0;
    }

    /// <summary>Shows a conversation and marks its messages read, as the desktop app does.</summary>
    public async Task OpenAsync(string uid)
    {
        if (OpenUid != uid)
        {
            KeepDraft();
            OpenUid = uid;
            Messages = [];
            Reply = _drafts.GetValueOrDefault(uid, "");
            var row = Conversations.FirstOrDefault(c => c.Uid == uid);
            (Subject, SiteName) = (row?.Subject ?? "", row?.SiteName ?? "");
            foreach (var c in Conversations) c.IsSelected = c.Uid == uid;
        }
        await ReadThreadAsync(uid);
    }

    private void KeepDraft()
    {
        if (OpenUid is { } uid) _drafts[uid] = Reply;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ReloadThreadAsync() => OpenUid is { } uid ? ReadThreadAsync(uid) : Task.CompletedTask;

    private async Task ReadThreadAsync(string uid)
    {
        var open = ++_open;
        IsThreadLoading = Messages.Count == 0;
        ThreadProblem = null;
        try
        {
            var detail = await session.ConversationAsync(uid);
            if (open != _open) return;
            var now = DateTime.Now;
            (Subject, SiteName) = (detail.Conversation.Subject, detail.Conversation.SiteName);
            Messages = detail.Messages.Select(m => new MessageRow(m.Mine ? ClientText.Get("Messages.You") : m.SentByName ?? SideName(m.Side), PageFormat.Time(m.SentDate, now),
                m.Body, m.Mine, !m.ReadByMe, m.Mine && m.ReadBy.Count > 0 ? ClientText.Format("Messages.SeenBy", string.Join(", ", m.ReadBy)) : "")).ToList();
            IsThreadLoading = false;
            if (detail.Conversation.Unread == 0) return;
            await session.MarkReadAsync(uid);
            await ReloadAsync();
        }
        catch (SessionOverException)
        {
        }
        catch (Exception e)
        {
            if (open == _open) ThreadProblem = SentenceFor(e);
        }
        finally
        {
            if (open == _open) IsThreadLoading = false;
        }
    }

    private static string SideName(string side) => ClientText.Get(side == ClientWrites.PracticeSide ? "Messages.YourPhysicist" : "Messages.YourSite");

    private bool CanSend => OpenUid is not null && !IsSending && !string.IsNullOrWhiteSpace(Reply + ComposingText);

    /// <summary>Sends the reply. A reply that could not be sent stays in the box.</summary>
    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        var uid = OpenUid!;
        // A press commits the composing word to the reply first; a key or assistive technology may not.
        var body = (Reply + ComposingText).Trim();
        IsSending = true;
        ThreadProblem = null;
        try
        {
            await session.SendMessageAsync(uid, body);
            _drafts.Remove(uid);
            if (OpenUid == uid)
            {
                Reply = "";
                await ReadThreadAsync(uid);
            }
            await ReloadAsync();
        }
        catch (SessionOverException)
        {
        }
        catch (Exception e)
        {
            if (OpenUid == uid) ThreadProblem = ClientText.Format("Messages.NotSent", SentenceFor(e));
        }
        finally
        {
            IsSending = false;
        }
    }

    /// <summary>Closes the open conversation (a phone goes back to the list).</summary>
    [RelayCommand]
    private void CloseThread()
    {
        KeepDraft();
        _open++;
        OpenUid = null;
        Messages = [];
        (ThreadProblem, IsThreadLoading, Reply) = (null, false, "");
        foreach (var c in Conversations) c.IsSelected = false;
    }

    public override bool GoBack()
    {
        if (!IsOpen) return false;
        CloseThread();
        return true;
    }
}
