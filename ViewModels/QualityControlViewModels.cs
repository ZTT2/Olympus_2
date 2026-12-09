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
public sealed class QcUnitRow
{
    public QcUnitRow(Units unit, int due, int missed, int failed)
    {
        Unit = unit;
        Due = due;
        Missed = missed;
        Failed = failed;
    }

    public Units Unit { get; }
    public int Due { get; }
    public int Missed { get; }
    public int Failed { get; }
    public string Label => $"{ExportService.UnitLabel(Unit)} · {Unit.Modality}";
    public string Detail => string.Join(" · ", new[] { Unit.Room is { Length: > 0 } r ? $"Room {r}" : null, Unit.SerialNumber is { Length: > 0 } s ? $"S/N {s}" : null }.Where(x => x is not null));
    public string StatusText => (Due, Missed, Failed) switch
    {
        (0, 0, 0) => "Up to date",
        _ => string.Join(" · ", new[] { Due > 0 ? $"{Due} due" : null, Missed > 0 ? $"{Missed} missed" : null, Failed > 0 ? $"{Failed} out of limit" : null }.Where(x => x is not null))
    };
    /// <summary>The unit in one line, as over the QC page's detail: "GE Revolution · CT · Room 5 · S/N 123".</summary>
    public string Line => string.Join(" · ", new[] { Label, Detail }.Where(x => x.Length > 0));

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

    public QcDueItem Item { get; }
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

