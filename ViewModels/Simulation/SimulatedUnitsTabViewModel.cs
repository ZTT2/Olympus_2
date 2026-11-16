using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Phantoms;
using Olympus_2.Models.Simulation;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The Simulation page's Simulated Units tab (plan §3.6): the built-in and your own simulated units in two groups, a preview pane
/// with the key parameters and physics defaults and the Primary New Study; toolbar New Simulated Unit · Edit (Edit a Copy for a
/// built-in) · divider · Delete (your own). The Edit Simulated Unit dialog saves through <see cref="SimulatedUnitManager"/>. A
/// child view model (D52): dialogs through the page's <see cref="DialogManager"/>, New Study and toasts through delegates.
/// </summary>
public sealed partial class SimulatedUnitsTabViewModel : ViewModelBase
{
    /// <summary>The built-in a new simulated unit starts from (the generic 64-slice CT).</summary>
    public const string StarterUnitKey = "generic-ct-64";

    private readonly Action _newStudy;
    private readonly Action<string, string, bool>? _notify;
    private readonly DialogManager? _dialog;

    public SimulatedUnitsTabViewModel(Action newStudy, Action<string, string, bool>? notify = null, DialogManager? dialog = null)
    {
        _newStudy = newStudy;
        _notify = notify;
        _dialog = dialog;
        Reload();
    }

    /// <summary>Built-in first, then yours; each group's first row carries its heading.</summary>
    public BulkObservableCollection<SimulatedUnitRow> Units { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditCommand), nameof(DeleteCommand))]
    [NotifyPropertyChangedFor(nameof(HasSelectedUnit), nameof(EditLabel), nameof(EditTip))]
    private SimulatedUnitRow? _selectedUnit;

    public bool HasSelectedUnit => SelectedUnit is not null;

    public string EditLabel => SelectedUnit is { IsBuiltIn: false } ? "Edit" : "Edit a Copy";

    public string EditTip => SelectedUnit is { IsBuiltIn: false }
        ? "Change your selected simulated unit (Enter)"
        : "Save a copy of the built-in simulated unit with your own parameters (Enter)";

    public string UnitSummary => Units.Count == 1 ? "1 simulated unit" : string.Create(CultureInfo.CurrentCulture, $"{Units.Count} simulated units");

    /// <summary>A unit the dialog saved (tests).</summary>
    public event EventHandler<int>? UnitSaved;

    [RelayCommand]
    public void Reload() => _ = Loading.Run("simulated units", ReadUnits, ApplyUnits);

    private static List<SimulatedUnitRow> ReadUnits()
    {
        var registry = BuiltInDefinitions.Units;
        var builtIn = registry.KeysAtVersion.Select(k => k.Split('@')[0]).Distinct(StringComparer.Ordinal).Select(registry.Latest)
            .Select(u => (Definition: u, Json: SimulatedUnitJson.Write(u))).ToList();
        var mine = new List<(SimulatedUnitDefinition Definition, SimulatedUnit Saved)>();
        foreach (var saved in SimulatedUnitManager.All())
        {
            if (Readable(saved) is { } definition) mine.Add((definition, saved));
        }
        var rows = new List<SimulatedUnitRow>();
        rows.AddRange(builtIn.Select((u, i) => new SimulatedUnitRow(u.Definition, u.Json, SimulatedUnitPhysics.Default)
            { GroupHeading = i == 0 ? Heading(PhantomRow.BuiltInSource, builtIn.Count) : null }));
        rows.AddRange(mine.Select((u, i) => new SimulatedUnitRow(u.Definition, u.Saved.ParametersJson, SimulatedUnitPhysics.FromJson(u.Saved.PhysicsJson), u.Saved)
            { GroupHeading = i == 0 ? Heading(PhantomRow.MineSource, mine.Count) : null }));
        return rows;
    }

    private static string Heading(string group, int count) => string.Create(CultureInfo.CurrentCulture, $"{group} ({count})");

    private static SimulatedUnitDefinition? Readable(SimulatedUnit saved)
    {
        try
        {
            return SimulatedUnitJson.Read(saved.ParametersJson);
        }
        catch (InvalidDataException e)
        {
            return NotListed(saved.Name, e);
        }
        catch (JsonException e)
        {
            return NotListed(saved.Name, e);
        }
        catch (SchemaVersionException e)
        {
            return NotListed(saved.Name, e);
        }
    }

    private static SimulatedUnitDefinition? NotListed(string name, Exception e)
    {
        LogService.Warn($"The saved simulated unit '{name}' is not a whole simulated unit definition and is not listed", e);
        return null;
    }

    private void ApplyUnits(List<SimulatedUnitRow> rows)
    {
        var keep = SelectedUnit is { } s ? (s.Saved?.Id, s.Definition.KeyAtVersion) : ((int?)null, (string?)null);
        Units.ReplaceAll(rows);
        // The unit selected before, or the first one (as the Phantoms tab does), so the preview pane is never empty when units exist.
        SelectedUnit = rows.FirstOrDefault(r => r.Saved?.Id == keep.Item1 && (keep.Item1 is not null || r.Definition.KeyAtVersion == keep.Item2))
                       ?? rows.FirstOrDefault();
        OnPropertyChanged(nameof(UnitSummary));
    }

    /// <summary>Selects the saved simulated unit <paramref name="unitId"/>.</summary>
    public void Select(int unitId) => SelectedUnit = Units.FirstOrDefault(r => r.Saved?.Id == unitId) ?? SelectedUnit;

    /// <summary>New Simulated Unit: the dialog, starting from the selected unit (or the generic CT), saved as a new unit of yours.</summary>
    [RelayCommand]
    private void NewUnit()
    {
        var start = SelectedUnit ?? Units.FirstOrDefault(u => u.Definition.Key == StarterUnitKey) ?? Units.FirstOrDefault();
        if (start is null) return;
        Show(new EditSimulatedUnitViewModel(_dialog, start.Definition, start.Physics, saved: null, isNew: true));
    }

    /// <summary>Edit (yours) or Edit a Copy (a built-in): the Edit Simulated Unit dialog.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedUnit))]
    private void Edit()
    {
        if (SelectedUnit is not { } row) return;
        Show(new EditSimulatedUnitViewModel(_dialog, row.Definition, row.Physics, row.Saved, isNew: false));
    }

    private void Show(EditSimulatedUnitViewModel form)
    {
        if (_dialog is null) return;
        _dialog.CreateDialog(form)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                if (form.SavedUnitId is not { } id) return;
                Reload();
                Select(id);
                UnitSaved?.Invoke(this, id);
            })
            .Show();
    }

    private bool CanDelete() => SelectedUnit is { IsBuiltIn: false };

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Delete()
    {
        if (SelectedUnit is not { Saved: { } saved }) return;
        if (_dialog is null)
        {
            DeleteNow(saved);
            return;
        }
        _dialog.CreateDialog($"Delete the simulated unit \"{saved.Name}\"?",
                "Studies that used it keep their own copy of it, so they still open and can be acquired again. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
            {
                DeleteNow(saved);
                _dialog.Close(true);
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => _dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private void DeleteNow(SimulatedUnit saved)
    {
        if (Try("Simulated Units", () => SimulatedUnitManager.Delete(saved.Id), "Simulated unit deleted", "Could not delete the simulated unit.")) Reload();
    }

    /// <summary>The preview pane's Primary: New Study.</summary>
    [RelayCommand]
    private void NewStudy() => _newStudy();

    protected override void NotifyUser(string title, string message, bool success = true)
    {
        if (_notify is not null) _notify(title, message, success);
        else base.NotifyUser(title, message, success);
    }
}
