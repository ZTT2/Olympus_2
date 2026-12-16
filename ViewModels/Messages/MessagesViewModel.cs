using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;
using ShadUI;

namespace Olympus_2.ViewModels.Messages;

/// <summary>
/// The Messages page (item 30, D309; options 3, 6, 8, 9, 10, 11, 12): a site and its physicists write to each other in the app.
/// Left, the list of conversations, client requests and told follow-ups (filters All, Unread, Requests, Messages, Follow-ups and
/// the site), or the request board (Open, Acknowledged, Scheduled, Closed); right, the open conversation with its request card or
/// follow-up steps, its messages (record cards, files, Seen by) and the composer (quick replies, a record card, files).
/// Staff write as the practice; a client account as its site, on its own sites only. Opening a row marks its messages read.
/// </summary>
public sealed partial class MessagesViewModel : PageViewModel, IKeptPage
{
    public const string Title = "Messages";

    private readonly Func<DateTime> _now;
    private readonly MessageMarkStore _markStore;
    private MessageSources? _sources;
    private ToastManager? _toast;
    private string? _pendingKey;
    private bool _showing;

    public MessagesViewModel() : this(() => DateTime.Now)
    {
    }

    /// <param name="marks">Where the account's flags, unread marks, muted rows and drafts are kept (tests pass their own file).</param>
    public MessagesViewModel(Func<DateTime> now, MessageMarkStore? marks = null)
    {
        _now = now;
        _markStore = marks ?? MessageMarkStore.Default;
        GroupChoice.Changed += ApplyFilter;
        Reload();
    }

    public ToastManager Toast => _toast ??= new ToastManager();
    protected override ToastManager? Toasts => Toast;

    /// <summary>The signed-in account is a client account: it writes as its site and sees only its own sites.</summary>
    public static bool IsClient => ClientAccess.IsClient(GlobalConfig.currentUser);

    public static bool IsStaff => !IsClient;

    /// <summary>Only an administrator sets the practice's answer time (option 11).</summary>
    public static bool IsAdministrator => GlobalConfig.currentUser?.AccessLevel == AccessLevels.Administrator;

    public string Lead => IsClient
        ? "Write to your physicists, follow your visit and retest requests and answer follow-ups."
        : "Conversations with your sites: their messages, visit and retest requests, and follow-ups.";

    // ------------------------------------------------------------------ loading

    /// <summary>Reads everything again and keeps the open row (the bell and a sync run call it too).</summary>
    public void Reload()
    {
        if (GlobalConfig.currentUser is not { } me) return;
        var store = _markStore;
        _ = Loading.Run("messages", () => (Sources: MessageSources.Read(me, store), Groups: HealthSystemTree.Read()), read =>
        {
            GroupChoice.Use(read.Groups);
            Show(read.Sources);
        });
        if (IsStaff) _ = LoadEmailAsync();   // the email bridge (MSG.20): held email, Email Draft
    }

    [RelayCommand]
    private void Refresh() => Reload();

    public void RefreshOnReturn() => Reload();

    /// <summary>Opens a row by its key (from the bell or the Dashboard): selects it once the page has loaded.</summary>
    public void OpenKey(string key)
    {
        _pendingKey = key;
        Filter = MessageFilter.All;
        SelectedSiteOption = SiteOptions.FirstOrDefault();
        GroupChoice.Clear();
        ShowsBoard = false;
        ShowsChannels = false;
        ClearSearch();
        if (_sources is not null) SelectKey(key);
    }

