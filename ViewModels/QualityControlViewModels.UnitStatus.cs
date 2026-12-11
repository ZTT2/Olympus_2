using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// QC.08 closed days and QC.14 QC hold of the selected unit, from the site read (QcSiteData.Closed and Holds). Staff add and
// delete closed days, and set or clear a hold with a note; clients only see the hold (Daily QC, Client Dashboard).
public partial class QualityControlViewModel
{
    public IReadOnlyList<string> ClosedKinds => QcClosedRange.Kinds;

    public BulkObservableCollection<QcClosedRange> ClosedRanges { get; } = new();

    public bool HasNoClosedRanges => ClosedRanges.Count == 0;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(AddClosedDaysCommand))]
    private DateTime? _closedFrom = DateTime.Today;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(AddClosedDaysCommand))]
    private DateTime? _closedTo = DateTime.Today;

    [ObservableProperty] private string _closedKind = QcClosedRange.Holiday;
    [ObservableProperty] private string? _closedNote;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasHold), nameof(HoldText), nameof(CanSetHold), nameof(HoldNoteHint))]
    private QcHold? _unitHold;

    public bool HasHold => UnitHold is not null;
    public string HoldText => UnitHold?.Text ?? string.Empty;
    public bool CanSetHold => CanEdit && UnitHold is null;
    public string HoldNoteHint => UnitHold is null ? "Why the unit is on hold (required)" : "How the problem was fixed (required)";

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SetHoldCommand), nameof(ClearHoldCommand))]
    private string? _holdNote;

    /// <summary>Shows the selected unit's closed days and hold from the site read.</summary>
    private void RefreshUnitStatus()
    {
        var id = SelectedUnit?.Unit.id;
        ClosedRanges.ReplaceAll(id is { } u && _site is { } site ? site.Closed[u].OrderByDescending(r => r.From).ToList() : []);
        OnPropertyChanged(nameof(HasNoClosedRanges));
        UnitHold = id is { } h && _site?.Holds.TryGetValue(h, out var hold) == true ? hold : null;
        HoldNote = null;
    }

    private bool CanAddClosedDays() => CanEdit && ClosedFrom is not null && ClosedTo is not null;

    [RelayCommand(CanExecute = nameof(CanAddClosedDays))]
    private async Task AddClosedDays()
    {
        if (SelectedUnit?.Unit.id is not { } unitId || ClosedFrom is not { } from || ClosedTo is not { } to) return;
        var kind = ClosedKind;
        var note = ClosedNote;
        if (await TryAsync("QC", () => Loader.Heavy(() => QcUnitStatus.AddClosed(unitId, from.Date, to.Date, kind, note, GlobalConfig.currentUser?.DisplayName)),
                failure: "Could not add the closed days."))
        {
            ClosedNote = null;
            LoadUnits();
        }
    }

    [RelayCommand]
    private async Task DeleteClosedDays(QcClosedRange? range)
    {
        if (range is null || !CanEdit) return;
        if (await TryAsync("QC", () => Loader.Heavy(() => { QcUnitStatus.DeleteClosed(range.Id); return true; }), failure: "Could not delete the closed days."))
            LoadUnits();
    }

    private bool HasHoldNote() => CanEdit && !string.IsNullOrWhiteSpace(HoldNote);

    [RelayCommand(CanExecute = nameof(HasHoldNote))]
    private async Task SetHold()
    {
        if (SelectedUnit?.Unit.id is not { } unitId || HoldNote is not { } note) return;
        if (await TryAsync("QC hold", () => Loader.Heavy(() => QcUnitStatus.SetHold(unitId, note, GlobalConfig.currentUser?.DisplayName, DateTime.Today)),
                "The unit is on QC hold. Daily QC and the Client Dashboard show it.", "Could not set the QC hold."))
            LoadUnits();
    }

    [RelayCommand(CanExecute = nameof(HasHoldNote))]
    private async Task ClearHold()
    {
        if (SelectedUnit?.Unit.id is not { } unitId || HoldNote is not { } note) return;
        if (await TryAsync("QC hold", () => Loader.Heavy(() => { QcUnitStatus.ClearHold(unitId, note, GlobalConfig.currentUser?.DisplayName, DateTime.Today); return true; }),
                "QC hold cleared.", "Could not clear the QC hold."))
            LoadUnits();
    }
}
