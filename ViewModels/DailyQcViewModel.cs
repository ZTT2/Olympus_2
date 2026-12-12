using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Daily QC page (wave 7, DQC-01..10): a site technologist's client account records today's daily and weekly QC values
/// for one site in a Today list grouped by unit (Enter records and moves on), sees each record's review state (My records) and
/// a rejected value at the top, and asks its physicist for a retest or for checks to be set up. The physicist's QC page (rooms,
/// the day grid, history) stays one click away (View last 4 weeks). Recording updates the row and the totals in place.
/// </summary>
public sealed partial class DailyQcViewModel : PageViewModel, IKeptPage
{
    public const string Title = "Daily QC";

    private DialogManager? _dialog;
    private ToastManager? _toast;
    private QcTodayData _data = QcTodayData.Empty;
    private bool _showing;

    public DailyQcViewModel()
    {
        ReadPreference();
        Reload();
    }

    public DialogManager Dialog => _dialog ??= NewDialog();
    public ToastManager Toast => _toast ??= new ToastManager();
    protected override ToastManager? Toasts => Toast;

    private static DialogManager NewDialog()
    {
        var dialog = new DialogManager();
        dialog.Register<ClientRequestDialogView, ClientRequestDialogViewModel>();
        return dialog;
    }

    /// <summary>Asks the shell to open the physicist's QC page (rooms, day grid and history): View last 4 weeks.</summary>
    public Action? OpenAllChecks { get; set; }

    /// <summary>Asks the view to put the cursor in the first value box after <paramref name="after"/> (null: the first one).</summary>
    public event Action<DailyQcRow?>? FocusRequested;

    /// <summary>Only a client account sends requests to its physicist (#41); staff who open the page only record.</summary>
    public static bool CanAsk => ClientAccess.IsClient(GlobalConfig.currentUser);

    // ------------------------------------------------------------------ header and site

    public IReadOnlyList<Sites> Sites => _data.Sites;
    public bool CanPickSite => Sites.Count > 1;

    [ObservableProperty] private Sites? _selectedSite;

    partial void OnSelectedSiteChanged(Sites? oldValue, Sites? newValue)
    {
        if (!_showing && newValue is not null && oldValue?.SiteID != newValue.SiteID) Reload();
    }

    public string SiteName => _data.Site?.Name ?? "your site";

    public string Lead => _data.Site is null
        ? "No sites have been assigned to your account yet. Please contact your medical physicist."
        : $"Today's checks for {SiteName} · {DateTime.Today.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture)}. Type a value and press Enter.";

    // ------------------------------------------------------------------ Today list

    public IReadOnlyList<DailyQcUnitGroup> Groups { get; private set; } = [];
    public bool HasUnits => Groups.Count > 0;
    public bool ShowsNoUnits => Loading.HasLoaded && !HasUnits;

    public string NoUnitsTitle => _data.Site is null ? "No sites yet" : "No units yet";
    public string NoUnitsHint => _data.Site is null
        ? "Your medical physicist assigns your sites on the Admin page."
        : "Your medical physicist sets up the units and checks.";

    private IEnumerable<DailyQcRow> Rows => Groups.SelectMany(g => g.Rows);

