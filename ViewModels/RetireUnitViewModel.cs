using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One entry of Retire Unit's Replaced by list: no replacement, a unit of the same site, or "Add replacement unit now…".</summary>
public sealed record ReplacementChoice(int? UnitId, string Label, bool AddsNew = false)
{
    public override string ToString() => Label;
}

/// <summary>
/// Retire Unit: the retired date, the reason and, optionally, the unit that replaced it (a unit of the same site, or one added
/// right after with "Add replacement unit now…"). The unit keeps all its records; it is never due again and is hidden from the
/// unit lists unless Show retired units is ticked. Return to Service undoes it.
/// </summary>
public sealed partial class RetireUnitViewModel : ViewModelBase
{
    public const string NoReplacement = "No replacement";
    public const string AddReplacementLabel = "Add replacement unit now…";

    private readonly DialogManager _dialog;
    private readonly Units _unit;

    public RetireUnitViewModel(DialogManager dialog, Units unit, IEnumerable<Units> siteUnits)
    {
        _dialog = dialog;
        _unit = unit;
        var others = siteUnits.Where(u => u.id is not null && u.id != unit.id && u.SiteID == unit.SiteID && !u.IsRetired)
            .OrderBy(Units.LabelWithSerial, StringComparer.CurrentCultureIgnoreCase)
            .Select(u => new ReplacementChoice(u.id, Units.LabelWithSerial(u)));
        ReplacementOptions = new[] { new ReplacementChoice(null, NoReplacement) }
            .Concat(others)
            .Append(new ReplacementChoice(null, AddReplacementLabel, AddsNew: true))
            .ToList();
        _selectedReplacement = ReplacementOptions[0];
    }

    public string DialogTitle => "Retire Unit";

    public string Subtitle =>
        $"Retire the {Units.LabelWithSerial(_unit)}. Its tests, reports and other records are kept (read-only); it is never due again " +
        "and is hidden from the unit lists unless Show retired units is ticked. Return to Service undoes this.";

    [ObservableProperty] private DateTime? _retiredDate = DateTime.Today;
    [ObservableProperty] private string? _reason;

    public IReadOnlyList<ReplacementChoice> ReplacementOptions { get; }

    [ObservableProperty] private ReplacementChoice? _selectedReplacement;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    [ObservableProperty] private string? _retiredDateError;

    partial void OnRetiredDateChanged(DateTime? value) => RetiredDateError = null;

    /// <summary>"Add replacement unit now…" was chosen: after the unit is retired, the unit editor opens for its replacement.</summary>
    public bool AddReplacementNow { get; private set; }

    [RelayCommand]
    private void Retire()
    {
        ValidationMessage = RetiredDateError = null;
        if (RetiredDate is not { } date)
        {
            ValidationMessage = RetiredDateError = "Enter the date the unit was retired.";
            return;
        }

        var choice = SelectedReplacement;
        ValidationMessage = Attempt(() => EquipmentManager.RetireUnit(_unit.id!.Value, date.Date, Reason, choice?.UnitId),
            "Could not retire the unit.");
        if (ValidationMessage is not null) return;

        AddReplacementNow = choice?.AddsNew == true;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
