using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>An issue with the unit and site it concerns, for the Follow-ups inbox, timeline and detail pane.</summary>
public sealed class IssueRow
{
    public IssueRow(TestIssue issue, Units? unit, string? siteName, int artifactCount = 0, ServiceCall? serviceCall = null)
    {
        Issue = issue;
        Unit = unit;
        SiteName = siteName;
        ArtifactCount = artifactCount;
        ServiceCall = serviceCall;
    }

    /// <summary>The service call that fixes this follow-up (the corrective action loop), or null.</summary>
    public ServiceCall? ServiceCall { get; }

    /// <summary>The follow-up changed on this computer and is not on the sync service yet (the Not synced badge).</summary>
    public bool NotSynced { get; init; }

    /// <summary>The detail pane's Service call line: "Siemens · opened 2026-12-01 · closed 2026-12-03", or "None".</summary>
    public string ServiceCallText => ServiceCall is not { } call ? "None"
        : $"{call.Vendor} · opened {call.OpenedDisplay}" + (call.IsOpen ? " · open" : $" · closed {call.ClosedDisplay}");

    /// <summary>The site's answer from its client account (D305): "Service booked on 2026-12-10 · by Jo Bloggs · note", or "None".</summary>
    public string SiteResponseText => Issue.Response?.Summary ?? "None";

    /// <summary>Artifact records (image series) linked to this follow-up.</summary>
    public int ArtifactCount { get; }

    public TestIssue Issue { get; }
    public Units? Unit { get; }
    public string? SiteName { get; }
    public int? SiteId => Unit?.SiteID;
    public string UnitText => Unit is null ? "(deleted unit)" : $"{ExportService.UnitLabel(Unit)} · {Unit.Modality}";
    public string SiteText => SiteName ?? "(no site)";
    public string Opened => Issue.OpenedDate.ToLocalTime().ToIsoDay();
    public string Notified => Issue.NotifiedDate?.ToIsoDay() ?? "—";
    public bool IsCritical => Issue.Severity == TestIssues.Critical;
    public bool IsMajor => Issue.Severity == TestIssues.Major;
    public bool IsMinor => !IsCritical && !IsMajor;
    public string SeverityBadgeClass => IsCritical ? "Fail" : IsMajor ? "Warning" : "Neutral";
    public string Status => Issue.IsOpen ? (Issue.RetestSessionId is null ? "Open" : "Open · retested") : "Resolved";
    /// <summary>Status as a <c>StatusBadge</c>: Resolved = Pass, still open = Neutral.</summary>
    public string StatusBadgeClass => Issue.IsOpen ? StatusBadgeCell.Neutral : StatusBadgeCell.Pass;
    /// <summary>The inbox row's chip: the severity while open, Resolved (Pass) once closed.</summary>
    public string RowBadgeClass => Issue.IsOpen ? SeverityBadgeClass : StatusBadgeCell.Pass;
    public string RowBadgeText => Issue.IsOpen ? Issue.Severity : "Resolved";
    /// <summary>Calendar days from the local day it opened to the local day it was resolved (or today).</summary>
    public int DaysOpen => ((Issue.ResolvedDate?.ToLocalTime() ?? DateTime.Now).Date - Issue.OpenedDate.ToLocalTime().Date).Days;

    /// <summary>The site folder and insights key: the site id (two sites may share a name), 0 for no site.</summary>
    public int SiteKey => SiteId ?? 0;

    /// <summary>Open and the site has not been told yet: the inbox lists these first, with a dot.</summary>
    public bool IsSiteNotTold => Issue.IsOpen && Issue.NotifiedDate is null;

    /// <summary>Open for more than 30 days (the oldest age band of the insights strip).</summary>
    public bool IsOld => Issue.IsOpen && DaysOpen > 30;

    /// <summary>Why the follow-up is escalated (site not told after 7 days, or Critical open over 30 days); null when it is not.</summary>
    public FollowUpEscalation? Escalation => FollowUpEscalation.Of(Issue, DaysOpen);

    public bool IsEscalated => Escalation is not null;

    /// <summary>The inbox row's escalation badge: "Not told 9 days" or "Open 41 days".</summary>
    public string EscalationText => Escalation?.Text ?? string.Empty;

