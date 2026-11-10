using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The properties pane of the report designer: one generic form for the selected block's catalogue properties, its condition and the
/// Internal tick, or the page and style settings when nothing is selected. The view supplies the file picker for picture fields.
/// </summary>
public partial class BlockPropertiesPane : UserControl
{
    /// <summary>Creates the pane.</summary>
    public BlockPropertiesPane()
    {
        InitializeComponent();
        Attach();
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Attach();
    }

    private void Attach()
    {
        if (DataContext is BlockPropertiesViewModel vm) vm.PickImageFile = PickImageAsync;
    }

    /// <summary>Shows the file picker and returns the local path of the chosen picture file, or null when none was chosen.</summary>
    private async Task<string?> PickImageAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel) return null;
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose Picture",
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
            AllowMultiple = false
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
}
