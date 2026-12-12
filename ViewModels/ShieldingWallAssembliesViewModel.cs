using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Shielding;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One layer row of the Wall Assemblies dialog.</summary>
public partial class WallLayerRowViewModel : ObservableObject
{
    [ObservableProperty] private string? _material = ShieldingMaterials.Lead;
    [ObservableProperty] private string? _thickness;

    public WallLayer ToModel() => new(Material ?? "", Thickness?.Trim() ?? "");
}

/// <summary>One assembly of the Wall Assemblies dialog: its name and layers.</summary>
public partial class WallAssemblyRowViewModel : ObservableObject
{
    [ObservableProperty] private string? _name;

    public ObservableCollection<WallLayerRowViewModel> Layers { get; } = new();

    public WallAssembly ToModel() => new(Name?.Trim() ?? "", Layers.Select(l => l.ToModel()).ToList());

    public static WallAssemblyRowViewModel From(WallAssembly assembly)
    {
        var row = new WallAssemblyRowViewModel { Name = assembly.Name };
        foreach (var layer in assembly.Layers) row.Layers.Add(new WallLayerRowViewModel { Material = layer.Material, Thickness = layer.Thickness });
        return row;
    }

    [RelayCommand]
    private void AddLayer() => Layers.Add(new WallLayerRowViewModel { Material = Layers.LastOrDefault()?.Material ?? ShieldingMaterials.Lead });

    [RelayCommand]
    private void RemoveLayer(WallLayerRowViewModel? layer)
    {
        if (layer is not null) Layers.Remove(layer);
    }
}

/// <summary>
/// The Wall Assemblies dialog (SHD.03): the library of named wall builds kept on this computer. Add, rename, change layers, remove;
/// Save writes the whole library and hands it back to the design editor.
/// </summary>
public partial class ShieldingWallAssembliesViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<IReadOnlyList<WallAssembly>> _saved;
    private readonly Action<IReadOnlyList<WallAssembly>> _save;

    /// <param name="save">Stores the library (default <see cref="WallAssemblies.Save"/>); tests pass their own.</param>
    public ShieldingWallAssembliesViewModel(DialogManager dialog, IEnumerable<WallAssembly> assemblies, WallAssembly? fromBarrier,
        Action<IReadOnlyList<WallAssembly>> saved, Action<IReadOnlyList<WallAssembly>>? save = null)
    {
        _dialog = dialog;
        _saved = saved;
        _save = save ?? (list => WallAssemblies.Save(list));
        foreach (var a in assemblies) Assemblies.Add(WallAssemblyRowViewModel.From(a));
        FromBarrier = fromBarrier is { Layers.Count: > 0 } ? fromBarrier : null;
    }

    public ObservableCollection<WallAssemblyRowViewModel> Assemblies { get; } = new();

    public static IReadOnlyList<string> MaterialOptions => ShieldingMaterials.All;

    /// <summary>The selected barrier's material and thickness, offered as a new assembly; null when no barrier is selected.</summary>
    public WallAssembly? FromBarrier { get; }

    public bool CanAddFromBarrier => FromBarrier is not null;

    public bool IsEmpty => Assemblies.Count == 0;

    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void AddAssembly()
    {
        var row = new WallAssemblyRowViewModel { Name = NewName("New wall assembly") };
        row.Layers.Add(new WallLayerRowViewModel());
        Assemblies.Add(row);
        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    private void AddFromBarrier()
    {
        if (FromBarrier is not { } b) return;
        Assemblies.Add(WallAssemblyRowViewModel.From(b with { Name = NewName(b.Name) }));
        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    private void RemoveAssembly(WallAssemblyRowViewModel? row)
    {
        if (row is null) return;
        Assemblies.Remove(row);
        OnPropertyChanged(nameof(IsEmpty));
    }

    private string NewName(string stem) =>
        Assemblies.Any(a => string.Equals(a.Name?.Trim(), stem, StringComparison.OrdinalIgnoreCase))
            ? Olympus_2.Models.TextTools.NextNumbered(stem, Assemblies.Select(a => a.Name), 2)
            : stem;

    [RelayCommand]
    private void Confirm()
    {
        ValidationMessage = null;
        var list = Assemblies.Select(a => a.ToModel()).ToList();
        if (WallAssemblies.Problem(list) is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        var failure = Attempt(() => _save(list), "Could not save the wall assemblies.");
        if (failure is not null)
        {
            ValidationMessage = failure;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
        _saved(WallAssemblies.Parse(WallAssemblies.ToJson(list)));
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
