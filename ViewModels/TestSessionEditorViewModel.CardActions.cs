using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// The testing dialog's side of the card actions: Re-measure's cursor, Create follow-up now (TST.01), the review flags on Summary and their
// block on Complete's sign path (TST.05), the test photos (TST.02) and Next Problem (TST.04).
public partial class TestSessionEditorViewModel
{
    // ------------------------------------------------------------------ the cursor

    /// <summary>Raised to put the keyboard in a reading box (Re-measure, Next Problem); the view shows its section and focuses it.</summary>
    public event Action<ReadingViewModel>? ReadingFocusRequested;

    internal void FocusReading(ReadingViewModel reading)
    {
        SelectedTabIndex = TestsTab;
        SelectGroupOf(reading.Input.Entry);
        ReadingFocusRequested?.Invoke(reading);
    }

    // ------------------------------------------------------------------ TST.01 create follow-up now

    /// <summary>Opens a follow-up for the failed test now; false (with a message) when it can't.</summary>
    internal bool OpenFollowUpNow(TestEntryViewModel entry)
    {
        if (IsReadOnly || IsTrial || !EnsureSessionSaved() || _sessionId is not { } sessionId) return false;
        try
        {
            TestIssues.OpenForTest(sessionId, entry.Definition.Id, entry.Name, TestIssues.Major, DateTime.UtcNow);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or SqliteException or ArgumentException)
        {
            ValidationMessage = e.Message;
            return false;
        }
        ValidationMessage = $"Follow-up opened for {entry.Name}.";
        return true;
    }

    // ------------------------------------------------------------------ TST.05 review flags

    /// <summary>The flagged tests, in order (Summary's Flagged to check list).</summary>
    public IReadOnlyList<TestEntryViewModel> FlaggedTests => Tests.Where(t => t.IsFlagged).ToList();

    public bool HasFlaggedTests => Tests.Any(t => t.IsFlagged);

    /// <summary>"2 tests flagged to check: signing waits until they are cleared".</summary>
    public string FlaggedText => $"{FlaggedTests.Count.Plural("test")} flagged to check: signing waits until the flags are cleared";

    internal void FlagsChanged()
    {
        OnPropertyChanged(nameof(FlaggedTests));
        OnPropertyChanged(nameof(HasFlaggedTests));
        OnPropertyChanged(nameof(FlaggedText));
    }

    /// <summary>Shows a flagged test from the Summary list.</summary>
    [RelayCommand]
    private void GoToTest(TestEntryViewModel? entry)
    {
        if (entry is null) return;
        ShowTest(Tests.IndexOf(entry));
    }

    // ------------------------------------------------------------------ TST.02 test photos

    /// <summary>Photos can be added: an editable, unsigned session that is not a trial run.</summary>
    public bool CanAddTestPhotos => CanEdit && !IsSigned && !IsTrial;

    /// <summary>Reads the session's test photos onto the cards (nothing for an unsaved session).</summary>
    private void RefreshTestPhotos()
    {
        if (_sessionId is not { } id) return;
        Dictionary<string, List<RecordAttachment>> byTest;
        try { byTest = TestPhotos.For(id); }
        catch (SqliteException e)
        {
            LogService.Warn("The test photos could not be read.", e);
            return;
        }
        foreach (var entry in Tests)
            entry.SetPhotos(byTest.GetValueOrDefault(TestPhotos.KeyOf(entry.Definition.Id)) ?? new List<RecordAttachment>());
    }

    /// <summary>Adds the files at <paramref name="paths"/> to the test (the session is saved as a draft first when it is new).</summary>
    internal void AddTestPhotos(TestEntryViewModel entry, IReadOnlyList<string> paths)
    {
        if (!CanAddTestPhotos || !EnsureSessionSaved() || _sessionId is not { } id) return;
        var error = Attempt(() =>
        {
            foreach (var path in paths)
                RecordAttachments.Add(TestPhotos.Table, id, TestPhotos.NameFor(entry.Definition.Id, path), File.ReadAllBytes(path), DateTime.Now);
        }, "The photo could not be added.");
        if (error is not null) ValidationMessage = error;
        RefreshTestPhotos();
    }

    /// <summary>Opens a photo in the app the computer uses for it.</summary>
    internal async Task OpenTestPhoto(RecordAttachment? photo)
    {
        if (photo is null) return;
        byte[]? data = null;
        if (await AttemptAsync(async () => data = await Loader.Heavy(() => RecordAttachments.Data(photo.Id)), "The photo could not be read.") is { } error)
        {
            ValidationMessage = error;
            return;
        }
        if (data is null)
        {
            ValidationMessage = "That photo is no longer there.";
            return;
        }
        var copy = photo with { FileName = TestPhotos.DisplayName(photo.FileName) };
        var path = RecordAttachments.WriteTemporaryCopy(copy, data);
        if (await LauncherService.OpenFileAsync(null, path) is not OpenFileResult.Opened)
            ValidationMessage = $"Olympus does not open {Path.GetExtension(copy.FileName)} files. It is saved in {Path.GetDirectoryName(path)}.";
    }

    /// <summary>Removes a photo; false (with a message) when it can't.</summary>
    internal bool RemoveTestPhoto(RecordAttachment photo)
    {
        if (!CanAddTestPhotos) return false;
        if (Attempt(() => RecordAttachments.Delete(photo.Id), "The photo could not be removed.") is { } error)
        {
            ValidationMessage = error;
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ TST.04 next problem

    private TestEntryViewModel? _lastProblem;

    /// <summary>
    /// The next test after <paramref name="after"/> (in test order, wrapping round) that failed or still needs a reading; tests marked
    /// Not performed are skipped. Null when there is none.
    /// </summary>
    internal TestEntryViewModel? NextProblem(TestEntryViewModel? after)
    {
        var all = Tests.ToList();
        if (all.Count == 0) return null;
        var start = after is null ? 0 : all.IndexOf(after) + 1;
        for (var step = 0; step < all.Count; step++)
        {
            var entry = all[(start + step) % all.Count];
            if (entry.IsFail || entry.Status == TestStatus.Incomplete) return entry;
        }
        return null;
    }

    /// <summary>The first empty reading of a test, or null.</summary>
    private static ReadingViewModel? FirstEmptyReading(TestEntryViewModel entry) =>
        entry.Inputs.SelectMany(i => i.Readings).FirstOrDefault(r => r.IsEmpty);

    /// <summary>
    /// Next Problem (F8, the header button): jumps to the next failed or unanswered test across the sections, and puts the cursor in its
    /// first empty reading; a test whose readings are on the Data Entry tab shows its table there. Says so when there is none.
    /// </summary>
    [RelayCommand]
    private void NextProblem()
    {
        var next = NextProblem(_lastProblem is not null && Tests.Contains(_lastProblem) ? _lastProblem : null);
        if (next is null)
        {
            ValidationMessage = "No failed or unanswered tests left.";
            return;
        }
        _lastProblem = next;
        if (CanEdit && FirstEmptyReading(next) is { } empty)
        {
            FocusReading(empty);
            return;
        }
        if (next.Status == TestStatus.Incomplete && next.ShowEditInDataEntry)
        {
            next.EditInDataEntryCommand.Execute(null);
            return;
        }
        ShowTest(Tests.IndexOf(next));
    }

    /// <summary>How many tests failed or still need a reading (the Next Problem button's tooltip).</summary>
    public string NextProblemTip => "Go to the next failed or unanswered test (F8)";
}
