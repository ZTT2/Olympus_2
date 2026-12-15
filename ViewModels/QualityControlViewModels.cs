using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Qc;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A unit in the QC list, with how many of its checks are due or missed today.</summary>
public sealed class QcUnitRow : ObservableObject
{
    public QcUnitRow(Units unit, int due, int missed, int failed)
    {
        Unit = unit;
        Due = due;
        Missed = missed;
        Failed = failed;
    }

    public Units Unit { get; }
    public int Due { get; private set; }
    public int Missed { get; private set; }
    public int Failed { get; private set; }

    /// <summary>The unit's counts after a write to one of its checks (QC-08): the row is kept, so the selection and the details bar stay.</summary>
    internal void SetCounts(int due, int missed, int failed)
    {
        Due = due;
        Missed = missed;
        Failed = failed;
        OnPropertyChanged(string.Empty);
    }
    public string Label => $"{ExportService.UnitLabel(Unit)} · {Unit.Modality}";
    public string Detail => string.Join(" · ", new[] { Unit.Room is { Length: > 0 } r ? $"Room {r}" : null, Unit.SerialNumber is { Length: > 0 } s ? $"S/N {s}" : null }.Where(x => x is not null));
    public string StatusText => (Due, Missed, Failed) switch
    {
        (0, 0, 0) => "Up to date",
        _ => string.Join(" · ", new[] { Due > 0 ? $"{Due} due" : null, Missed > 0 ? $"{Missed} missed" : null, Failed > 0 ? $"{Failed} out of limit" : null }.Where(x => x is not null))
    };
    /// <summary>The unit in one line, as over the QC page's detail: "GE Revolution · CT · Room 5 · S/N 123".</summary>
    public string Line => string.Join(" · ", new[] { Label, Detail }.Where(x => x.Length > 0));

    /// <summary>The unit's pill tone (S5, DQC-08): out of limit bad, missed warn, due info, up to date ok.</summary>
    public string StatusTone => Failed > 0 ? Olympus_2.Controls.StatusBadgeCell.Bad
        : Missed > 0 ? Olympus_2.Controls.StatusBadgeCell.Warn
        : Due > 0 ? Olympus_2.Controls.StatusBadgeCell.Info
        : Olympus_2.Controls.StatusBadgeCell.Ok;

    public bool NeedsAttention => Missed > 0 || Failed > 0;
    public bool IsUpToDate => Due == 0 && !NeedsAttention;
    public bool IsDueOnly => Due > 0 && !NeedsAttention;
}

/// <summary>One check on the selected unit's checklist. The page's detail pane shows the selected one, with the box to record today's value.</summary>
public partial class QcCheckRow : ObservableObject
{
    private readonly QualityControlViewModel _owner;

    public QcCheckRow(QualityControlViewModel owner, QcDueItem item)
    {
        _owner = owner;
        Item = item;
    }

    public QcDueItem Item { get; private set; }

    /// <summary>
    /// The check's standing after a write to its unit (QC-08): the row is kept, so the value box keeps the focus and the
    /// detail pane its scroll. Every binding of the row is told (an empty property name).
    /// </summary>
    internal void Update(QcDueItem item, bool outOfLimit)
    {
        Item = item;
        _procedure = null;
        IsOutOfLimit = outOfLimit;
        OnPropertyChanged(string.Empty);
    }

    public QcCheck Check => Item.Check;
    public string Name => Check.Name;
    public string FrequencyText => Check.Frequency;
    public string LimitText => Check.LimitText;
    public string StateText => QcDayGrid.StateText(Check, Item.State, IsOutOfLimit);
    public bool IsDone => Item.State == QcDueState.Done;

    /// <summary>Done, and the latest value of the current period failed its limits ("Out of limit today / this week").</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StateText), nameof(IsDoneInLimit), nameof(IsDoneOutOfLimit))]
    private bool _isOutOfLimit;

    /// <summary>Done and within limits (the green status chip).</summary>
    public bool IsDoneInLimit => IsDone && !IsOutOfLimit;

    /// <summary>Done, but out of limit (the red status chip with the alert icon).</summary>
    public bool IsDoneOutOfLimit => IsDone && IsOutOfLimit;

    /// <summary>The label over the value box: "Today's value", with the check's units when it has them.</summary>
    public string ValueLabel => Check.Units is { Length: > 0 } u ? $"Today's value ({u})" : "Today's value";

    /// <summary>The value box's placeholder: the limits of a judged check, "Optional" for one that is not judged.</summary>
    public string ValuePlaceholder => Check.HasLimits ? Check.LimitText : "Optional";

