using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The Test Suites page: a Suites tab and a Releases tab. Supplies the file pickers the suite list needs.</summary>
public partial class TestSuitesView : UserControl
{
    private static readonly FilePickerFileType SuiteFile = new("Test suite file") { Patterns = new[] { "*.json" } };

    public TestSuitesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not TestSuitesViewModel vm) return;
            vm.List.PickSavePath = PickSavePathAsync;
            vm.List.PickOpenPath = PickOpenPathAsync;
        };
    }

    private async Task<string?> PickSavePathAsync(string suggestedName)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return null;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export suite version",
            SuggestedFileName = suggestedName,
            DefaultExtension = "json",
            FileTypeChoices = new List<FilePickerFileType> { SuiteFile }
        });
        return file?.TryGetLocalPath();
    }

    private async Task<string?> PickOpenPathAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import suite version",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType> { SuiteFile }
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
}
