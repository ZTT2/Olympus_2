using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Cbt;

namespace Olympus_2.ViewModels;

/// <summary>
/// One selection model for both views (CBT-07): a click selects a row (a section, a block or an addendum), Enter or a double click
/// opens it, and the keys act on it: F2 Edit, Delete, Alt+Shift+Up and Down Move, Ctrl+Shift+A Add Addendum. A selected or pointed-at
/// row shows its actions at its end. Ctrl+N opens the Add menu (the view shows it under the header's Add button).
/// </summary>
public sealed partial class CbtViewModel
{
    /// <summary>The selected row; in the Cards view a content row is also what the side panel shows.</summary>
    [ObservableProperty] private CbtItemViewModel? _selected;

    partial void OnSelectedChanged(CbtItemViewModel? oldValue, CbtItemViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is null) return;
        newValue.IsSelected = true;
        if (ContentRows.Contains(newValue)) InspectedRow = newValue;
    }

    /// <summary>A click on a row: selects it.</summary>
    [RelayCommand]
    private void Select(CbtItemViewModel? item)
    {
        if (item is not null) Selected = item;
    }

    /// <summary>Enter or a double click: opens the selected row (a section's page; plays, shows or opens content).</summary>
    [RelayCommand]
    private async Task OpenSelected(Control? anchor)
    {
        if (Selected is { } item) await OpenItemOf(item, anchor);
    }

    [RelayCommand]
    private void EditSelected() => EditItem(Selected);

    [RelayCommand]
    private void DeleteSelected() => DeleteItem(Selected);

    [RelayCommand]
    private void MoveSelectedUp() => MoveItem(Selected, -1);

    [RelayCommand]
    private void MoveSelectedDown() => MoveItem(Selected, +1);

    /// <summary>Ctrl+Shift+A: a text addendum under the selected block (the row's ⋯ offers the other kinds).</summary>
    [RelayCommand]
    private void AddAddendumToSelected() => AddAddendum(Selected, CbtKinds.Text);

    /// <summary>The header's Add button and Ctrl+N: the view shows the menu of kinds.</summary>
    public event EventHandler? AddMenuRequested;

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void ShowAddMenu() => AddMenuRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Add is offered in a library (not on the start page) to an account that can edit.</summary>
    public bool CanAdd => CanEdit && Library is not null;

    // A row's ⋯ menu: the line passes the row.
    [RelayCommand] private void MoveItemUp(CbtItemViewModel? item) => MoveItem(item, -1);
    [RelayCommand] private void MoveItemDown(CbtItemViewModel? item) => MoveItem(item, +1);
}
