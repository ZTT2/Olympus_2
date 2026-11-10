using System.Threading.Tasks;
using Avalonia.Controls;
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
