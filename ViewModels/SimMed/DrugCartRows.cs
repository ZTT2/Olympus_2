using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;

namespace Olympus_2.ViewModels.SimMed;

/// <summary>One drug in a drawer of the drug cart; choosing it puts it in the dose row with its reference dose.</summary>
public sealed partial class DrugCartItem(SimDrug drug, Action<SimDrug> choose) : ObservableObject
{
    public SimDrug Drug { get; } = drug;
    public string Name => Drug.Name;
    public string Tip => $"{Drug.DrugClass}: {Drug.ReferenceBolus:0.###} {DoseUnits.Label(Drug.BolusUnit)}";

    [ObservableProperty] private bool _isSelected;

    [RelayCommand]
    private void Choose() => choose(Drug);
}

/// <summary>One drawer of the drug cart: its number, name and effect, and its drugs; one drawer is open at a time.</summary>
public sealed partial class DrugCartDrawer(DrugDrawerInfo info, IReadOnlyList<DrugCartItem> items, Action<DrugCartDrawer> open) : ObservableObject
{
    public DrugDrawerInfo Info { get; } = info;
    public string NumberText => Info.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public string Name => Info.Name;
    public string Effect => Info.Effect;
    public IReadOnlyList<DrugCartItem> Items { get; } = items;
    public string CountText => Items.Count == 1 ? "1 drug" : $"{Items.Count} drugs";

    [ObservableProperty] private bool _isOpen;

    /// <summary>Opens this drawer (and closes the others); a second press closes it.</summary>
    [RelayCommand]
    private void Toggle()
    {
        if (IsOpen) IsOpen = false;
        else open(this);
    }
}
