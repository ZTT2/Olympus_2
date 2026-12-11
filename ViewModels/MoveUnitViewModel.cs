using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Move to Site… (EQM.11, the unit register's row menu): moves a unit, with all its tests, reports and history, to another site and
/// room. The write is <see cref="EquipmentManager.EditUnit(Units?)"/>, which takes the unit's clinical protocols along and takes it
/// off the old site's floor maps; the audit trail records the site and room change.
/// </summary>
public sealed partial class MoveUnitViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Units _unit;
    private readonly Func<Units, bool> _save;

    /// <param name="save">Writes the moved unit (<see cref="EquipmentManager.EditUnit(Units?)"/>; tests pass their own).</param>
    public MoveUnitViewModel(DialogManager dialog, Units unit, IEnumerable<Sites> sites, Func<Units, bool>? save = null)
    {
        _dialog = dialog;
        _unit = unit;
        _save = save ?? EquipmentManager.EditUnit;
        SiteOptions = sites.Where(s => s.SiteID is not null && s.SiteID != unit.SiteID)
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        _room = unit.Room;
    }

    public string DialogTitle => "Move to Site";

    public string Subtitle =>
        $"Move the {Units.LabelWithSerial(_unit)} to another site. Its tests, reports and history go with it; it is taken off the old site's floor maps.";

    public IReadOnlyList<Sites> SiteOptions { get; }

    [ObservableProperty] private Sites? _site;

    [ObservableProperty] private string? _room;

    [ObservableProperty] private string? _validationMessage;

    /// <summary>The moved unit after Move; null until then.</summary>
    public Units? Moved { get; private set; }

    [RelayCommand]
    private void MoveUnit()
    {
        ValidationMessage = null;
        if (Site?.SiteID is not { } siteId)
        {
            ValidationMessage = "Choose the site the unit moves to.";
            return;
        }

        var moved = _unit.Clone();
        moved.SiteID = siteId;
        moved.Room = string.IsNullOrWhiteSpace(Room) ? null : Room.Trim();
        var saved = false;
        ValidationMessage = Attempt(() => saved = _save(moved), "Could not move the unit.");
        if (ValidationMessage is not null) return;
        if (!saved)
        {
            ValidationMessage = "Could not move the unit: another unit has its serial number.";
            return;
        }

        Moved = moved;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
