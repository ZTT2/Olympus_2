using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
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
    public bool NeedsAttention => Missed > 0 || Failed > 0;
}

/// <summary>One check on the selected unit's checklist, with a box to record today's value.</summary>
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
    public string StateText => Item.State switch
    {
        QcDueState.Done => Check.Frequency == QcCheck.Daily ? "Done today" : "Done this week",
        QcDueState.Missed => Check.Frequency == QcCheck.Daily ? "Missed yesterday" : "Missed last week",
        _ => Check.Frequency == QcCheck.Daily ? "Due today" : "Due this week"
    };
    public bool IsDone => Item.State == QcDueState.Done;
    public bool IsMissed => Item.State == QcDueState.Missed;
    public bool IsDue => Item.State == QcDueState.Due;
    public string LastText => Item.LastPerformed is { } d ? $"Last {d:yyyy-MM-dd}" : "Never recorded";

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

    public QualityControlViewModel()
    {
        History.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNoHistory));
        Units.CollectionChanged += (_, _) => OnPropertyChanged(nameof(SiteHasNoUnits));
        Dialog = new DialogManager();
        Dialog.Register<QcCheckEditorView, QcCheckEditorViewModel>();
        Dialog.Register<SaveSeriesView, SaveSeriesViewModel>();
        Toast = new ToastManager();
        try
        {
            foreach (var site in new EquipmentManager().GetSites().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)) Sites.Add(site);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not load sites: {e.Message}");
        }

        SelectedSite = Sites.FirstOrDefault();
    }

    public ObservableCollection<Sites> Sites { get; } = new();
    public ObservableCollection<QcUnitRow> Units { get; } = new();
    public ObservableCollection<QcCheckRow> Checks { get; } = new();
    public ObservableCollection<QcHistoryRow> History { get; } = new();

    public bool CanEdit => HomeViewModel.CanOpenPhysicistApplications;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoSite), nameof(SiteHasNoUnits))]
    private Sites? _selectedSite;
    partial void OnSelectedSiteChanged(Sites? value) => LoadUnits();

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
    partial void OnSelectedCheckChanged(QcCheckRow? value) => LoadHistory();

    public bool HasCheck => SelectedCheck is not null;

    /// <summary>A check is selected but has no recorded results (the empty state over the history list).</summary>
    public bool HasNoHistory => HasCheck && History.Count == 0;

    [ObservableProperty] private string _siteSummary = string.Empty;
    [ObservableProperty] private string _unitSummary = string.Empty;

    public bool HasNoChecks => HasUnit && Checks.Count == 0;
    public bool CanAddStandard => CanEdit && HasUnit && Checks.Count == 0 && QualityControl.StandardChecks(SelectedUnit?.Unit.Modality).Count > 0;

    [RelayCommand]
    public void LoadUnits()
    {
        var keep = SelectedUnit?.Unit.id;
        Units.Clear();
        if (SelectedSite?.SiteID is not { } siteId)
        {
            SiteSummary = string.Empty;
            SelectedUnit = null;
            return;
        }

        var today = DateTime.Today;
        int due = 0, missed = 0, failed = 0;
        try
        {
            foreach (var unit in new EquipmentManager().GetUnits().Where(u => u.SiteID == siteId && u.id is not null)
                         .OrderBy(u => u.Modality).ThenBy(u => u.Room))
            {
                var items = QualityControl.DueFor(unit.id!.Value, today);
                var f = QualityControl.OutOfLimit(unit.id!.Value, QualityControl.StartOfWeek(today)).Count;
                var row = new QcUnitRow(unit, items.Count(i => i.State == QcDueState.Due), items.Count(i => i.State == QcDueState.Missed), f);
                due += row.Due;
                missed += row.Missed;
                failed += row.Failed;
                Units.Add(row);
            }
        }
        catch (Exception e)
        {
            Notify($"Could not load QC: {e.Message}", false);
        }

        SiteSummary = $"{due} due today · {missed} missed · {failed} out of limit this week";
        SelectedUnit = Units.FirstOrDefault(u => u.Unit.id == keep) ?? Units.FirstOrDefault(u => u.NeedsAttention) ?? Units.FirstOrDefault();
    }

    private void LoadChecks()
    {
        var keep = SelectedCheck?.Check.Id;
        Checks.Clear();
        if (SelectedUnit?.Unit.id is { } unitId)
        {
            try
            {
                foreach (var item in QualityControl.DueFor(unitId, DateTime.Today)) Checks.Add(new QcCheckRow(this, item));
            }
            catch (SqliteException e)
            {
                Notify($"Could not load the checklist: {e.Message}", false);
            }
        }

        UnitSummary = SelectedUnit is null ? string.Empty : $"{Checks.Count} check{(Checks.Count == 1 ? "" : "s")} · {SelectedUnit.StatusText}";
        OnPropertyChanged(nameof(HasNoChecks));
        OnPropertyChanged(nameof(CanAddStandard));
        SelectedCheck = Checks.FirstOrDefault(c => c.Check.Id == keep) ?? Checks.FirstOrDefault();
    }

    private void LoadHistory()
    {
        History.Clear();
        if (SelectedCheck?.Check.Id is not { } id) return;
        try
        {
            var images = SelectedUnit?.Unit.id is { } unitId
                ? ImageSeriesManager.ForUnit(unitId).Where(s => s.QcRecordId is not null).ToLookup(s => s.QcRecordId!.Value)
                : Enumerable.Empty<ImageSeries>().ToLookup(s => 0);
            foreach (var r in QualityControl.History(id).AsEnumerable().Reverse().Take(60))
                History.Add(new QcHistoryRow(r, images[r.Id].ToList(), this));
        }
        catch (SqliteException e)
        {
            Console.WriteLine($"[Olympus] Could not load QC history: {e.Message}");
        }
    }

    /// <summary>Records a check for today with the value typed in its row.</summary>
    internal void RecordCheck(QcCheckRow row)
    {
        if (!CanEdit || row.Check.Id is not { } id) return;
        double? value = null;
        if (!string.IsNullOrWhiteSpace(row.Value))
        {
            if (!Olympus_2.Models.Dosimetry.DoseWorksheet.TryNumber(row.Value.Trim(), out var v))
            {
                Notify($"'{row.Value}' is not a number.", false);
                return;
            }

            value = v;
        }
        else if (row.Check.HasLimits)
        {
            Notify($"Enter the value for {row.Name} ({row.LimitText}).", false);
            return;
        }

        try
        {
            var record = QualityControl.Record(id, DateTime.Today, value, GlobalConfig.currentUser?.DisplayName);
            Notify(record.Status == QualityControl.Fail
                ? $"{row.Name}: {value} is outside {row.LimitText}. Recorded as out of limit."
                : $"{row.Name} recorded", record.Status != QualityControl.Fail);
            LoadUnits();
        }
        catch (Exception e) when (e is SqliteException or UnauthorizedAccessException or InvalidOperationException)
        {
            Notify($"Could not record the check: {e.Message}", false);
        }
    }

    /// <summary>Adds the starting checklist for the unit's modality (limits from the ACR QC manuals where set).</summary>
    [RelayCommand]
    private void AddStandardChecks()
    {
        if (!CanAddStandard || SelectedUnit?.Unit is not { id: { } unitId } unit) return;
        try
        {
            foreach (var check in QualityControl.StandardChecks(unit.Modality))
            {
                check.UnitId = unitId;
                check.CreatedDate = DateTime.Today;
                QualityControl.AddCheck(check);
            }

            Notify("Standard checks added. Adjust limits to your QC manual where needed.");
            LoadUnits();
        }
        catch (Exception e) when (e is SqliteException or UnauthorizedAccessException or ArgumentException)
        {
            Notify($"Could not add the checks: {e.Message}", false);
        }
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
                    try
                    {
                        QualityControl.Retire(id);
                        LoadUnits();
                    }
                    catch (Exception e)
                    {
                        Notify(e.Message, false);
                    }
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private void Notify(string message, bool success = true)
    {
        var toast = Toast.CreateToast("QC").WithContent(message).DismissOnClick();
        if (success) toast.ShowSuccess();
        else toast.Show();
    }
}

/// <summary>Adds or edits a QC check: its name, how often, and the acceptable range.</summary>
public partial class QcCheckEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly QcCheck _check;

    public QcCheckEditorViewModel(DialogManager dialog, QcCheck check)
    {
        _dialog = dialog;
        _check = check;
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

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (!Limit(LowText, out var low) || !Limit(HighText, out var high))
        {
            ValidationMessage = "Limits must be numbers (or left empty).";
            return;
        }

        _check.Name = Name?.Trim() ?? string.Empty;
        _check.Frequency = Frequency;
        _check.LowLimit = low;
        _check.HighLimit = high;
        _check.Units = Units;
        if (QualityControl.Problem(_check) is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        try
        {
            if (_check.Id is null) QualityControl.AddCheck(_check);
            else QualityControl.UpdateCheck(_check);
        }
        catch (Exception e) when (e is SqliteException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            ValidationMessage = $"Could not save the check: {e.Message}";
            return;
        }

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
