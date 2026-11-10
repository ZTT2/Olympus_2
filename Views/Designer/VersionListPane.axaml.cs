using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The version list of the selected test suite or report template, with its actions. Its data context is any
/// <see cref="VersionListViewModel"/>; it supplies the save-file dialog to it.
/// </summary>
public partial class VersionListPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public VersionListPane()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is VersionListViewModel vm) vm.PickSavePath = PickAsync;
        };
    }

    private async Task<string?> PickAsync(string suggested)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return null;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = (DataContext as VersionListViewModel)?.ExportDialogTitle ?? "Export a version", SuggestedFileName = suggested, DefaultExtension = "json"
        });
        return file?.TryGetLocalPath();
    }
}
