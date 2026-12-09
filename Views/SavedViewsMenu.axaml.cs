using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The Views menu (saved views) of the shell's header and of a page window's header.</summary>
public partial class SavedViewsMenu : UserControl
{
    public SavedViewsMenu()
    {
        InitializeComponent();
        // A view saved in another window (or the main window) shows as soon as the menu opens.
        if (ViewsButton.Flyout is Flyout flyout) flyout.Opening += OnMenuOpening;
    }

    private SavedViewsViewModel? ViewModel => DataContext as SavedViewsViewModel;

    private void OnMenuOpening(object? sender, EventArgs e) => ViewModel?.Refresh();

    /// <summary>A view was put back: the menu closes, so the page shows.</summary>
    private void OnViewChosen(object? sender, RoutedEventArgs e) => ViewsButton.Flyout?.Hide();

    /// <summary>Enter in the name box saves the view.</summary>
    private void OnNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || ViewModel is not { } vm) return;
        if (vm.SaveViewCommand.CanExecute(null)) vm.SaveViewCommand.Execute(null);
        e.Handled = true;
    }
}