    public string EscalationTip => Escalation?.Reason ?? string.Empty;

    public string ResolvedText => Issue.ResolvedDate?.ToLocalTime().ToIsoDay() ?? string.Empty;

    /// <summary>The inbox row's age: "12 d" while open, "Closed 2026-11-20" once resolved.</summary>
    public string AgeText => Issue.IsOpen ? $"{DaysOpen} d" : $"Closed {ResolvedText}";

    /// <summary>"Told 2026-11-04", "Site not told", or nothing once resolved.</summary>
    public string ToldText => !Issue.IsOpen ? string.Empty
        : Issue.NotifiedDate is { } told ? $"Told {told.ToIsoDay()}" : "Site not told";

    public bool HasResponsible => !string.IsNullOrWhiteSpace(Issue.Responsible);
    public string ResponsibleText => HasResponsible ? Issue.Responsible!.Trim() : "Not assigned";
    public string ImagesText => ArtifactCount switch { 0 => "None", 1 => "1 artifact record", _ => $"{ArtifactCount} artifact records" };

    /// <summary>The second line of an inbox row: site · unit · modality.</summary>
    public string PlaceText => $"{SiteText} · {UnitText}";
}

/// <summary>
/// Follow-ups (physicist applications): every failed result from a completed test, until it is fixed. Record the
/// severity, when the site was told and who is responsible, then resolve it with what was done. Retests link here.
/// Two views of the same follow-ups (the detail-pane rule): the Inbox (folders, then a list) and the Timeline (one lane per unit); the
/// insights strip above both filters them; the selected follow-up opens in a pushed detail pane.
/// </summary>
public partial class FollowUpsViewModel : PageViewModel
{
    [ObservableProperty] private ToastManager _toast;

    protected override ToastManager? Toasts => Toast;

    public FollowUpsViewModel()
    {
        Toast = new ToastManager();
        Folders = BuildFolders();
        _folder = Folders[0];
        _folder.IsSelected = true;
        ShowInsights = s_showInsights;
        Refresh();
    }

    /// <summary>Every loaded follow-up, open and resolved; <see cref="Items"/> holds the inbox folder's matching ones.</summary>
    private List<IssueRow> _all = new();

    /// <summary>The rows of the inbox list: the folder's follow-ups that match the filters, site not told first.</summary>
    public BulkObservableCollection<IssueRow> Items { get; } = new();

    /// <summary>No follow-ups stored at all (drives the page's empty state).</summary>
    public bool HasNoItems => _all.Count == 0;

    /// <summary>A filter is typed in.</summary>
    public bool IsFiltering => !string.IsNullOrWhiteSpace(FilterText);

    /// <summary>The typed filter or the insights filter hides every follow-up of the folder.</summary>
    public bool NoMatches => (IsFiltering || HasInsightFilter) && FolderCount > 0 && Items.Count == 0;

    /// <summary>The folder itself is empty (no filter involved).</summary>
    public bool FolderIsEmpty => !HasNoItems && FolderCount == 0;

