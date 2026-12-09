using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using ShadUI;

namespace Olympus_2.ViewModels;

// The page around the panes (UI/UX unification, DCM items): the page header and its scope chip, feedback (banner and toasts in
// place of the old one-line status text), the series list's keys and row actions, the side panel's counts, and Save series in a
// side sheet.
public sealed partial class DicomViewerViewModel
{
    /// <summary>The page header's lead on the DICOM Viewer page.</summary>
    public const string PageLead = "Open DICOM images, measure on them, and save anonymised series to a unit.";

    /// <summary>The header's lead in a viewer window that shows a saved series.</summary>
    public const string SavedLead = "A saved series of a unit: compare it with its baseline and mark key images.";

    // ------------------------------------------------------------------ page header (DCM-01, DCM-04)

    /// <summary>
    /// The page header shows: on the DICOM Viewer page, and in a viewer window while its active pane holds a saved series (for the scope
    /// chip). Never in the Compact chrome or under a host that carries the ribbon.
    /// </summary>
    public bool ShowsPageHeader => ShowsRibbon && (!IsHosted || SavedScope is not null);

    /// <summary>The header's primary, Import (Ctrl+O): on the page only, so a viewer window's header shows no button.</summary>
    public System.Windows.Input.ICommand? HeaderImportCommand => IsHosted ? null : ImportFilesCommand;

    /// <summary>The header's lead: the page's job, or in a viewer window what can be done with a saved series.</summary>
    public string HeaderLead => IsHosted ? SavedLead : PageLead;

    /// <summary>
    /// The scope chip (S8): "site · unit · scan setting" of the saved series in the active pane, null when it shows an imported series
    /// or nothing.
    /// </summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsPageHeader))]
    private string? _savedScope;

    /// <summary>Recomputes <see cref="SavedScope"/> from the active pane's saved series (reads the unit and its site).</summary>
    private void RefreshSavedScope()
    {
        if (ActivePane.SavedSeries is not { } s)
        {
            SavedScope = null;
            SavedRequest = null;
            return;
        }
        var unit = EquipmentManager.GetUnits().FirstOrDefault(u => u.id == s.UnitId);
        var site = unit is null ? null : EquipmentManager.GetSites().FirstOrDefault(x => x.SiteID == unit.SiteID)?.Name;
        SavedScope = ScopeText(site, unit is null ? $"Unit {s.UnitId}" : UnitLabel(unit.Modality, unit.Make, unit.Model), s.ScanSetting);
        SavedRequest = unit?.SiteID is { } siteId ? SiteWorkspaceRequest.ImageSeries(siteId, s.UnitId, s.Id) : null;
    }

    /// <summary>
    /// Where the active pane's saved series lives in the Site Workspace (DCM-04): its unit's Images tab with the series selected; null
    /// for an imported series or a unit without a site.
    /// </summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanOpenInSiteWorkspace))]
    private SiteWorkspaceRequest? _savedRequest;

    /// <summary>The header's Open in Site Workspace shows: a saved series, and a shell that has the hub (not for a client).</summary>
    public bool CanOpenInSiteWorkspace => SavedRequest is not null && SiteWorkspaceNavigator.IsAvailable;

    /// <summary>Open in Site Workspace (DCM-04): the hub opens on the series' unit, Images tab, with the series selected.</summary>
    [RelayCommand]
    private void OpenInSiteWorkspace()
    {
        if (SavedRequest is { } request) SiteWorkspaceNavigator.Open(request);
    }

    /// <summary>"Cedar Ridge Imaging · CT · SOMATOM go.Up · ACR 120 kV": the parts that are known, joined.</summary>
    internal static string ScopeText(string? site, string unit, string? scanSetting) =>
        string.Join(" · ", new[] { site, unit, scanSetting }.Where(p => !string.IsNullOrWhiteSpace(p)));

    private static string UnitLabel(string? modality, string? make, string? model) =>
        string.Join(" · ", new[] { modality, string.Join(" ", new[] { make, model }.Where(p => !string.IsNullOrWhiteSpace(p))) }
            .Where(p => !string.IsNullOrWhiteSpace(p)));