    /// <summary>The Value column's title in the history: "Value", with the check's units when it has them.</summary>
    public string ValueColumnTitle => Check.Units is { Length: > 0 } u ? $"Value ({u})" : "Value";

    /// <summary>The hint under the value box.</summary>
    public string RecordHint => Check.HasLimits
        ? "Press Enter to record the value."
        : "Press Enter to record the value. Leave it blank to log that the check was performed.";
    public bool IsMissed => Item.State == QcDueState.Missed;
    public bool IsDue => Item.State == QcDueState.Due;

    /// <summary>Today is not one of the daily check's working days (the neutral "Not due today" chip).</summary>
    public bool IsNotDue => Item.State == QcDueState.NotDue;
    public string LastText => Item.LastPerformed is { } d ? $"Last {d.ToIsoDay()}" : "Never recorded";

    /// <summary>The check's units, shown as a labelled value in the detail pane ("—" when it has none).</summary>
    public string UnitsText => Check.Units is { Length: > 0 } u ? u : "—";

    /// <summary>The day the check was last performed, shown as a labelled value in the detail pane.</summary>
    public string LastRecordedText => Item.LastPerformed is { } d ? d.ToIsoDay() : "Never recorded";

    private QcProcedureCard? _procedure;

    /// <summary>The check's procedure card (QC.13): its steps and reference photo, folded beside the value box.</summary>
    public QcProcedureCard Procedure => _procedure ??= new QcProcedureCard(Check);

    /// <summary>The value to record (blank records the check as performed without a number).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(LiveResult), nameof(LiveTone), nameof(HasLiveResult))]
    private string? _value;

    /// <summary>
    /// What the value typed so far would record as (QC-04's live pill): "Pass" or "Fail" for a judged check,
    /// "Logged" for one with no range; null while the box is empty or not a number.
    /// </summary>
    public string? LiveResult => QcWords.LiveResult(Check, Value);

    /// <summary>The live pill's tone (S5): Ok, Bad or Neutral.</summary>
    public string LiveTone => QcWords.LiveTone(Check, Value);

    public bool HasLiveResult => LiveResult is not null && !IsDone;

    /// <summary>The status pill's tone (S5, DQC-08): Due info, Missed warn, Out of limit bad, Done ok, Not due neutral.</summary>
    public string StatusTone => Item.State switch
    {
        QcDueState.Done => IsOutOfLimit ? Olympus_2.Controls.StatusBadgeCell.Bad : Olympus_2.Controls.StatusBadgeCell.Ok,
        QcDueState.Missed => Olympus_2.Controls.StatusBadgeCell.Warn,
        QcDueState.Due => Olympus_2.Controls.StatusBadgeCell.Info,
        _ => Olympus_2.Controls.StatusBadgeCell.Neutral
    };

    /// <summary>Records the typed value (Enter in the value box).</summary>
    [RelayCommand]
    private void Record() => _owner.RecordCheck(this);
}

/// <summary>
/// Daily and weekly QC (physicist applications): each unit's checklist, what's due, missed and out of limit today,
/// recording values (Enter records), and each check's history. Technologists' results are kept for the annual survey.
/// </summary>
public partial class QualityControlViewModel : PageViewModel
{
    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;

    protected override ToastManager? Toasts => Toast;

    public QualityControlViewModel() : this(null, null)
    {
    }