    /// <summary>The value to record (blank records the check as performed without a number).</summary>
    [ObservableProperty] private string? _value;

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
        _openUnitAfterLoad = unitId;
        History.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasNoHistory));
            OnHistoryChanged();
        };
        Units.CollectionChanged += (_, _) => OnPropertyChanged(nameof(SiteHasNoUnits));
        Dialog = new DialogManager();
        Dialog.Register<QcCheckEditorView, QcCheckEditorViewModel>();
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
    partial void OnSelectedUnitChanged(QcUnitRow? value) => LoadChecks();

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

    [RelayCommand]
    public void LoadUnits()
    {
        var site = SelectedSite?.SiteID;
        if (site != _unitsSiteId)
        {
            _unitsSiteId = site;
            Units.Clear();
            SiteSummary = string.Empty;
            ClearGrid();
            SelectedUnit = null;
        }

        if (site is not { } siteId)
        {
            Loading.Forget("the units");
            return;
        }

        _ = Loading.Run("the units", () => ReadUnits(siteId, DateTime.Today), loaded =>
        {
            var keep = SelectedUnit?.Unit.id;   // read here, not captured: Retry runs this again later
            _keepCheckId = SelectedCheck?.Check.Id;
            _applyingSiteRead = true;
            try
            {
                TakeSiteRead(loaded);   // first: a selection the row reset triggers must not see the previous read
                Units.ReplaceAll(loaded.Units.Select(x => new QcUnitRow(x.Unit, x.Due, x.Missed, x.Failed)));
                SiteSummary = $"{Units.Sum(u => u.Due)} due today · {Units.Sum(u => u.Missed)} missed · {Units.Sum(u => u.Failed)} out of limit";
                ApplyGridData(loaded);
                SelectedUnit = Units.FirstOrDefault(u => u.Unit.id == keep) ?? Units.FirstOrDefault(u => u.NeedsAttention) ?? Units.FirstOrDefault();
                OpenPendingUnit();
            }
            finally
            {
                _keepCheckId = null;
                _applyingSiteRead = false;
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
        var rows = units.Select(unit =>
        {
            var id = unit.id!.Value;
            var items = standing.Items[id];
            return new QcUnitData(unit, items, items.Count(i => i.State == QcDueState.Due), items.Count(i => i.State == QcDueState.Missed),
                items.Count(i => QcStanding.IsOutOfLimit(i, byCheck[i.Check.Id ?? 0], day)));
        }).ToList();

        // The grid's records: the site's units' records in its four weeks.
        var site = ids.ToHashSet();
        var records = standing.Records.Where(r => site.Contains(r.UnitId) && r.Performed.Date >= from && r.Performed.Date < to).ToList();
        return new QcSiteData(day, rows, records);
    }

    private void LoadChecks()
    {
        var unit = SelectedUnit;
        if (unit?.Unit.id != _checksUnitId)
        {
            _checksUnitId = unit?.Unit.id;
            _checksLoaded = false;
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
            return (Records: QualityControl.History(id).AsEnumerable().Reverse().Take(60).ToList(), Images: images);
        }, loaded => History.ReplaceAll(loaded.Records.Select(r => new QcHistoryRow(r, loaded.Images[r.Id].ToList(), this)
        {
            IsHighlighted = SelectedDay is { } day && r.Performed.Date == day.Date
        })));
    }

    /// <summary>Records a check for today with the value typed in its row.</summary>
    internal void RecordCheck(QcCheckRow row)
    {
        if (!CanRecord || row.Check.Id is not { } id) return;
        double? value = null;
        if (!string.IsNullOrWhiteSpace(row.Value))
        {
            if (!Olympus_2.Models.Dosimetry.DoseWorksheet.TryNumber(row.Value.Trim(), out var v))
            {
                NotifyUser("QC", $"'{row.Value}' is not a number.", false);
                return;
            }

            value = v;
        }
        else if (row.Check.HasLimits)
        {
            NotifyUser("QC", $"Enter the value for {row.Name} ({row.LimitText}).", false);
            return;
        }

        QcRecord? record = null;
        if (!Try("QC", () => record = QualityControl.Record(id, DateTime.Today, value, GlobalConfig.currentUser?.DisplayName),
                failure: "Could not record the check.")) return;

        LinkWaterScan(id, record!.Id);
        var outOfLimit = record.Status == QualityControl.Fail;
        var review = record.IsAwaitingReview ? " It waits for your medical physicist's review." : string.Empty;
        NotifyUser("QC", outOfLimit
            ? $"{row.Name}: {value} is outside {row.LimitText}. Recorded as out of limit.{review}"
            : $"{row.Name} recorded.{review}", !outOfLimit);
        LoadUnits();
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

    private void OpenEditor(QcCheck check)
    {
        var editor = new QcCheckEditorViewModel(Dialog, check);
        Dialog.CreateDialog(editor).WithSuccessCallback(_ => LoadUnits()).Show();
    }

    [RelayCommand]
    private void RetireCheck()
    {
        if (!CanEdit || SelectedCheck?.Check is not { Id: { } id } check) return;
        Dialog.CreateDialog($"Take \"{check.Name}\" off the checklist?", "Its records are kept and still shown in its history.")
            .WithPrimaryButton("Retire", () =>
                {
                    Dialog.Close(true);
                    if (!Try("QC", () => QualityControl.Retire(id), failure: "Could not retire the check.")) return;
                    LoadUnits();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }
}

/// <summary>Adds or edits a QC check: its name, how often (with a daily check's working days), and the acceptable range.</summary>
public partial class QcCheckEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly QcCheck _check;

    public QcCheckEditorViewModel(DialogManager dialog, QcCheck check)
    {
        _dialog = dialog;
        _check = check.Copy();   // edited here, so a refused save leaves the check the page shows as it was (A18-15)
        _name = check.Name;
        _frequency = check.Frequency;
        _lowText = check.LowLimit?.ToString(CultureInfo.CurrentCulture);
        _highText = check.HighLimit?.ToString(CultureInfo.CurrentCulture);
        _units = check.Units;
    }

    public string DialogTitle => _check.Id is null ? "Add QC Check" : "Edit QC Check";
    public IReadOnlyList<string> Frequencies => QcCheck.Frequencies;

    [ObservableProperty] private string? _name;
    [ObservableProperty] private string _frequency;
    [ObservableProperty] private string? _lowText;
    [ObservableProperty] private string? _highText;
    [ObservableProperty] private string? _units;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _nameError;
    [ObservableProperty] private string? _lowLimitError;
    [ObservableProperty] private string? _highLimitError;

    partial void OnNameChanged(string? value) => NameError = null;
    partial void OnLowTextChanged(string? value) => LowLimitError = null;
    partial void OnHighTextChanged(string? value) => HighLimitError = null;

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = NameError = LowLimitError = HighLimitError = WorkingDaysError = null;
        var lowIsNumber = Limit(LowText, out var low);
        var highIsNumber = Limit(HighText, out var high);
        if (!lowIsNumber || !highIsNumber)
        {
            ValidationMessage = "Limits must be numbers (or left empty).";
            if (!lowIsNumber) LowLimitError = ValidationMessage;
            if (!highIsNumber) HighLimitError = ValidationMessage;
            return;
        }

        _check.Name = Name?.Trim() ?? string.Empty;
        _check.Frequency = Frequency;
        _check.LowLimit = low;
        _check.HighLimit = high;
        _check.Units = Units;
        _check.WorkingDays = SelectedWorkingDays;
        if (QualityControl.Problem(_check) is { } problem)
        {
            ValidationMessage = problem;
            // The field the problem is about, in QualityControl.Problem's order (name, frequency, limits).
            if (string.IsNullOrWhiteSpace(_check.Name)) NameError = problem;
            else if (QcCheck.Frequencies.Contains(_check.Frequency) && low > high) LowLimitError = problem;
            else if (problem == QualityControl.NoWorkingDays) WorkingDaysError = problem;
            return;
        }

        ValidationMessage = Attempt(() =>
        {
            if (_check.Id is null) QualityControl.AddCheck(_check);
            else QualityControl.UpdateCheck(_check);
        }, "Could not save the check.");
        if (ValidationMessage is not null) return;

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    private static bool Limit(string? text, out double? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!Olympus_2.Models.Dosimetry.DoseWorksheet.TryNumber(text.Trim(), out var v)) return false;
        value = v;
        return true;
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
