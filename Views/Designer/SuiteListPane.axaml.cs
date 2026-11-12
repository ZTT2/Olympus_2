using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The suite list: one row per test suite, with Import. Supplies the open-file dialog to its view model.</summary>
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
    }

    /// <summary>Selects the row's suite when its Open button is pressed, so the page opens that suite (it opens the selected one).</summary>
    private void OnOpenRowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: SuiteListRow row } && DataContext is SuiteListViewModel vm) vm.SelectedSuiteRow = row;
    }

    /// <summary>Closes the New Suite flyout after Create Suite ran.</summary>
    private void OnCreateSuiteClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => NewSuiteButton.Flyout?.Hide();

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