    [ObservableProperty] private string _dueText = "0";
    [ObservableProperty] private string _missedText = "0";
    [ObservableProperty] private string _outsideText = "0";
    [ObservableProperty] private string _doneText = "0 of 0";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasDue))] private int _dueCount;
    public bool HasDue => DueCount > 0;

    /// <summary>The newest rejected value whose check has not been recorded again since (DQC-06), as one sentence.</summary>
    [ObservableProperty] private string? _rejectedNotice;

    private DailyQcRow? _rejectedRow;

    // ------------------------------------------------------------------ My records

    public IReadOnlyList<DailyQcRecordRow> Records { get; private set; } = [];
    public bool HasRecords => Records.Count > 0;
    public int WaitingCount => _data.Recent.Count(r => r.Record.IsAwaitingReview);
    public bool HasWaiting => WaitingCount > 0;

    // ------------------------------------------------------------------ actions

    /// <summary>Start today's checks (Ctrl+N): the cursor goes to the first check that still needs a value.</summary>
    [RelayCommand]
    private void StartChecks() => FocusRequested?.Invoke(null);

    [RelayCommand]
    private void ViewLastWeeks() => OpenAllChecks?.Invoke();

    /// <summary>Reload (F5): reads the sites, today's checks and the recent records again, keeping the site.</summary>
    [RelayCommand]
    private void Reload() => LoadSite(SelectedSite?.SiteID);

    /// <summary>Reads the site's checks (null: the first site), keeping a scanned unit's focus (QC.18).</summary>
    private void LoadSite(int? siteId) =>
        _ = Loading.Run("today's QC checks", () => QcToday.Load(ClientAccess.VisibleSiteIds(GlobalConfig.currentUser), siteId, DateTime.Today), Show);

    public void RefreshOnReturn() => Reload();

    /// <summary>
    /// Records the row's value (Enter): a number, or for a check without a range a note. The row, its pills and the totals
    /// change in place (DQC-03), then the cursor moves to the next check that needs a value (DQC-02).
    /// </summary>
    [RelayCommand]
    private void Record(DailyQcRow? row)
    {
        if (row is null) return;
        var text = row.Input?.Trim();
        if (RecordLinks.Parse(text) is not null)
        {
            // QC.18: a label scanned while the cursor was in a value box is a scan, not a value.
            row.Input = string.Empty;
            ReadScan(text);
            return;
        }
        double? value = null;
        string? note = null;
        if (!string.IsNullOrEmpty(text))
        {
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var v)) value = v;
            else if (row.Check.HasLimits)
            {
                row.Problem = "Type a number.";
                return;
            }
            else note = text;
        }
        else if (row.Check.HasLimits)
        {
            row.Problem = "Type a value.";
            return;
        }

        QcRecord? recorded = null;
        if (Attempt(() => recorded = QualityControl.Record(row.Check.Id ?? 0, DateTime.Today, value, null, note),
                "Could not record the value.") is { } problem)
        {
            row.Problem = problem;
            return;
        }

        row.Show(recorded);
        ShowTotals();
        ShowRejected();
        if (row.IsOutside) NotifyUser(Title, $"{row.Name} recorded: {row.OutsideMessage}", success: false);
        FocusRequested?.Invoke(row);
    }

    /// <summary>Tell my physicist (DQC-07): the retest request (#41) for the row's unit, its note naming the check and value.</summary>
    [RelayCommand]
    private void TellPhysicist(DailyQcRow? row)
    {
        if (row?.Latest is not { } record || !CanAsk || _data.Site?.SiteID is not { } siteId) return;
        var unit = Groups.FirstOrDefault(g => g.Rows.Contains(row))?.Unit;
        var request = new ClientRequestDialogViewModel(Dialog, siteId, SiteName, unit);
        request.Request.PreferredFrom = DateTime.Today;
        request.Request.Note = $"Daily QC: {row.Name} on {record.Performed.ToString("d MMM yyyy", CultureInfo.CurrentCulture)} read " +
                   $"{DailyQcWords.Value(record, row.Check)} (allowed {row.RangeText}, QC record {record.Id}).";
        Dialog.CreateDialog(request)
            .WithSuccessCallback(_ => NotifyUser(Title, "Your request was sent to your medical physicist."))
            .Dismissible()
            .Show();
    }

    /// <summary>Ask my physicist to set up checks (DQC-09): a visit request with the note prefilled.</summary>
    [RelayCommand]
    private void AskForChecks(DailyQcUnitGroup? group)
    {
        if (group is null || !CanAsk || _data.Site?.SiteID is not { } siteId) return;
        var request = new ClientRequestDialogViewModel(Dialog, siteId, SiteName, null);
        request.Request.Note = $"Please set up daily QC for {Units.MakeModelLabel(group.Unit)}.";
        Dialog.CreateDialog(request)
            .WithSuccessCallback(_ => NotifyUser(Title, "Your request was sent to your medical physicist."))
            .Dismissible()
            .Show();
    }

    /// <summary>Record it again: the cursor goes to the rejected check's value box.</summary>
    [RelayCommand]
    private void RecordAgain()
    {
        if (_rejectedRow is not null) FocusRequested?.Invoke(PreviousOf(_rejectedRow));
    }

    /// <summary>The row before <paramref name="row"/> (so the view's "next after" lands on it), or null for the first row.</summary>
    private DailyQcRow? PreviousOf(DailyQcRow row)
    {
        DailyQcRow? previous = null;
        foreach (var r in Rows)
        {
            if (ReferenceEquals(r, row)) return previous;
            previous = r;
        }

        return null;
    }

    // ------------------------------------------------------------------ showing

    private void Show(QcTodayData data)
    {
        _data = data;
        _showing = true;
        try
        {
            OnPropertyChanged(nameof(Sites));
            OnPropertyChanged(nameof(CanPickSite));
            SelectedSite = data.Site;
        }
        finally
        {
            _showing = false;
        }

        _allGroups = data.Units.Select(u => new DailyQcUnitGroup(u, u.Checks.Select(c => new DailyQcRow(c, u.Label)).ToList())).ToList();
        ActiveRow = null;
        Records = data.Recent.Select(r => new DailyQcRecordRow(r)).ToList();
        foreach (var name in new[]
                 {
                     nameof(NoUnitsTitle), nameof(NoUnitsHint), nameof(Records),
                     nameof(HasRecords), nameof(WaitingCount), nameof(HasWaiting), nameof(SiteName), nameof(Lead)
                 })
            OnPropertyChanged(name);
        ApplyFocus();   // QC.18: a scanned unit's checks alone; else every unit (the totals follow what is shown)
        ShowRejected();
    }

    /// <summary>The totals from the rows as they stand (after a load, and in place after each Record).</summary>
    private void ShowTotals()
    {
        var (due, missed, outside, done, total) = QcToday.Counts(Rows.Select(r => new QcTodayCheck(r.Check, r.State, r.Latest)));
        DueCount = due + missed;
        DueText = due.ToString(CultureInfo.CurrentCulture);
        MissedText = missed.ToString(CultureInfo.CurrentCulture);
        OutsideText = outside.ToString(CultureInfo.CurrentCulture);
        DoneText = $"{done} of {total}";
    }

    private void ShowRejected()
    {
        // The newest rejected record whose check has no newer record since (recorded again clears it).
        var rejected = _data.Recent.FirstOrDefault(r => r.Record.IsRejected);
        _rejectedRow = rejected is null ? null : Rows.FirstOrDefault(r => r.Check.Id == rejected.Record.CheckId);
        var record = rejected?.Record;
        if (_rejectedRow is null || record is null
            || _rejectedRow.Latest is { } latest && latest.Id != record.Id && (latest.Performed, latest.Id).CompareTo((record.Performed, record.Id)) > 0)
        {
            _rejectedRow = null;
            RejectedNotice = null;
            return;
        }

        var note = string.IsNullOrWhiteSpace(record.ReviewNote) ? "" : $": \"{record.ReviewNote.Trim()}\"";
        RejectedNotice = $"Your physicist rejected {_rejectedRow.Name} on {_rejectedRow.UnitLabel} " +
                         $"({record.Performed.ToString("ddd d MMM", CultureInfo.CurrentCulture)}, {DailyQcWords.Value(record, _rejectedRow.Check)}){note}. Record it again.";
    }
}
