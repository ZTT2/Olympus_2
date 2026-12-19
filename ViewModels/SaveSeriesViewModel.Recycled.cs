using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// The recycled image guard in the save dialog (B4.13): before the first file is written, the ticked test series are compared with
// the images saved before. A finding is shown with the record it matches, and the series is saved once the physicist has written a
// note that acknowledges it (stored on the series, audited, and shown again by the check before signing only when missing).
public sealed partial class SaveSeriesViewModel
{
    /// <summary>The message in the footer while a recycled image warning waits for its note.</summary>
    public const string RecycleNeedsNote = "Some images were saved before. Read the warning, write a note and save again to go on.";

    /// <summary>What the guard found for the ticked series; one sentence each. Empty when nothing matched.</summary>
    public ObservableCollection<string> RecycledFindings { get; } = new();

    public bool HasRecycledFindings => RecycledFindings.Count > 0;

    /// <summary>The acknowledgement note; kept on every series that had a finding.</summary>
    [ObservableProperty] private string? _recycleNote;

    [ObservableProperty] private string? _recycleNoteError;

    partial void OnRecycleNoteChanged(string? value) => RecycleNoteError = null;

    /// <summary>The ticked series that had a finding at the last check.</summary>
    private readonly HashSet<SaveSeriesRow> _recycledRows = new();

    /// <summary>
    /// The check itself: the findings of each ticked series. Replaced by tests; the default fingerprints the files off the UI thread
    /// and reads the database (<see cref="RecycledImageGuard"/>). A file that can't be read is skipped, never a reason to stop saving.
    /// </summary>
    public Func<IReadOnlyList<SaveSeriesRow>, int, int?, Task<IReadOnlyDictionary<SaveSeriesRow, IReadOnlyList<RecycleFinding>>>> RecycleCheck { get; set; } = DefaultRecycleCheck;

    private static Task<IReadOnlyDictionary<SaveSeriesRow, IReadOnlyList<RecycleFinding>>> DefaultRecycleCheck(IReadOnlyList<SaveSeriesRow> rows, int unitId, int? sessionId) =>
        Task.Run<IReadOnlyDictionary<SaveSeriesRow, IReadOnlyList<RecycleFinding>>>(() =>
        {
            var testDate = sessionId is { } id ? TestManager.GetSession(id)?.TestDate : null;
            var result = new Dictionary<SaveSeriesRow, IReadOnlyList<RecycleFinding>>();
            foreach (var row in rows)
            {
                var prints = row.Series.Slices.Select(slice => ImageFingerprint.OfFile(slice.FilePath)).ToList();
                var found = RecycledImageGuard.Check(prints, unitId, sessionId, row.Series.Slices.FirstOrDefault()?.StudyDate, testDate);
                if (found.Count > 0) result[row] = found;
            }
            return result;
        });

    /// <summary>
    /// Runs the guard for the ticked test series. Returns null when the save may go on (nothing found, or the note is written);
    /// otherwise the message that stops it. Artifact records are not checked.
    /// </summary>
    private async Task<string?> RecycleStop(IReadOnlyList<SaveSeriesRow> included, int unitId, int? sessionId)
    {
        _recycledRows.Clear();
        RecycledFindings.Clear();
        if (!IsTestSeries)
        {
            OnPropertyChanged(nameof(HasRecycledFindings));
            return null;
        }
        IReadOnlyDictionary<SaveSeriesRow, IReadOnlyList<RecycleFinding>> found;
        IsSaving = true;   // the files are read: no second Save meanwhile
        try { found = await RecycleCheck(included, unitId, sessionId); }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("The recycled image guard could not run; the series is saved without the check.", e);
            found = new Dictionary<SaveSeriesRow, IReadOnlyList<RecycleFinding>>();
        }
        finally { IsSaving = false; }

        foreach (var (row, findings) in found)
        {
            _recycledRows.Add(row);
            var many = found.Count > 1;
            foreach (var f in findings) RecycledFindings.Add(many ? $"{row.Title}: {f.Text}" : f.Text);
        }
        OnPropertyChanged(nameof(HasRecycledFindings));
        if (found.Count == 0) return null;
        if (string.IsNullOrWhiteSpace(RecycleNote))
        {
            RecycleNoteError = RecycleNeedsNote;
            return RecycleNeedsNote;
        }
        return null;
    }

    /// <summary>The note to store on this row's series: the physicist's, only where the guard found something.</summary>
    private string? RecycleNoteFor(SaveSeriesRow row) =>
        _recycledRows.Contains(row) && !string.IsNullOrWhiteSpace(RecycleNote) ? RecycleNote.Trim() : null;
}