    private int FolderCount => _all.Count(Folder.Test);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsFiltering))]
    private string _filterText = string.Empty;
    partial void OnFilterTextChanged(string value) => ApplyFilter(rebuildCharts: false);

    /// <summary>Clears the typed filter and the insights filter.</summary>
    [RelayCommand]
    private void ClearFilter()
    {
        _insightKey = null;
        FilterText = string.Empty;   // a change applies the list only
        ApplyFilter();
    }

    public IReadOnlyList<string> Severities => TestIssues.Severities;
    public bool CanEdit => HomeViewModel.CanOpenPhysicistApplications;

    // ------------------------------------------------------------------ View switch (the detail-pane rule)

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsTimeline))]
    private bool _isInbox = true;

    public bool IsTimeline
    {
        get => !IsInbox;
        set => IsInbox = !value;
    }

    // ------------------------------------------------------------------ Inbox folders

    /// <summary>The inbox rail: Open, Needs site notice, the severities, Resolved, then one folder per site with open follow-ups.</summary>
    public ObservableCollection<FollowUpFolder> Folders { get; }

    private FollowUpFolder _folder;

    /// <summary>The chosen inbox folder.</summary>
    public FollowUpFolder Folder => _folder;

    public string ListTitle => Folder.Label;

    public string ListCount
    {
        get
        {
            var told = Items.Count(r => r.IsSiteNotTold);
            return $"{Items.Count} {(Items.Count == 1 ? "follow-up" : "follow-ups")} · {told} not told";
        }
    }

    public string FolderEmptyTitle => Folder.Key switch
    {
        FollowUpFolder.NeedsNotice => "Every site has been told",
        FollowUpFolder.Escalated => "Nothing is escalated",
        _ => "Nothing here"
    };

    [RelayCommand]
    private void SelectFolder(FollowUpFolder? folder)
    {
        if (folder is null || folder.IsHeader) return;
        foreach (var f in Folders) f.IsSelected = ReferenceEquals(f, folder);
        _folder = folder;
        // The insights count open follow-ups only: in Resolved their filter would hide everything.
        if (folder.Key == FollowUpFolder.Resolved) _insightKey = null;
        OnPropertyChanged(nameof(Folder));
        OnPropertyChanged(nameof(ListTitle));
        ApplyFilter();
    }

    private static ObservableCollection<FollowUpFolder> BuildFolders() => new()
    {
        new FollowUpFolder(FollowUpFolder.Open, "Open", Lucide.Avalonia.LucideIconKind.Inbox, r => r.Issue.IsOpen),
        new FollowUpFolder(FollowUpFolder.NeedsNotice, "Needs site notice", Lucide.Avalonia.LucideIconKind.Mail, r => r.IsSiteNotTold, isAlert: true),
        new FollowUpFolder(FollowUpFolder.Escalated, "Escalated", Lucide.Avalonia.LucideIconKind.AlarmClock, r => r.IsEscalated, isAlert: true),
        new FollowUpFolder("critical", "Critical", Lucide.Avalonia.LucideIconKind.OctagonAlert, r => r.Issue.IsOpen && r.IsCritical),
        new FollowUpFolder("major", "Major", Lucide.Avalonia.LucideIconKind.TriangleAlert, r => r.Issue.IsOpen && r.IsMajor),
        new FollowUpFolder("minor", "Minor", Lucide.Avalonia.LucideIconKind.CircleMinus, r => r.Issue.IsOpen && r.IsMinor),
        new FollowUpFolder(FollowUpFolder.Resolved, "Resolved", Lucide.Avalonia.LucideIconKind.CircleCheck, r => !r.Issue.IsOpen),
    };

    /// <summary>The site folders after the fixed ones: one per site with an open follow-up, by name (keyed by site id).</summary>
    private void RebuildSiteFolders()
    {
        var fixedCount = Folders.TakeWhile(f => !f.IsHeader && !f.IsSite).Count();
        var sites = _all.Where(r => r.Issue.IsOpen).GroupBy(r => r.SiteKey).Select(g => (Id: g.Key, Name: g.First().SiteText))
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Id).ToList();
        var current = Folders.Skip(fixedCount).Where(f => f.IsSite).Select(f => (Id: f.SiteKey, Name: f.Label)).ToList();
        if (!current.SequenceEqual(sites))
        {
            while (Folders.Count > fixedCount) Folders.RemoveAt(Folders.Count - 1);
            if (sites.Count > 0) Folders.Add(FollowUpFolder.Header("By site"));
            foreach (var (id, name) in sites)
                Folders.Add(new FollowUpFolder("site:" + id, name, Lucide.Avalonia.LucideIconKind.Building,
                    r => r.Issue.IsOpen && r.SiteKey == id, isSite: true) { SiteKey = id });
        }

        // A site folder whose site has nothing open any more falls back to Open.
        var chosen = Folders.FirstOrDefault(f => f.Key == _folder.Key) ?? Folders[0];
        foreach (var f in Folders) f.IsSelected = ReferenceEquals(f, chosen);
        if (!ReferenceEquals(chosen, _folder))
        {
            _folder = chosen;
            OnPropertyChanged(nameof(Folder));
            OnPropertyChanged(nameof(ListTitle));
        }
    }

    // ------------------------------------------------------------------ Selection and the detail pane

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(CanChange), nameof(CanMarkSiteTold), nameof(MarkSiteToldLabel),
        nameof(History), nameof(ShowSiteNotToldCallout), nameof(CanOpenSite), nameof(CanOpenUnit), nameof(CanLogServiceCall))]
    private IssueRow? _selected;

    /// <summary>The inbox list's selection; a follow-up picked on the timeline that the list doesn't show leaves it empty.</summary>
    [ObservableProperty] private IssueRow? _inboxSelected;

    // True while the inbox rows are replaced: the list then drops its selection for a moment, which is not the user's.
    private bool _replacingItems;

    partial void OnInboxSelectedChanged(IssueRow? value)
    {
        if (_replacingItems) return;
        if (value is not null) Selected = value;
        else if (IsInbox && Selected is not null && Items.Contains(Selected)) Selected = null;
    }

    public bool HasSelected => Selected is not null;
    public bool CanChange => CanEdit && Selected?.Issue.IsOpen == true;
    public bool CanMarkSiteTold => CanChange && Selected?.Issue.NotifiedDate is null;
    public string MarkSiteToldLabel => Selected?.Issue.NotifiedDate is null ? "Mark Site Told" : "Site Told";
    public bool ShowSiteNotToldCallout => Selected?.IsSiteNotTold == true;

    /// <summary>Site and unit names link to the Site Workspace (the Site Workspace decision) only while the shell offers it.</summary>
    public bool CanOpenSite => SiteWorkspaceNavigator.IsAvailable && Selected?.SiteId is > 0;
    public bool CanOpenUnit => CanOpenSite && Selected?.Unit?.id is > 0;

    [RelayCommand]
    private void OpenSite()
    {
        if (Selected?.SiteId is { } siteId) SiteWorkspaceNavigator.Open(siteId);
    }

    [RelayCommand]
    private void OpenUnit()
    {
        if (Selected is { SiteId: { } siteId, Unit.id: { } unitId }) SiteWorkspaceNavigator.Open(siteId, unitId);
    }

    /// <summary>Closes the detail pane (the list gets its width back).</summary>
    [RelayCommand]
    private void CloseDetails() => Selected = null;

    /// <summary>Picks a follow-up from the timeline; picking the selected one again closes the pane.</summary>
    [RelayCommand]
    private void SelectRow(IssueRow? row) => Selected = row is not null && ReferenceEquals(row, Selected) ? null : row;

    /// <summary>
    /// What happened to the selected follow-up, oldest first: opened, site told, responsible, service call logged and closed,
    /// retested, resolved (with the resolution when a passing retest resolved it).
    /// </summary>
    public IReadOnlyList<FollowUpHistoryEntry> History
    {
        get
        {
            if (Selected is not { } row) return Array.Empty<FollowUpHistoryEntry>();
            var list = new List<FollowUpHistoryEntry> { new(row.Opened, "Opened from the failed result", FollowUpHistoryEntry.Opened) };
            if (row.Issue.NotifiedDate is { } told) list.Add(new(told.ToIsoDay(), "Site told", FollowUpHistoryEntry.Told));
            if (row.HasResponsible) list.Add(new(string.Empty, "Responsible: " + row.ResponsibleText, FollowUpHistoryEntry.Assigned));
            list.AddRange(ServiceCallHistory(row));
            if (row.Issue.Response is { } answer)
                list.Add(new(answer.Date.ToIsoDay(), $"Site response: {answer.Kind}" + (answer.Note is { } note ? $" ({note})" : string.Empty),
                    FollowUpHistoryEntry.Service));
            if (row.Issue.RetestSessionId is not null) list.Add(new(string.Empty, "Retested", FollowUpHistoryEntry.Retested));
            if (!row.Issue.IsOpen)
                list.Add(new(row.ResolvedText, row.Issue.IsResolvedByRetest ? "Resolved: " + row.Issue.Resolution : "Resolved",
                    FollowUpHistoryEntry.ResolvedKind));
            return list;
        }
    }

    [ObservableProperty] private string _severity = TestIssues.Major;
    [ObservableProperty] private string? _responsible;
    /// <summary>The day the site was told about the fault (optional).</summary>
    [ObservableProperty] private DateTime? _notifiedDate;
    [ObservableProperty] private string? _resolution;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>The names already used as Responsible, for Assign's menu (most used first).</summary>
    public BulkObservableCollection<string> KnownResponsibles { get; } = new();

    public bool HasKnownResponsibles => KnownResponsibles.Count > 0;

    partial void OnSelectedChanged(IssueRow? value)
    {
        ValidationMessage = null;
        Severity = value?.Issue.Severity ?? TestIssues.Major;
        Responsible = value?.Issue.Responsible;
        NotifiedDate = value?.Issue.NotifiedDate?.Date;
        Resolution = value?.Issue.Resolution;
        InboxSelected = value is not null && Items.Contains(value) ? value : null;
        RefreshTimelineSelection();
        LoadArtifacts();
    }

    [RelayCommand]
    public void Refresh() => Reload(keepEdits: false);

    /// <summary>
    /// Reloads every follow-up. With <paramref name="keepEdits"/> (after Mark Site Told, Assign, Save Details or an artifact
    /// record link) what was typed into the selected follow-up's boxes and not saved yet, the resolution above all, stays.
    /// </summary>
    private void Reload(bool keepEdits)
    {
        _ = Loading.Run("the follow-ups", () =>
        {
            var units = EquipmentManager.GetUnits().Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
            var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name);
            // Open and resolved: the Resolved folder and the timeline show both.
            var issues = TestIssues.Get(includeResolved: true);
            return (Issues: issues, Units: units, Sites: sites, Artifacts: ArtifactCounts(issues.Select(i => i.UnitId)),
                Calls: LinkedServiceCalls(issues), Pending: PendingSync.Load());
        }, data =>
        {
            PendingSync.Use(data.Pending);
            var keep = Selected?.Issue.Id;   // read here, not captured: Retry runs this again later
            var edits = (Severity, Responsible, NotifiedDate, Resolution);
            var loaded = new List<IssueRow>();
            foreach (var issue in data.Issues)
            {
                data.Units.TryGetValue(issue.UnitId, out var unit);
                var site = unit?.SiteID is { } sid && data.Sites.TryGetValue(sid, out var n) ? n : null;
                var call = issue.ServiceCallId is { } callId ? data.Calls.GetValueOrDefault(callId) : null;
                loaded.Add(new IssueRow(issue, unit, site, data.Artifacts.GetValueOrDefault(issue.Id), call)
                    { NotSynced = PendingSync.IsPending("TestIssues", issue.Id) });
            }

            _all = loaded;
            var open = _all.Where(i => i.Issue.IsOpen).ToList();
            Summary = $"{open.Count} open · {open.Count(i => i.IsCritical)} critical · "
                      + $"{open.Count(i => i.IsSiteNotTold)} not yet reported to the site";
            KnownResponsibles.ReplaceAll(_all.Where(r => r.HasResponsible).GroupBy(r => r.ResponsibleText, StringComparer.CurrentCultureIgnoreCase)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).Select(g => g.First().ResponsibleText).Take(8));
            OnPropertyChanged(nameof(HasKnownResponsibles));
            RebuildSiteFolders();
            // An insights filter whose bar is gone (nothing open matches it any more) is dropped with its chip.
            if (InsightFilter is { } insight && !_all.Any(insight.Test)) _insightKey = null;
            ApplyFilter(keep, keepSelectedWhenHidden: true);
            if (keepEdits && keep is not null && Selected?.Issue.Id == keep)
                (Severity, Responsible, NotifiedDate, Resolution) = edits;
        });
    }

    [ObservableProperty] private string _summary = string.Empty;

    /// <summary>
    /// The filter was typed in: the selected follow-up stays selected if it is still shown, and what was typed into its
    /// edit boxes (not saved yet) stays too (A18-03). A reload (<see cref="Refresh"/>) shows the stored values.
    /// </summary>
    private void ApplyFilter(bool rebuildCharts = true)
    {
        var keep = Selected?.Issue.Id;
        var (severity, responsible, notified, resolution) = (Severity, Responsible, NotifiedDate, Resolution);
        ApplyFilter(keep, keepSelectedWhenHidden: false, rebuildCharts);
        if (keep is null || Selected?.Issue.Id != keep) return;
        (Severity, Responsible, NotifiedDate, Resolution) = (severity, responsible, notified, resolution);
    }

    /// <summary>
    /// Shows the folder's follow-ups that match the filters and rebuilds the insights and the timeline. The follow-up
    /// <paramref name="keep"/> stays selected while it is still shown (or, after a reload, while it still exists).
    /// </summary>
    private void ApplyFilter(int? keep, bool keepSelectedWhenHidden, bool rebuildCharts = true)
    {
        var text = FilterText.Trim();
        var insight = InsightFilter;
        var rows = _all.Where(Folder.Test)
            .Where(r => insight is null || insight.Test(r))
            .Where(r => text.Length == 0 || Matches(r, text));
        _replacingItems = true;
        try
        {
            Items.ReplaceAll(Folder.Key == FollowUpFolder.Resolved
                ? rows.OrderByDescending(r => r.Issue.ResolvedDate)
                : rows.OrderBy(r => r.IsSiteNotTold ? 0 : 1).ThenBy(r => r.IsEscalated ? 0 : 1).ThenByDescending(r => r.DaysOpen).ThenBy(r => r.Issue.Id));
        }
        finally
        {
            _replacingItems = false;
        }

        // The typed filter changes neither the counts, the insights nor the timeline.
        if (rebuildCharts)
        {
            foreach (var f in Folders.Where(f => !f.IsHeader)) f.Count = _all.Count(f.Test);
            RebuildInsights();
            RebuildTimeline();
        }

        var shown = keep is null ? null
            : Items.FirstOrDefault(i => i.Issue.Id == keep)
              ?? (keepSelectedWhenHidden || IsTimeline ? _all.FirstOrDefault(i => i.Issue.Id == keep) : null);
        // A new row object (after a reload) or a hidden one: select it again so the pane shows the stored values.
        if (!ReferenceEquals(shown, Selected)) Selected = shown;
        else InboxSelected = shown is not null && Items.Contains(shown) ? shown : null;

        OnPropertyChanged(nameof(HasNoItems));
        OnPropertyChanged(nameof(NoMatches));
        OnPropertyChanged(nameof(FolderIsEmpty));
        OnPropertyChanged(nameof(FolderEmptyTitle));
        OnPropertyChanged(nameof(ListCount));
    }

    private static bool Matches(IssueRow row, string text) =>
        row.SiteName.ContainsText(text) || row.UnitText.ContainsText(text) || row.Issue.TestName.ContainsText(text)
        || row.Issue.Responsible.ContainsText(text) || row.Issue.Severity.ContainsText(text);

    /// <summary>Saves severity, responsibility and the date the site was told.</summary>
    [RelayCommand]
    private void SaveDetails() => Save("Follow-up saved");

    /// <summary>Saves severity, responsible and the date told as they are in the boxes; false when nothing was saved.</summary>
    private bool Save(string done)
    {
        if (!CanChange || Selected is not { } row) return false;
        ValidationMessage = null;
        var notified = NotifiedDate?.Date;
        ValidationMessage = Attempt(() => TestIssues.Update(row.Issue.Id, Severity, Responsible, notified), "Could not save the follow-up.");
        if (ValidationMessage is not null) return false;
        NotifyUser("Follow-ups", done);
        Reload(keepEdits: true);
        return true;
    }

    /// <summary>*Mark Site Told*: the site was told today, saved in one click with the other details in the boxes.</summary>
    [RelayCommand]
    private void MarkSiteTold()
    {
        if (!CanMarkSiteTold) return;
        var before = NotifiedDate;
        NotifiedDate = DateTime.Today;
        if (!Save("Site told today")) NotifiedDate = before;
    }

    /// <summary>*Assign*: makes <paramref name="name"/> (or what is typed in Responsible) responsible, and saves.</summary>
    [RelayCommand]
    private void Assign(string? name)
    {
        if (!CanChange) return;
        if (name is not null) Responsible = name;
        if (string.IsNullOrWhiteSpace(Responsible))
        {
            ValidationMessage = "Type who is responsible (for example: the service engineer or the site contact).";
            return;
        }

        Save("Responsible: " + Responsible!.Trim());
    }

    [RelayCommand]
    private void Resolve()
    {
        if (!CanChange || Selected is not { } row) return;
        ValidationMessage = null;
        if (string.IsNullOrWhiteSpace(Resolution))
        {
            ValidationMessage = "Describe how the fault was fixed (for example: 'Collimator recalibrated by service; retest passed').";
            return;
        }

        var notified = NotifiedDate?.Date;
        ValidationMessage = Attempt(() =>
        {
            // Resolve saves the details too, so nothing typed above is lost.
            TestIssues.Update(row.Issue.Id, Severity, Responsible, notified);
            TestIssues.Resolve(row.Issue.Id, Resolution, DateTime.UtcNow);
        }, "Could not resolve the follow-up.");
        if (ValidationMessage is not null) return;
        NotifyUser("Follow-ups", "Follow-up resolved: moved to Resolved");
        Refresh();
    }
}

