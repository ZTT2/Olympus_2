using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One unit the checklist could be copied to (QC.05): ticked by default when it is of the same make and model and lacks checks.</summary>
public sealed partial class QcCopyTargetRow(QcCopyTarget target) : ObservableObject
{
    public QcCopyTarget Target { get; } = target;
    public string Label => Target.Label;
    public string Text => Target.Text;

    /// <summary>Only a unit of the same make and model with checks to add can be chosen.</summary>
    public bool CanChoose => Target.SameFamily && Target.ToAdd.Count > 0;

    [ObservableProperty] private bool _isChosen = target.SameFamily && target.ToAdd.Count > 0;
}

// QC.05: Copy checklist… copies the selected unit's checks and limits to the other units of its model family in one step, with a
// preview of what each unit gets (checks it already has by name are left as they are).
public partial class QualityControlViewModel
{
    public BulkObservableCollection<QcCopyTargetRow> CopyTargets { get; } = new();

    public bool HasNoCopyTargets => CopyTargets.Count == 0;

    public string CopyTitle => SelectedUnit is { } u ? $"Copy checklist from {QcFleet.Label(u.Unit, null)}" : "Copy checklist";

    public string CopyButtonText => CopyTargets.Count(t => t.IsChosen) is var n && n > 0 ? $"Copy to {n.Plural("unit")}" : "Copy";

    /// <summary>Reads the preview when the flyout opens.</summary>
    [RelayCommand]
    private async Task LoadCopyPlan()
    {
        foreach (var row in CopyTargets) row.PropertyChanged -= OnCopyTargetChanged;
        CopyTargets.Clear();
        if (!CanEdit || SelectedUnit?.Unit.id is not { } unitId) return;
        IReadOnlyList<QcCopyTarget> plan = [];
        if (await AttemptAsync(async () => plan = await Loader.Heavy(() => QcFleet.CopyPlanFor(unitId, DateTime.Today))) is not null) return;
        var rows = plan.Select(t => new QcCopyTargetRow(t)).ToList();
        foreach (var row in rows) row.PropertyChanged += OnCopyTargetChanged;
        CopyTargets.ReplaceAll(rows);
        OnPropertyChanged(nameof(HasNoCopyTargets));
        OnPropertyChanged(nameof(CopyTitle));
        OnPropertyChanged(nameof(CopyButtonText));
        CopyChecklistCommand.NotifyCanExecuteChanged();
    }

    private void OnCopyTargetChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(CopyButtonText));
        CopyChecklistCommand.NotifyCanExecuteChanged();
    }

    private bool CanCopyChecklist() => CanEdit && CopyTargets.Any(t => t.IsChosen);

    /// <summary>Adds the previewed checks to the ticked units in one transaction.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyChecklist))]
    private async Task CopyChecklist()
    {
        var chosen = CopyTargets.Where(t => t.IsChosen && t.CanChoose).Select(t => t.Target).ToList();
        if (chosen.Count == 0) return;
        var added = 0;
        if (await TryAsync("QC", () => Loader.Heavy(() => added = QcFleet.Copy(chosen)), failure: "Could not copy the checklist."))
        {
            NotifyUser("QC", $"{added.Plural("check")} copied to {chosen.Count.Plural("unit")}.");
            await LoadCopyPlan();
            LoadUnits();
        }
    }
}
