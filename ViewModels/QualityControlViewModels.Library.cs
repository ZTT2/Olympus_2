using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

// The open unit's ⋯ menu: Checklist library… (QC.06, the practice's named QC checklists with versions) and Import QC history…
// (QC.10, a client's old QC log from a CSV file).
public partial class QualityControlViewModel
{
    private bool _libraryRegistered;
    private bool _importRegistered;

    /// <summary>Opens the checklist library for the open unit; the units are read again when something was saved or applied.</summary>
    [RelayCommand]
    private void OpenChecklistLibrary()
    {
        if (!CanEdit) return;
        if (!_libraryRegistered)
        {
            Dialog.Register<QcChecklistLibraryView, QcChecklistLibraryViewModel>();
            _libraryRegistered = true;
        }

        var library = new QcChecklistLibraryViewModel(Dialog, SelectedUnit?.Unit, Checks.Select(c => c.Check).ToList());
        Dialog.CreateDialog(library)
            .WithSuccessCallback(_ => LoadUnits())
            .Show();
    }

    private const string ImportTitle = "Import QC History";

    /// <summary>Picks a CSV file of the open unit's old QC log and opens the Columns and Preview steps (<see cref="ImportQcHistoryViewModel"/>).</summary>
    [RelayCommand]
    private async Task ImportQcHistory(Control? anchor)
    {
        if (!CanEdit || SelectedUnit?.Unit is not { id: { } unitId } unit) return;
        var topLevel = (anchor is null ? null : TopLevel.GetTopLevel(anchor))
                       ?? (Avalonia.Application.Current?.ApplicationLifetime as
                           Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (topLevel is null) return;
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import QC history (CSV)", AllowMultiple = false, FileTypeFilter = new[] { ExportService.CsvFile }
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

        ShowImportQcHistory(ImportQcHistoryViewModel.Create(Dialog, file.Name, table, unitId, QcFleet.Label(unit, null)));
    }

    /// <summary>Opens the import dialog; after an import the units and the selected check's history are read again.</summary>
    internal void ShowImportQcHistory(ImportQcHistoryViewModel import)
    {
        if (!_importRegistered)
        {
            Dialog.Register<ImportQcHistoryView, ImportQcHistoryViewModel>();
            _importRegistered = true;
        }

        Dialog.CreateDialog(import)
            .WithSuccessCallback(_ =>
            {
                if (import.Imported is { } added) NotifyUser(ImportTitle, $"{added.Plural("record")} imported.");
                LoadUnits();
            })
            .Show();
    }
}