/// <summary>A folder of the Follow-ups inbox rail (or the "By site" heading above the site folders).</summary>
public sealed partial class FollowUpFolder : ObservableObject
{
    public const string Open = "open";
    public const string NeedsNotice = "notice";
    public const string Escalated = "escalated";
    public const string Resolved = "resolved";

    public FollowUpFolder(string key, string label, Lucide.Avalonia.LucideIconKind icon, Func<IssueRow, bool> test,
        bool isAlert = false, bool isSite = false)
    {
        Key = key;
        Label = label;
        Icon = icon;
        Test = test;
        IsAlert = isAlert;
        IsSite = isSite;
    }

    public static FollowUpFolder Header(string label) => new("head:" + label, label, Lucide.Avalonia.LucideIconKind.Building, _ => false) { IsHeader = true };

    public string Key { get; }
    public string Label { get; }
    public Lucide.Avalonia.LucideIconKind Icon { get; }
    public Func<IssueRow, bool> Test { get; }
    public bool IsAlert { get; }
    public bool IsSite { get; }

    /// <summary>A site folder's site id (0: follow-ups whose unit has no site).</summary>
    public int SiteKey { get; init; }
    public bool IsHeader { get; private init; }
    public bool IsFolder => !IsHeader;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CountText), nameof(ShowsAlert))]
    private int _count;

    [ObservableProperty] private bool _isSelected;

    public string CountText => Count == 0 ? string.Empty : Count.ToString(System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>Needs site notice with something in it: its count is drawn as a warning.</summary>
    public bool ShowsAlert => IsAlert && Count > 0;
}

