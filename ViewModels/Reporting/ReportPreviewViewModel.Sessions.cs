using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The preview's session picker (RPT-04) and its hand-off (RPT-09): the list loads in the background (a skeleton row shows meanwhile),
/// a search box narrows it by site, unit or date, the scope chip says which modality it lists, and the session last previewed comes
/// first. The chosen session is named in the preview header with Open in Site Workspace, which opens that test on the hub's Tests tab.
/// </summary>
public sealed partial class ReportPreviewViewModel
{
    private readonly List<PreviewSessionChoice> _allSessions = new();
    private string _sessionSearch = string.Empty;
    private bool _isLoadingSessions;
    private bool _replacingSessions;
    private bool _isOutOfDate;
    private int? _lastUsedSessionId;
    private IRelayCommand? _openInSiteWorkspaceCommand;

    /// <summary>The list load started last (completed once the sessions are in the picker).</summary>
    public Task SessionsTask { get; private set; } = Task.CompletedTask;

    /// <summary>True while the test sessions are being read: the picker shows a skeleton row.</summary>
    public bool IsLoadingSessions
    {
        get => _isLoadingSessions;
        private set => SetProperty(ref _isLoadingSessions, value);
    }

    /// <summary>The search box over the picker: every word must appear in the session's site, unit or date. The chosen session stays listed.</summary>
    public string SessionSearch
    {
        get => _sessionSearch;
        set
        {
            if (SetProperty(ref _sessionSearch, value ?? string.Empty)) ShowSessions();
        }
    }

    /// <summary>The scope chip (S8): the modality the picker lists Complete sessions of, or "All modalities" for a template of any scope.</summary>
    public string ScopeText => string.Equals(_scope, "Any", StringComparison.OrdinalIgnoreCase) ? "All modalities" : _scope;

    /// <summary>"12 of 40 sessions" while a search narrows the list, "40 sessions" otherwise.</summary>
    public string SessionCountText
    {
        get
        {
            var all = _allSessions.Count;
            var noun = all == 1 ? "session" : "sessions";
            return SessionSearch.Trim().Length == 0 || Sessions.Count == all
                ? $"{all.ToString(CultureInfo.CurrentCulture)} {noun}"
                : $"{Sessions.Count.ToString(CultureInfo.CurrentCulture)} of {all.ToString(CultureInfo.CurrentCulture)} {noun}";
        }
    }

    /// <summary>
    /// The session previewed last; it is listed first and chosen when the list is read again. The Report Templates page carries it
    /// from one open version to the next, so each designer starts on the session you were checking.
    /// </summary>
    public int? LastUsedSessionId
    {
        get => _lastUsedSessionId;
        set
        {
            if (!SetProperty(ref _lastUsedSessionId, value)) return;
            // Before the first preview the picker moves to it; after one, the list only puts it first.
            if (PreviewPdf is null && Find(value) is { } last)
            {
                ShowSessions(last);
                SelectedSession = last;
            }
            else
            {
                ShowSessions();
            }
        }
    }

    /// <summary>True when the draft has changed since the PDF on screen was made: the Preview tab shows an "Out of date" pill (RPT-05).</summary>
    public bool IsOutOfDate
    {
        get => _isOutOfDate;
        private set => SetProperty(ref _isOutOfDate, value);
    }

    /// <summary>The preview header: the chosen session as "site · unit · date"; empty when none is chosen.</summary>
    public string SessionTitle => SelectedSession?.Label ?? string.Empty;

    /// <summary>True when Open in Site Workspace can show: the shell is there and the chosen session's unit has a site.</summary>
    public bool CanOpenInSiteWorkspace =>
        SiteWorkspaceNavigator.IsAvailable && SelectedSession is { SiteId: not null, UnitId: not null };

    /// <summary>Open in Site Workspace (S9): the chosen test on its site's Tests tab, with "Back to Report Templates" to return.</summary>
    public IRelayCommand OpenInSiteWorkspaceCommand =>
        _openInSiteWorkspaceCommand ??= new RelayCommand(OpenInSiteWorkspace, () => CanOpenInSiteWorkspace);

    /// <summary>The hub request Open in Site Workspace sends for a session; null when its unit has no site.</summary>
    public static SiteWorkspaceRequest? HandOffFor(PreviewSessionChoice? session) =>
        session is { SiteId: { } siteId, UnitId: { } unitId } ? SiteWorkspaceRequest.Test(siteId, unitId, session.SessionId) : null;

    private void OpenInSiteWorkspace()
    {
        if (HandOffFor(SelectedSession) is { } request) SiteWorkspaceNavigator.Open(request);
    }

    private void OnSessionChosen()
    {
        OnPropertyChanged(nameof(SessionTitle));
        OnPropertyChanged(nameof(CanOpenInSiteWorkspace));
        _openInSiteWorkspaceCommand?.NotifyCanExecuteChanged();
    }

    /// <summary>Takes a new list (newest first): keeps the chosen session if it is still there, else the last used one, else the newest.</summary>
    private void TakeSessions(IEnumerable<PreviewSessionChoice> sessions)
    {
        var keep = SelectedSession?.SessionId;
        _allSessions.Clear();
        _allSessions.AddRange(sessions);
        var chosen = Find(keep) ?? Find(_lastUsedSessionId) ?? _allSessions.FirstOrDefault();
        ShowSessions(chosen);
        SelectedSession = chosen;
    }

    private PreviewSessionChoice? Find(int? sessionId) =>
        sessionId is { } id ? _allSessions.FirstOrDefault(s => s.SessionId == id) : null;

    /// <summary>The sessions the search keeps, the last used first, then newest first; <paramref name="chosen"/> (or the current choice) always listed.</summary>
    private void ShowSessions(PreviewSessionChoice? chosen = null)
    {
        chosen ??= SelectedSession;
        var shown = _allSessions.Where(s => MatchesSearch(s, SessionSearch))
            .OrderByDescending(s => s.SessionId == _lastUsedSessionId)   // a stable sort: the rest stay newest first
            .ToList();
        if (chosen is not null && !shown.Contains(chosen)) shown.Insert(0, chosen);
        _replacingSessions = true;
        try
        {
            Sessions.ReplaceAll(shown);
        }
        finally
        {
            _replacingSessions = false;
        }

        OnPropertyChanged(nameof(SelectedSession));   // the picker shows the choice again after its list was replaced
        OnPropertyChanged(nameof(SessionCountText));
    }

    /// <summary>True when every word of the search is in the session's "site · unit · date" text (case ignored).</summary>
    public static bool MatchesSearch(PreviewSessionChoice session, string? search) =>
        (search ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .All(word => session.Label.Contains(word, StringComparison.OrdinalIgnoreCase));
}