    /// <summary>The page (no site), or one site's QC for the Site Workspace's QC tab (see <see cref="ForSite"/>).</summary>
    private QualityControlViewModel(int? hostedSiteId, int? unitId)
    {
        _hostedSiteId = hostedSiteId;
        _hostedUnitId = hostedSiteId is null ? null : unitId;
        _openUnitAfterLoad = unitId;
        History.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasNoHistory));
            OnHistoryChanged();
        };
        Units.CollectionChanged += (_, _) => OnPropertyChanged(nameof(SiteHasNoUnits));
        Checks.CollectionChanged += (_, _) => OnPropertyChanged(nameof(CanRecordDue));
        Dialog = new DialogManager();
        Dialog.Register<SaveSeriesView, SaveSeriesViewModel>();
        Toast = new ToastManager();
        SiteCards.CollectionChanged += (_, _) => OnPropertyChanged(nameof(BandPhoto));
        LoadSites();
    }

    public BulkObservableCollection<Sites> Sites { get; } = new();
    public BulkObservableCollection<QcUnitRow> Units { get; } = new();
    public BulkObservableCollection<QcCheckRow> Checks { get; } = new();
    public BulkObservableCollection<QcHistoryRow> History { get; } = new();

    public bool CanEdit => HomeViewModel.CanOpenPhysicistApplications;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoSite), nameof(SiteHasNoUnits))]
    private Sites? _selectedSite;
    partial void OnSelectedSiteChanged(Sites? value)
    {
        OnPropertyChanged(nameof(SwitcherSite));
        OnPropertyChanged(nameof(BandPhoto));
        OnPropertyChanged(nameof(BandAddress));
        OnPropertyChanged(nameof(BandFacility));
        OnPropertyChanged(nameof(BandShortcode));
        WeekIndex = QcDayGrid.Weeks(QcDayGrid.FourWeeks) - 1;   // another site opens on this week
        LoadUnits();
    }

    // What the three lists below were last loaded for. A load for another parent clears its list first, so a failed
    // load never leaves one parent's rows under another; a reload for the same parent keeps its rows if it fails.
    private int? _unitsSiteId;
    private int? _checksUnitId;
    private int? _historyCheckId;

    /// <summary>The checklist shown was read for the selected unit (false while its load has not worked yet).</summary>
    private bool _checksLoaded;

    /// <summary>
    /// The check selected when a units reload started. The units list clears its selection when its rows are replaced,
    /// which clears the checklist and its selection too, so the checklist reload falls back to this check: after
    /// Record the detail pane stays on the check just recorded.
    /// </summary>
    private int? _keepCheckId;

    /// <summary>No site is chosen (the empty state over the units list).</summary>
    public bool HasNoSite => SelectedSite is null;

    /// <summary>A site is chosen but has no units (the empty state over the units list).</summary>
    public bool SiteHasNoUnits => SelectedSite is not null && Units.Count == 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasUnit), nameof(CanAddStandard))]
    private QcUnitRow? _selectedUnit;
    partial void OnSelectedUnitChanged(QcUnitRow? value)
    {
        LoadChecks();
        RefreshUnitStatus();
    }

    public bool HasUnit => SelectedUnit is not null;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasCheck), nameof(HasNoHistory))]
    private QcCheckRow? _selectedCheck;
    partial void OnSelectedCheckChanged(QcCheckRow? value)
    {
        OnGridCheckChanged(value);
        LoadHistory();
    }

    public bool HasCheck => SelectedCheck is not null;

    /// <summary>A check is selected but has no recorded results (the empty state over the history list).</summary>
    public bool HasNoHistory => HasCheck && History.Count == 0;

    [ObservableProperty] private string _siteSummary = string.Empty;
    [ObservableProperty] private string _unitSummary = string.Empty;

    public bool HasNoChecks => HasUnit && Checks.Count == 0;
    // An empty checklist that merely failed to load must not offer the standard checks: adding them would duplicate the unit's own.
    public bool CanAddStandard => CanEdit && HasUnit && _checksLoaded && Checks.Count == 0 && QualityControl.StandardChecks(SelectedUnit?.Unit.Modality).Count > 0;

    /// <summary>A newly opened site is being read: the floor plan shows skeleton rows (S7) instead of an empty plan.</summary>
    [ObservableProperty] private bool _isReadingSite;

    [RelayCommand]
    public void LoadUnits()
    {
        var site = SelectedSite?.SiteID;
        if (site != _unitsSiteId)
        {
            _unitsSiteId = site;
            IsReadingSite = site is not null;   // skeleton rows until the new site's read is shown (QC-09)
            Units.Clear();
            SiteSummary = string.Empty;
            ClearGrid();
            SelectedUnit = null;
        }

        if (site is not { } siteId)
        {
            IsReadingSite = false;
            Loading.Forget("the units");
            return;
        }

        _ = Loading.Run("the units", () => ReadUnits(siteId, DateTime.Today), read =>
        {
            var loaded = ScopedToHostedUnit(read);   // read here: the hub may have moved to another unit since
            var keep = SelectedUnit?.Unit.id;   // read here, not captured: Retry runs this again later
            _keepCheckId = SelectedCheck?.Check.Id;
            _applyingSiteRead = true;
            try
            {
                TakeSiteRead(loaded);   // first: a selection the row reset triggers must not see the previous read
                Units.ReplaceAll(loaded.Units.Select(x => new QcUnitRow(x.Unit, x.Due, x.Missed, x.Failed)));
                ApplySiteTotals();
                ApplyGridData(loaded);
                SelectedUnit = Units.FirstOrDefault(u => u.Unit.id == keep) ?? Units.FirstOrDefault(u => u.NeedsAttention) ?? Units.FirstOrDefault();
                OpenPendingUnit();
            }
            finally
            {
                _keepCheckId = null;
                _applyingSiteRead = false;
                IsReadingSite = false;
            }
        });
    }

    /// <summary>
    /// True while the units load applies the site read it just made: a checklist loaded meanwhile (the unit re-selected after a
    /// reload or Record) takes its items from that read; a unit the user selects later is read fresh.
    /// </summary>
    private bool _applyingSiteRead;

    /// <summary>
    /// The site's units with their checks' standing and how many are due, missed and out of limit (Q18's rule,
    /// <see cref="QcStanding.IsOutOfLimit"/>, as the grid shows it), plus every
    /// record of the site in the day grid's widest range (plain data: no view model state). The units, then three queries
    /// for the whole site (<see cref="QualityControl.StandingFor"/>), whatever the number of units (WP-23, A04-11).
    /// </summary>
    internal static QcSiteData ReadUnits(int siteId, DateTime today)
    {
        var day = today.Date;
        var units = EquipmentManager.GetUnitsOfSite(siteId).Where(u => u.id is not null)
            .OrderBy(u => u.Modality).ThenBy(u => u.Room).ToList();
        var ids = units.Select(u => u.id!.Value).ToList();
        var from = QcDayGrid.FirstDay(day, QcDayGrid.FourWeeks);
        var to = from.AddDays(QcDayGrid.FourWeeks);
        var standing = QualityControl.StandingFor(ids, day, from);

        // Out of limit (Q18): the unit's active checks done in their current period whose latest record of it failed.
        var byCheck = standing.Records.ToLookup(r => r.CheckId);
        var rows = units.Select(unit => UnitData(unit, standing.Items[unit.id!.Value], byCheck, day)).ToList();

        // The grid's records: the site's units' records in its four weeks.
        var site = ids.ToHashSet();
        var records = standing.Records.Where(r => site.Contains(r.UnitId) && r.Performed.Date >= from && r.Performed.Date < to).ToList();
        return new QcSiteData(day, rows, records) { Closed = QcUnitStatus.ClosedFor(ids, from), Holds = QcUnitStatus.HoldsFor(ids) };
    }

    private void LoadChecks()
    {
        var unit = SelectedUnit;
        if (unit?.Unit.id != _checksUnitId)
        {
            _checksUnitId = unit?.Unit.id;
            _checksLoaded = false;
            if (DueSheet.Editor?.Unit.Unit.id != unit?.Unit.id) DueSheet.Close(saved: false);   // its rows were another unit's
            Checks.Clear();
            UnitSummary = string.Empty;
            OnPropertyChanged(nameof(HasNoChecks));
            OnPropertyChanged(nameof(CanAddStandard));
            OnPropertyChanged(nameof(CanFillFromWaterScan));
            SelectedCheck = null;
        }

        if (unit?.Unit.id is not { } unitId)
        {
            Loading.Forget("the checklist");
            return;
        }

        _ = Loading.Run("the checklist", () => SiteReadItems(unitId) ?? QualityControl.DueFor(unitId, DateTime.Today), items =>
        {
            // Read here, not captured: Retry runs this again later. A check picked in the day grid comes first.
            var keep = _pendingCheckId ?? SelectedCheck?.Check.Id ?? _keepCheckId;
            _pendingCheckId = null;
            Checks.ReplaceAll(items.Select(item => new QcCheckRow(this, item) { IsOutOfLimit = IsOutOfLimitNow(item) }));
            ApplyWaterScanValues();
            OnPropertyChanged(nameof(CanFillFromWaterScan));
            _checksLoaded = true;
            UnitSummary = $"{Checks.Count.Plural("check")} · {SelectedUnit?.StatusText}";
            OnPropertyChanged(nameof(HasNoChecks));
            OnPropertyChanged(nameof(CanAddStandard));
            SelectedCheck = Checks.FirstOrDefault(c => c.Check.Id == keep) ?? Checks.FirstOrDefault();
        });
    }

    /// <summary>
    /// The unit's checklist from the site read being applied (A18-14: it was read a moment ago, so no second read); null at
    /// any other time, and the checklist is read on its own. The checks are copies, as a read of their own would give: the
    /// check editor changes the selected row's check, and the grid's rows keep theirs.
    /// </summary>
    private List<QcDueItem>? SiteReadItems(int unitId) =>
        _applyingSiteRead && _unitItems.TryGetValue(unitId, out var items)
            ? items.Select(i => i with { Check = i.Check.Copy() }).ToList()
            : null;

    private void LoadHistory()
    {
        var check = SelectedCheck?.Check.Id;
        if (check != _historyCheckId)
        {
            _historyCheckId = check;
            History.Clear();
        }

        if (check is not { } id)
        {
            Loading.Forget("the QC history");
            return;
        }

        var unitId = SelectedUnit?.Unit.id;
        _ = Loading.Run("the QC history", () =>
        {
            var images = unitId is { } u
                ? ImageSeriesManager.ForQcCheck(u, id).ToLookup(s => s.QcRecordId!.Value)
                : Enumerable.Empty<ImageSeries>().ToLookup(s => 0);
            var all = QualityControl.History(id);
            var records = all.AsEnumerable().Reverse().Take(60).ToList();
            // The follow-ups logged from these records (QC-05).
            var followUps = Olympus_2.Models.Testing.TestIssues.ForQcRecords(records.Where(r => r.Status == QualityControl.Fail).Select(r => r.Id));
            // QC.09: the limit changes, from the audit trail; QC.19: the service calls the follow-ups are linked to.
            var audit = Olympus_2.Models.Audit.AuditTrail.For("QcCheck", id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var calls = QcServiceCalls.CallsOfIssues(followUps.Values);
            return (Records: records, Images: images, FollowUps: followUps, All: all, Audit: audit, Calls: calls);
        }, loaded =>
        {
            var repeats = QcRepeats.Classify(loaded.All);
            History.ReplaceAll(loaded.Records.Select(r => new QcHistoryRow(r, loaded.Images[r.Id].ToList(), this)
            {
                IsHighlighted = SelectedDay is { } day && r.Performed.Date == day.Date,
                FollowUpId = loaded.FollowUps.TryGetValue(r.Id, out var issue) ? issue : null,
                ServiceCallId = loaded.FollowUps.TryGetValue(r.Id, out var i2) && loaded.Calls.TryGetValue(i2, out var call) ? call : null,
                RepeatKind = repeats.GetValueOrDefault(r.Id)
            }));
            ApplyInsights(loaded.All, loaded.Audit);
        });
    }

    /// <summary>Adds the starting checklist for the unit's modality (limits from the ACR QC manuals where set).</summary>
    [RelayCommand]
    private void AddStandardChecks()
    {
        if (!CanAddStandard || SelectedUnit?.Unit is not { id: { } unitId } unit) return;
        var added = Try("QC", () =>
        {
            var checks = QualityControl.StandardChecks(unit.Modality);
            foreach (var check in checks)
            {
                check.UnitId = unitId;
                check.CreatedDate = DateTime.Today;
            }

            QualityControl.AddChecks(checks);   // one transaction: all of them or none
        }, "Standard checks added. Adjust limits to your QC manual where needed.", "Could not add the checks.");
        if (added) LoadUnits();
    }

    [RelayCommand]
    private void AddCheck()
    {
        if (!CanEdit || SelectedUnit?.Unit.id is not { } unitId) return;
        OpenEditor(new QcCheck { UnitId = unitId });
    }

    [RelayCommand]
    private void EditCheck()
    {
        if (CanEdit && SelectedCheck is { } row) OpenEditor(row.Check);
    }

    /// <summary>The check editor's side sheet (QC-06): Add check and Edit check (F2) open beside the page instead of a dialog.</summary>
    public SideSheetState<QcCheckEditorViewModel> CheckSheet { get; } = new();

    /// <summary>A side sheet is open (the page's Escape leaves it to the sheet).</summary>
    public bool IsSheetOpen => CheckSheet.IsOpen || DueSheet.IsOpen;

    private void OpenEditor(QcCheck check)
    {
        DueSheet.Close(saved: false);   // one sheet at a time
        CheckSheet.Close(saved: false);
        var editor = new QcCheckEditorViewModel(check) { Sheet = CheckSheet };
        editor.Photos.Dialog = Dialog;   // Q20: Mark up on a check's photos opens over the page
        CheckSheet.Open(editor, (_, saved) =>
        {
            if (saved) LoadUnits();
        });
    }

    /// <summary>
    /// Retire (the check sheet's ⋯ menu): takes the check being edited, or else the selected one, off the checklist after
    /// asking. Its records are kept.
    /// </summary>
    [RelayCommand]
    private void RetireCheck()
    {
        var check = CheckSheet.Editor is { Existing: { } edited } ? edited : SelectedCheck?.Check;
        if (!CanEdit || check is not { Id: { } id }) return;
        Dialog.CreateDialog($"Take \"{check.Name}\" off the checklist?", "Its records are kept and still shown in its history.")
            .WithPrimaryButton("Retire", () =>
                {
                    Dialog.Close(true);
                    if (!Try("QC", () => QualityControl.Retire(id), failure: "Could not retire the check.")) return;
                    if (CheckSheet.Editor?.Existing?.Id == id) CheckSheet.Close(saved: false);
                    LoadUnits();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }
}