/// <summary>One line of the detail pane's history: when, what, and the kind (it picks the dot's colour).</summary>
public sealed record FollowUpHistoryEntry(string When, string What, string Kind)
{
    public const string Opened = "Opened";
    public const string Told = "Told";
    public const string Assigned = "Assigned";
    public const string Retested = "Retested";
    public const string ResolvedKind = "Resolved";
    public const string Service = "Service";

    public bool HasWhen => When.Length > 0;
    public bool IsOpened => Kind == Opened;
    public bool IsTold => Kind == Told;
    public bool IsAssigned => Kind == Assigned;
    public bool IsRetested => Kind == Retested;
    public bool IsResolved => Kind == ResolvedKind;
    public bool IsService => Kind == Service;
}

/// <summary>The audit trail (Admin): every recorded change, newest first, with a filter.</summary>
public partial class AuditLogViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private List<AuditEntry> _all = new();

    public AuditLogViewModel(DialogManager dialog)
    {
        _dialog = dialog;
        Message = Attempt(() => _all = AuditTrail.Recent(2000), "Could not read the audit trail.");
        ApplyFilter();
    }

    public BulkObservableCollection<AuditEntry> Entries { get; } = new();
    public bool HasNoEntries => Entries.Count == 0;

    [ObservableProperty] private string? _filterText;
    partial void OnFilterTextChanged(string? value) => ApplyFilter();

    [ObservableProperty] private string? _message;

    public string CountText => $"{Entries.Count} of the latest {_all.Count} changes";

    private void ApplyFilter()
    {
        var words = (FilterText ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Entries.ReplaceAll(_all.Where(e =>
        {
            var text = $"{e.UserName} {e.Entity} {e.EntityId} {e.Action} {e.Field} {e.OldValue} {e.NewValue}";
            return words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
        }));

        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(HasNoEntries));
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
