using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Shielding;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The wall assembly library on the Floorplan tab (SHD.03): pick an assembly for the selected barrier (its shielding layer becomes the
/// barrier's material and thickness) and manage the library in the Wall Assemblies dialog. A locked design changes nothing.
/// </summary>
public partial class ShieldingDesignEditorViewModel
{
    private IReadOnlyList<WallAssembly>? _wallAssemblies;

    /// <summary>The library, read once from this computer's settings.</summary>
    public IReadOnlyList<WallAssembly> WallAssemblyOptions
    {
        get
        {
            if (_wallAssemblies is not null) return _wallAssemblies;
            _wallAssemblies = new List<WallAssembly>();
            Attempt(() => _wallAssemblies = WallAssemblies.Load(), "Could not read the wall assemblies.");
            return _wallAssemblies;
        }
    }

    public bool HasWallAssemblies => WallAssemblyOptions.Count > 0;

    public string WallAssemblyPlaceholder => HasWallAssemblies ? "Choose an assembly" : "None saved yet (use the settings button)";

    /// <summary>The assembly picked in the barrier panel (applied with Apply).</summary>
    [ObservableProperty] private WallAssembly? _chosenWallAssembly;

    /// <summary>"Assembly: Std CT wall · 2 mm Lead + …" for the selected barrier, or null.</summary>
    public string? SelectedWallAssemblyText => SelectedWall?.Assembly is { Length: > 0 } a ? "Assembly: " + a : null;

    /// <summary>The Wall Assemblies dialog shown last (for tests).</summary>
    internal ShieldingWallAssembliesViewModel? WallAssembliesDialog { get; private set; }

    /// <summary>Tests replace the store so nothing is written to the settings table.</summary>
    internal System.Action<IReadOnlyList<WallAssembly>>? SaveWallAssembliesOverride { get; set; }

    [RelayCommand]
    private void ApplyWallAssembly()
    {
        if (IsReadOnly || SelectedWall is not { } wall || ChosenWallAssembly is not { } assembly) return;
        if (!WallAssemblies.Apply(wall, assembly))
        {
            ValidationMessage = $"{assembly.Name} has no layers.";
            return;
        }

        OnPropertyChanged(nameof(SelectedWallAssemblyText));
        InfoMessage = $"{assembly.Name} applied to {wall.Name ?? "the barrier"}: counted as {assembly.ShieldingLayer!.Thickness} {assembly.ShieldingLayer.Material}.";
    }

    [RelayCommand]
    private void ManageWallAssemblies()
    {
        var fromBarrier = SelectedWall is { } w ? WallAssemblies.FromWall(w.Name ?? "Barrier", w) : null;
        WallAssembliesDialog = new ShieldingWallAssembliesViewModel(_dialog, WallAssemblyOptions, fromBarrier, saved =>
        {
            _wallAssemblies = saved;
            ChosenWallAssembly = saved.FirstOrDefault(a => a.Name == ChosenWallAssembly?.Name);
            OnPropertyChanged(nameof(WallAssemblyOptions));
            OnPropertyChanged(nameof(HasWallAssemblies));
            OnPropertyChanged(nameof(WallAssemblyPlaceholder));
            InfoMessage = "Wall assemblies saved on this computer.";
        }, SaveWallAssembliesOverride);
        _dialog.CreateDialog(WallAssembliesDialog).Dismissible().Show();
    }
}