    /// <summary>The active pane's saved series changed (opened, closed, made the baseline): the scope chip follows.</summary>
    private void OnActivePaneSavedSeriesChanged(PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewerPaneViewModel.SavedSeries)) RefreshSavedScope();
    }

    // ------------------------------------------------------------------ feedback (DCM-02)

    /// <summary>The viewer's toasts (a ToastHost in DicomViewerView, so a viewer window has them too).</summary>
    public ToastManager Toast { get; } = new();

    protected override ToastManager? Toasts => Toast;

    /// <summary>The next success toast's action (Open in Site Workspace after Save series), used once.</summary>
    private (string Label, Action Run)? _doneAction;

    /// <summary>The banner over the panes: a problem or notice from the last action, null when there is none (DCM-02).</summary>
    [ObservableProperty] private string? _notice;

    /// <summary>The banner's tone: Info, Warn or Bad (<see cref="Controls.Banner"/>).</summary>
    [ObservableProperty] private string _noticeTone = Controls.Banner.Info;

    /// <summary>The banner's one action: "Show list" when files were skipped, else "Dismiss".</summary>
    [ObservableProperty] private string? _noticeActionText;

    /// <summary>
    /// Every outcome still lands in <see cref="StatusText"/> (one place for the words); this decides how it is shown (S7): a success
    /// is a toast, a problem or notice the banner over the panes, progress its own bar (import in the Series tab, download on the pane).
    /// </summary>
    partial void OnStatusTextChanged(string? value)
    {
        var kind = ViewerNotices.Classify(value);
        if (kind == ViewerNoticeKind.Done)
        {
            Notice = null;
            if (_doneAction is { } act) NotifyUser("DICOM Viewer", value!, act.Label, act.Run);
            else NotifyUser("DICOM Viewer", value!);
            _doneAction = null;
            return;
        }
        if (kind is ViewerNoticeKind.None or ViewerNoticeKind.Progress && !ViewerNotices.IsBannerProgress(value))
        {
            Notice = null;
            return;
        }
        NoticeTone = kind switch
        {
            ViewerNoticeKind.Problem => Controls.Banner.Warn,
            ViewerNoticeKind.Failure => Controls.Banner.Bad,
            _ => Controls.Banner.Info,
        };
        NoticeActionText = kind == ViewerNoticeKind.Progress ? null : HasSkipped && value!.Contains("skipped", StringComparison.Ordinal) ? "Show list" : "Dismiss";
        Notice = value;
    }

    /// <summary>The banner's action: shows the skipped files (Series tab, list open), or dismisses the banner.</summary>
    [RelayCommand]
    private void NoticeAction()
    {
        if (NoticeActionText == "Show list")
        {
            SelectedSideTab = SidePanelTab.Series;
            IsSkippedListOpen = true;
        }
        Notice = null;
    }

    // ------------------------------------------------------------------ side panel counts and skipped files (DCM-09)

    /// <summary>True while the skipped files list shows under the series list (the Series tab's "N skipped" pill opens it).</summary>
    [ObservableProperty] private bool _isSkippedListOpen;

    /// <summary>The Series tab's warn pill: "12 skipped".</summary>
    public string SkippedPillText => $"{Skipped.Count.ToString(CultureInfo.CurrentCulture)} skipped";

    [RelayCommand]
    private void ToggleSkippedList() => IsSkippedListOpen = !IsSkippedListOpen;

    // ------------------------------------------------------------------ series list keys and row actions (DCM-08)

    /// <summary>
    /// Opens the selected series in pane <paramref name="number"/> (1 to 4), first widening the layout when that pane is not on
    /// the page (pane 2 needs 1 × 2, panes 3 and 4 need 2 × 2). The series list row's "Open in pane" menu.
    /// </summary>
    [RelayCommand]
    private void OpenInPaneNumber(string? number)
    {
        if (SelectedSeries is not { } item || !int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || n is < 1 or > 4) return;
        if (Panes.Count < n) Layout = n <= 2 ? 2 : 4;
        OpenInPane(item, Panes[n - 1]);
    }

    /// <summary>
    /// Takes a series off the list (Del on the list, the row's ⋯ menu). Its files are never touched, and a pane that shows it keeps
    /// it; Undo (10 s) puts it back where it was.
    /// </summary>
    [RelayCommand]
    private void RemoveSeries(ImportedSeriesItem? item)
    {
        item ??= SelectedSeries;
        if (item is null || Series.IndexOf(item) is var at && at < 0) return;
        DoWithUndo("Remove from list", $"Removed {item.Title} from the list", () =>
            {
                Series.Remove(item);
                if (ReferenceEquals(SelectedSeries, item)) SelectedSeries = Series.Count == 0 ? null : Series[Math.Min(at, Series.Count - 1)];
            },
            () =>
            {
                if (!Series.Contains(item)) Series.Insert(Math.Min(at, Series.Count), item);
            },
            () => { }, "Could not remove the series from the list.");
    }

    /// <summary>Opens the series in the active pane and shows its DICOM header (the row's ⋯ menu).</summary>
    [RelayCommand]
    private void ShowSeriesHeader(ImportedSeriesItem? item)
    {
        item ??= SelectedSeries;
        if (item is null) return;
        if (!ReferenceEquals(ActivePane.Series, item.Series)) OpenInPane(item);
        SelectedSideTab = SidePanelTab.Header;
    }

    /// <summary>Save series for one row of the list: that series ticked in the Save series sheet.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveToUnit))]
    private void SaveSeriesOf(ImportedSeriesItem? item)
    {
        if ((item ?? SelectedSeries) is { } chosen) OpenSaveSheet(chosen.Series);
    }

    // ------------------------------------------------------------------ Save series in a side sheet (DCM-03)

    /// <summary>The Save series side sheet beside the panes (S4): the active pane stays in view while a series is described.</summary>
    public SideSheetState<SaveSeriesViewModel> SaveSheet { get; } = new();

    public bool IsSaveSheetOpen => SaveSheet.IsOpen;

    private void OnSaveSheetPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SideSheetState<SaveSeriesViewModel>.IsOpen)) OnPropertyChanged(nameof(IsSaveSheetOpen));
    }

    /// <summary>
    /// Opens Save series for <paramref name="chosen"/> (ticked) with every imported series listed, so several can be saved together.
    /// A sheet already open stays as it is. Ticking a row shows that series in the active pane.
    /// </summary>
    private void OpenSaveSheet(ImportedSeries chosen)
    {
        if (SaveSheet.IsOpen) return;
        var all = Series.Select(i => i.Series).ToList();
        if (!all.Contains(chosen)) all.Insert(0, chosen);
        var editor = new SaveSeriesViewModel(Dialog, all, chosen: chosen) { Sheet = SaveSheet, ShowSeries = ShowInActivePane };
        SaveSheet.Open(editor, (closed, saved) =>
        {
            if (!saved || closed.Result.Count == 0) return;
            // DCM-04: the toast offers the saved series in the Site Workspace (its unit's Images tab, the first series selected).
            if (closed.SelectedUnit is { id: { } unitId, SiteID: { } siteId } && SiteWorkspaceNavigator.IsAvailable)
            {
                var request = SiteWorkspaceRequest.ImageSeries(siteId, unitId, closed.Result[0]);
                _doneAction = ("Open in Site Workspace", () => SiteWorkspaceNavigator.Open(request));
            }
            StatusText = $"Saved {closed.Result.Count} series to the unit.";
        });
    }

    /// <summary>Shows an imported series in the active pane unless it already shows it (a row ticked in the Save series sheet).</summary>
    private void ShowInActivePane(ImportedSeries series)
    {
        if (ReferenceEquals(ActivePane.Series, series)) return;
        if (Series.FirstOrDefault(i => ReferenceEquals(i.Series, series)) is { } item) OpenInPane(item);
    }
}

