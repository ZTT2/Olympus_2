using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

// SUI.12: a test copied from the test library shows whether it has drifted from its entry, what differs, and Update From Library.
public sealed partial class TestEditorViewModel
{
    private LibraryEntry? _libraryEntry;
    private int? _libraryEntryRead;

    /// <summary>How this test compares with its library entry now; null for a test not from the library (the entry is read once per form).</summary>
    public LibraryDrift? LibraryDrift
    {
        get
        {
            if (Test.Library is not { } origin) return null;
            if (_libraryEntryRead != origin.EntryId)
            {
                _libraryEntryRead = origin.EntryId;
                _libraryEntry = null;
                try
                {
                    _libraryEntry = TestLibrary.Get(origin.EntryId);
                }
                catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or System.Text.Json.JsonException)
                {
                    Services.LogService.Warn("The test library could not be read for the library drift check.", e);
                }
            }
            return TestLibraryDrift.Check(Test, _libraryEntry is null ? new List<LibraryEntry>() : new List<LibraryEntry> { _libraryEntry });
        }
    }

    /// <summary>True when the test came from the library (the library callout shows).</summary>
    public bool HasLibraryOrigin => Test.Library is not null;

    /// <summary>True when the copy and its entry differ.</summary>
    public bool IsLibraryDrifted => LibraryDrift?.HasDrifted == true;

    /// <summary>The callout line, such as "Copied from the library entry 'CT dose'; the library entry changed since."</summary>
    public string LibraryDriftText => LibraryDrift?.Text ?? string.Empty;

    /// <summary>What differs between the entry (old) and this copy (new), one line per field.</summary>
    public IReadOnlyList<string> LibraryDriftLines =>
        LibraryDrift?.Changes.Select(c => $"{c.Path}: library {c.Old ?? "none"} · this copy {c.New ?? "none"}").ToList() ?? new List<string>();

    private bool CanUpdateFromLibrary() => LibraryDrift is { HasDrifted: true, Entry: { } entry } && entry.Pages.Count == 0;

    /// <summary>Update From Library: the copy takes the entry's test as it is now; one undo step.</summary>
    [RelayCommand(CanExecute = nameof(CanUpdateFromLibrary))]
    private void UpdateFromLibrary()
    {
        if (LibraryDrift?.Entry is not { } entry || !TestLibraryDrift.UpdateFromLibrary(Test, entry)) return;
        LastEditedField = nameof(UpdateFromLibrary);
        Edited();
        UpdateFromLibraryCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Keep This Copy: records the entry as it is now, so the copy no longer shows as drifted until either side changes again.</summary>
    [RelayCommand]
    private void KeepLibraryCopy()
    {
        if (LibraryDrift?.Entry is not { } entry) return;
        TestLibraryDrift.MarkCopied(Test, entry);
        LastEditedField = nameof(KeepLibraryCopy);
        Edited();
        UpdateFromLibraryCommand.NotifyCanExecuteChanged();
    }
}
