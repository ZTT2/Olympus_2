using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The suite version list of the selected test suite, with its actions. Supplies the save-file dialog to its view model.</summary>
public partial class VersionListPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public VersionListPane()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is SuiteListViewModel vm) vm.PickSavePath = PickAsync;
        };
    }

    private async Task<string?> PickAsync(string suggested)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return null;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export a suite version", SuggestedFileName = suggested, DefaultExtension = "json"
        });
        return file?.TryGetLocalPath();
    }
}