/// <summary>How the viewer shows a status sentence (DCM-02).</summary>
public enum ViewerNoticeKind
{
    /// <summary>Nothing to show.</summary>
    None,
    /// <summary>Work under way ("Reading files…", "Downloading …"): its own progress bar, or an Info banner.</summary>
    Progress,
    /// <summary>A success: a toast.</summary>
    Done,
    /// <summary>A notice (an instruction, a cancelled import): an Info banner.</summary>
    Notice,
    /// <summary>Something the user should fix or know is missing: a Warn banner.</summary>
    Problem,
    /// <summary>An action that failed ("Could not …"): a Bad banner.</summary>
    Failure,
}

/// <summary>Sorts the viewer's status sentences into toasts, banners and progress (DCM-02). Pure, so it is tested without a view.</summary>
public static class ViewerNotices
{
    private static readonly string[] DonePrefixes =
        ["Imported ", "Saved ", "Image saved: ", "Summary copied.", "Sent ", "Marked as the baseline", "Baseline of "];

    private static readonly string[] ProblemPrefixes =
        ["Some files", "Changes aren't saved", "This series' images are not shown", "This series has no", "No ", "Open a", "Import or open",
         "Simulated images", "Not available offline"];

    /// <summary>What kind of sentence <paramref name="text"/> is.</summary>
    public static ViewerNoticeKind Classify(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return ViewerNoticeKind.None;
        if (text.StartsWith("Could not", StringComparison.Ordinal)) return ViewerNoticeKind.Failure;
        if (text.Contains("skipped", StringComparison.Ordinal) || ProblemPrefixes.Any(p => text.StartsWith(p, StringComparison.Ordinal)))
            return ViewerNoticeKind.Problem;
        if (text.EndsWith('…') || text.StartsWith("Downloading", StringComparison.Ordinal)) return ViewerNoticeKind.Progress;
        if (DonePrefixes.Any(p => text.StartsWith(p, StringComparison.Ordinal)) || text.Contains("marked as a key image", StringComparison.Ordinal)
            || text.Contains("no longer a key image", StringComparison.Ordinal))
            return ViewerNoticeKind.Done;
        return ViewerNoticeKind.Notice;
    }

    /// <summary>
    /// Progress shown as an Info banner: everything but reading files (the Series tab's bar) and downloading (the bar on the pane).
    /// </summary>
    public static bool IsBannerProgress(string? text) =>
        Classify(text) == ViewerNoticeKind.Progress && !text!.StartsWith("Reading files", StringComparison.Ordinal)
                                                     && !text.StartsWith("Downloading", StringComparison.Ordinal);
}
