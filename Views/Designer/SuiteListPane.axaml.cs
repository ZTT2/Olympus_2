using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The suite list: one row per test suite, with Import and New Suite. Selecting a row shows the suite in the preview; double-click
/// or Enter on a row opens it (the page's Open Suite). Supplies the open-file dialog to its view model.
/// </summary>
public partial class SuiteListPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public SuiteListPane()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is SuiteListViewModel vm) vm.PickOpenPath = PickAsync;
        };
        // Enter on a row opens it; seen even when the list box marked the key handled.
        SuiteRows.AddHandler(KeyDownEvent, OnRowsKeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>Opens the selected suite (double-click or Enter on a row) with the page's Open Suite command.</summary>
    internal bool OpenSelected()
    {
        if (DataContext is not SuiteListViewModel { SelectedSuiteRow: not null, OpenCommand: { } open } || !open.CanExecute(null)) return false;
        open.Execute(null);
        return true;
    }

    private void OnRowsDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Only a double-click on a row opens; one on the empty area under the rows does nothing.
        if ((e.Source as Avalonia.Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is null) return;
        if (OpenSelected()) e.Handled = true;
    }

    private void OnRowsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None) return;
        if (OpenSelected()) e.Handled = true;
    }

    /// <summary>Closes the New Suite flyout after Create Suite ran.</summary>
    private void OnCreateSuiteClick(object? sender, RoutedEventArgs e) => NewSuiteButton.Flyout?.Hide();

    private async Task<string?> PickAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import a test suite", AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("Test suite files") { Patterns = new[] { "*.json" } } }
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }
}