    private void Show(MessageSources sources)
    {
        _showing = true;
        SaveDraft();   // the open row's draft, before the rows are replaced (MSG.08)
        _sources = sources;
        _marks = sources.MarksOrEmpty;
        var keep = _pendingKey ?? Selected?.Key;
        _pendingKey = null;
        var siteId = SelectedSiteOption?.SiteId;
        SiteOptions = [new SiteOption(null, "All sites"), ..sources.Sites.Values.Where(s => s.SiteID is not null)
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).Select(s => new SiteOption(s.SiteID, s.Name ?? "Site"))];
        SelectedSiteOption = SiteOptions.FirstOrDefault(o => o.SiteId == siteId) ?? SiteOptions[0];
        AnswerDays = sources.AnswerDays;
        _allRows = sources.Entries().Select(NewRow).ToList();
        _showing = false;
        ApplyFilter();
        if (keep is not null) SelectKey(keep);
        OnPropertyChanged(nameof(UnreadTotalText));
    }

    private ConversationRow NewRow(ConversationEntry entry)
    {
        var assignee = entry.AssignedUserId is { } id ? _sources!.Staff.FirstOrDefault(u => u.UserId == id)?.DisplayName : null;
        return new ConversationRow(entry, _sources!.SiteName(entry.SiteId), _sources.IsClient, _now(), _sources.AnswerDays, assignee, _marks);
    }

    // ------------------------------------------------------------------ list and filters

    private List<ConversationRow> _allRows = [];

    public ObservableCollection<ConversationRow> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;
    public bool ShowsNoRows => Loading.HasLoaded && Rows.Count == 0;

    public string NoRowsTitle => _allRows.Count == 0 ? "No messages yet" : "Nothing matches";

    public string NoRowsHint => _allRows.Count == 0
        ? IsClient ? "Write to your physicists with New message." : "Messages from your sites and their requests show here."
        : IsSearching ? "Change the search, or Clear Search." : Filter == MessageFilter.NeedsReply ? "No site is waiting for an answer." : "Choose All or another site.";

    public string UnreadTotalText => _allRows.Sum(r => r.UnreadCount) is var n and > 0 ? $"{n} unread" : "All read";

    public IReadOnlyList<MessageFilter> Filters { get; } =
    [
        MessageFilter.All, MessageFilter.Unread, MessageFilter.Flagged, MessageFilter.NeedsReply, MessageFilter.Requests, MessageFilter.Messages,
        MessageFilter.FollowUps
    ];

    [ObservableProperty] private MessageFilter _filter = MessageFilter.All;

    partial void OnFilterChanged(MessageFilter value) => ApplyFilter();

    [RelayCommand]
    private void SetFilter(MessageFilter filter) => Filter = filter;

    [ObservableProperty] private IReadOnlyList<SiteOption> _siteOptions = [new SiteOption(null, "All sites")];
    [ObservableProperty] private SiteOption? _selectedSiteOption;

    partial void OnSelectedSiteOptionChanged(SiteOption? value)
    {
        if (!_showing) ApplyFilter();
    }

    /// <summary>Shows the conversations of one site group, and of the groups in it. Staff only: for a client there are no groups.</summary>
    public SiteGroupChoice GroupChoice { get; } = new();

    public bool ShowsSiteFilter => SiteOptions.Count > 2;

    partial void OnSiteOptionsChanged(IReadOnlyList<SiteOption> value) => OnPropertyChanged(nameof(ShowsSiteFilter));

    public static bool Matches(ConversationRow row, MessageFilter filter, int? siteId) =>
        (siteId is null || row.Entry.SiteId == siteId) && filter switch
        {
            MessageFilter.Unread => row.IsUnread,
            MessageFilter.Flagged => row.IsFlagged,
            MessageFilter.NeedsReply => row.Entry.WaitingSince is not null,
            MessageFilter.Requests => row.Entry.Kind == ConversationEntryKind.Request,
            MessageFilter.Messages => row.Entry.Kind == ConversationEntryKind.Message,
            MessageFilter.FollowUps => row.Entry.Kind == ConversationEntryKind.FollowUp,
            _ => true
        };

    private void ApplyFilter()
    {
        var siteId = SelectedSiteOption?.SiteId;
        var words = MessageSearch.Words(SearchText);
        Rows.Clear();
        var shown = _allRows.Where(r => Matches(r, Filter, siteId) && GroupChoice.Keep(r.Entry.SiteId) && MessageSearch.Matches(r.Entry, r.SiteName, words, SearchFrom, SearchTo)).ToList();
        if (Filter == MessageFilter.NeedsReply) shown = RankByUrgency(shown);
        else foreach (var row in _allRows) row.Triage = null;
        foreach (var row in shown)
        {
            row.SearchSnippet = MessageSearch.Snippet(row.Entry, words);
            Rows.Add(row);
        }
        foreach (var row in Rows) row.IsSelected = row.Key == Selected?.Key;
        OnPropertyChanged(nameof(IsSearching));
        RefreshBoard();
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(ShowsNoRows));
        OnPropertyChanged(nameof(NoRowsTitle));
        OnPropertyChanged(nameof(NoRowsHint));
    }

    private void SelectKey(string key)
    {
        var row = _allRows.FirstOrDefault(r => r.Key == key);
        if (row is null) return;
        if (!Rows.Contains(row))
        {
            Filter = MessageFilter.All;
            SelectedSiteOption = SiteOptions[0];
            GroupChoice.Clear();
            ClearSearch();
        }
        Selected = Rows.FirstOrDefault(r => r.Key == key);
    }

    // ------------------------------------------------------------------ the request board (option 8)

    /// <summary>Shows the request board instead of the list (requests only).</summary>
    [ObservableProperty] private bool _showsBoard;

    [RelayCommand]
    private void ShowList()
    {
        ShowsBoard = false;
        ShowsChannels = false;
    }

    [RelayCommand]
    private void ShowBoard() => ShowsBoard = true;

    [ObservableProperty] private IReadOnlyList<BoardColumn> _boardColumns = [];

    private void RefreshBoard()
    {
        if (!ShowsBoard) return;
        var siteId = SelectedSiteOption?.SiteId;
        var requests = _allRows.Where(r => r.Entry.Kind == ConversationEntryKind.Request && GroupChoice.Keep(r.Entry.SiteId) && (siteId is null || r.Entry.SiteId == siteId)).ToList();
        BoardColumns = new[] { Olympus.Sync.Contracts.ClientWrites.Open, Olympus.Sync.Contracts.ClientWrites.Acknowledged,
                Olympus.Sync.Contracts.ClientWrites.Scheduled, "Closed" }
            .Select(c => new BoardColumn(c, requests.Where(r => r.BoardColumn == c).Take(c == "Closed" ? 20 : int.MaxValue).ToList())).ToList();
    }

    [RelayCommand]
    private void OpenCard(ConversationRow? row)
    {
        if (row is null) return;
        ShowsBoard = false;
        SelectKey(row.Key);
    }
}
