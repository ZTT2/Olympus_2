using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels.PastResults;

/// <summary>One import in the list: what it added, by whom, and whether it can still be undone.</summary>
public sealed partial class PastResultImportRow : ObservableObject
{
    public PastResultImportRow(PastResultImport import, string? blockedText)
    {
        Import = import;
        BlockedText = blockedText;
    }

    public PastResultImport Import { get; }

    public string KindText => Import.Kind == PastResultSource.Report ? "Report" : "Spreadsheet";

    public string FileText => Import.Company.NullIfBlank() is { } company ? $"{Import.FileName} · {company}" : Import.FileName;

    /// <summary>Why it can't be undone, or null when it can.</summary>
    public string? BlockedText { get; }

    public bool CanUndo => BlockedText is null;

    public bool HasFile => Import.File is not null;

    /// <summary>The question under the row after Undo Import…</summary>
    [ObservableProperty] private bool _isConfirming;

    public string ConfirmText => $"Remove {Import.Results.Plural("result")} in {Import.SessionIds.Count.Plural("imported test")} and the kept file? This can't be undone.";
}

/// <summary>
/// Past Result Imports (Q37, Q38): every import with a test on the unit (or every import of the practice), who made it and when, its kept
/// source file, and Undo Import… for the account that made it or an administrator, until something depends on it.
/// </summary>
public sealed partial class PastResultImportsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int? _unitId;
    private readonly Action _changed;

    public PastResultImportsViewModel(DialogManager dialog, int? unitId, string lead, Action changed)
    {
        _dialog = dialog;
        _unitId = unitId;
        _changed = changed;
        Lead = lead;
        Read();
    }

    public string Lead { get; }

    public ObservableCollection<PastResultImportRow> Imports { get; } = new();

    public bool IsEmpty => Imports.Count == 0 && Message is null;

    /// <summary>What went wrong, or what was done last.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsEmpty))] private string? _message;

    private void Read()
    {
        var rows = new List<PastResultImportRow>();
        Message = Attempt(() =>
        {
            foreach (var import in PastResultImports.All(_unitId))
                rows.Add(new PastResultImportRow(import, !PastResultImports.MayUndo(GlobalConfig.currentUser, import.ImportedByUserId) ? PastResultImports.UndoRefusal
                    : PastResultImports.BlockedText(PastResultImports.Dependents(import))));
        }, "Could not read the imports.");
        Imports.Clear();
        foreach (var row in rows) Imports.Add(row);
        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    private void AskUndo(PastResultImportRow? row)
    {
        if (row is not { CanUndo: true }) return;
        foreach (var other in Imports) other.IsConfirming = other == row;
    }

    [RelayCommand]
    private void KeepImport(PastResultImportRow? row)
    {
        if (row is not null) row.IsConfirming = false;
    }

    /// <summary>Undoes the whole import after the question under its row.</summary>
    [RelayCommand]
    private void Undo(PastResultImportRow? row)
    {
        if (row is not { CanUndo: true, IsConfirming: true }) return;
        var failed = Attempt(() => PastResultImports.Undo(row.Import), "Could not undo the import. Nothing was removed.");
        Read();
        if (failed is not null)
        {
            Message = failed;
            return;
        }

        Message = $"Import of {row.Import.FileName} undone.";
        _changed();
    }

    /// <summary>Saves a copy of the file the results came from, after its checksum is checked. It is never opened by Olympus.</summary>
    [RelayCommand]
    private async Task SaveFile(PastResultImportRow? row)
    {
        if (row is not { HasFile: true }) return;
        string? saved = null;
        var name = Path.GetFileName(row.Import.FileName);
        var type = new FilePickerFileType("Source file") { Patterns = new[] { "*" + Path.GetExtension(name) } };
        Message = await AttemptAsync(async () => saved = await ExportService.SaveAsync(null, "Save source file", name, type,
            () => Task.FromResult(PastResultImports.SourceOf(row.Import) ?? throw new InvalidOperationException("The file is no longer kept."))), "Could not save the file.");
        if (Message is null && saved is not null) Message = $"File saved to {saved}";
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this, new CloseDialogOptions { Success = true });
}
