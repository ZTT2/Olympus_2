using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class EquipmentManagerViewModel
{
    private const string ImportTitle = "Import Sites and Units";

    /// <summary>Import Sites and Units… for physicists and administrators; null hides it (clients).</summary>
    public IRelayCommand? ImportSitesAndUnitsOrNull => CanImportSitesAndUnits ? ImportSitesAndUnitsCommand : null;

    /// <summary>Physicists and administrators on the Equipment Manager (not the read-only Client Report Viewer).</summary>
    public bool CanImportSitesAndUnits => !IsReadOnly && ClientAccess.CanEdit(GlobalConfig.currentUser);

    /// <summary>
    /// Import Sites and Units…: picks a CSV file and opens the Columns and Preview steps (<see cref="ImportSitesAndUnitsViewModel"/>);
    /// the sites and units are reloaded after an import.
    /// </summary>
    [RelayCommand]
    private async Task ImportSitesAndUnits(Control? anchor)
    {
        if (!CanImportSitesAndUnits) return;
        var topLevel = (anchor is null ? null : TopLevel.GetTopLevel(anchor))
                       ?? (Avalonia.Application.Current?.ApplicationLifetime as
                           Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (topLevel is null) return;
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import sites and units (CSV)",
            AllowMultiple = false,
            FileTypeFilter = new[] { ExportService.CsvFile }
        });
        if (files.FirstOrDefault() is not { } file) return;

        CsvTable? table = null;
        var failed = await AttemptAsync(async () =>
        {
            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
            table = CsvReader.Read(await reader.ReadToEndAsync());
        }, "Could not read the file.");
        if (failed is not null)
        {
            NotifyUser(ImportTitle, failed, success: false);
            return;
        }
        if (table is null || table.Headers.Count == 0 || table.Rows.Count == 0)
        {
            NotifyUser(ImportTitle, "The file has no rows to import (the first row must name the columns).", success: false);
            return;
        }

        var import = ImportSitesAndUnitsViewModel.Create(Dialog, file.Name, table);
        Dialog.CreateDialog(import)
            .WithSuccessCallback(_ =>
            {
                if (import.Result is { } result) NotifyUser(ImportTitle, result.Text);
                LoadSource();
            })
            .Show();
    }
}
