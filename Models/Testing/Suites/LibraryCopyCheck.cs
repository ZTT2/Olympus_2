using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>How a suite test copied from the test library compares with its library entry now (SUI.12).</summary>
public enum LibraryCopyState
{
    /// <summary>The copy and the entry are the same.</summary>
    Same,

    /// <summary>The library entry changed since the copy was made; the copy was not edited.</summary>
    LibraryChanged,

    /// <summary>The copy was edited in the suite; the library entry is as it was.</summary>
    CopyEdited,

    /// <summary>Both changed.</summary>
    BothChanged,

    /// <summary>The library entry was deleted.</summary>
    EntryDeleted
}

/// <summary>One suite test copied from the library and how it compares (SUI.12).</summary>
public sealed record LibraryCopyStatus(SuiteTest Test, LibraryEntry? Entry, LibraryCopyState State, IReadOnlyList<FieldChange> Changes)
{
    /// <summary>True when the copy differs from the entry (or the entry is gone).</summary>
    public bool HasChanged => State != LibraryCopyState.Same;

    /// <summary>"Copied from the library entry 'CT dose'; the library entry changed since."</summary>
    public string Text => State switch
    {
        LibraryCopyState.Same => $"Copied from the library entry '{Entry?.Name}'; still the same.",
        LibraryCopyState.LibraryChanged => $"Copied from the library entry '{Entry?.Name}'; the library entry changed since.",
        LibraryCopyState.CopyEdited => $"Copied from the library entry '{Entry?.Name}'; this copy was edited since.",
        LibraryCopyState.BothChanged => $"Copied from the library entry '{Entry?.Name}'; both this copy and the library entry changed since.",
        _ => "Copied from a library entry that was deleted."
    };
}

/// <summary>
/// Library copy check (SUI.12): a test added from the test library records the entry and the hash of the entry's test
/// (<see cref="SuiteTest.Library"/>); this compares a copy with the entry now. Copies stay independent: nothing changes unless the
/// administrator chooses Update From Library. Pure apart from the reads the caller passes in.
/// </summary>
public static class LibraryCopyCheck
{
    /// <summary>
    /// The hash of what a test does, for comparing a copy with its library entry: the canonical test without its id, group, previous ids,
    /// saved test cases, library link and requirement mapping (those are the suite's own).
    /// </summary>
    public static string HashOf(SuiteTest test) => SuiteJson.ComputeHash(SuiteJson.Canonical(new SuiteDefinition { Tests = { Comparable(test) } }));

    /// <summary>A copy of <paramref name="test"/> with the suite's own fields cleared.</summary>
    private static SuiteTest Comparable(SuiteTest test)
    {
        var copy = SuiteDefinition.FromJson(new SuiteDefinition { Tests = { test } }.ToJson()).Tests[0];
        copy.Id = "test";
        copy.Section = "General";
        copy.PreviousIds = null;
        copy.Library = null;
        copy.TestCases = null;
        copy.Requirements = null;   // the suite's own requirement mapping (SUI.04)
        return copy;
    }

    /// <summary>Records on <paramref name="copy"/> that it came from <paramref name="entry"/> as the entry is now.</summary>
    public static void MarkCopied(SuiteTest copy, LibraryEntry entry)
    {
        copy.Library = null;
        var library = HashOf(entry.Test);
        var own = HashOf(copy);
        copy.Library = new LibraryOrigin { EntryId = entry.Id, Hash = library, CopyHash = own == library ? null : own };
    }

    /// <summary>How <paramref name="test"/> compares with its entry among <paramref name="entries"/>; null for a test not from the library.</summary>
    public static LibraryCopyStatus? Check(SuiteTest test, IEnumerable<LibraryEntry> entries)
    {
        if (test.Library is not { } origin) return null;
        var entry = entries.FirstOrDefault(e => e.Id == origin.EntryId && !e.IsUnreadable);
        if (entry is null) return new LibraryCopyStatus(test, null, LibraryCopyState.EntryDeleted, Array.Empty<FieldChange>());
        var libraryNow = HashOf(entry.Test);
        var copyNow = HashOf(test);
        var libraryChanged = !string.Equals(libraryNow, origin.Hash, StringComparison.Ordinal);
        var copyEdited = !string.Equals(copyNow, origin.CopyHash ?? origin.Hash, StringComparison.Ordinal);
        var differs = libraryChanged || copyEdited;
        var state = !differs ? LibraryCopyState.Same
            : libraryChanged && copyEdited ? LibraryCopyState.BothChanged
            : libraryChanged ? LibraryCopyState.LibraryChanged
            : LibraryCopyState.CopyEdited;
        var changes = differs
            ? SuiteDiff.Compare(new SuiteDefinition { Tests = { Comparable(entry.Test) } }, new SuiteDefinition { Tests = { Comparable(test) } })
                .Changed.SelectMany(c => c.FieldChanges).ToList()
            : (IReadOnlyList<FieldChange>)Array.Empty<FieldChange>();
        return new LibraryCopyStatus(test, entry, state, changes);
    }

    /// <summary>Every library copy of <paramref name="definition"/> with how it compares, in suite order.</summary>
    public static IReadOnlyList<LibraryCopyStatus> CheckAll(SuiteDefinition definition, IReadOnlyList<LibraryEntry> entries) =>
        definition.Tests.Select(t => Check(t, entries)).OfType<LibraryCopyStatus>().ToList();

    /// <summary>
    /// Update From Library: the copy takes the entry's test (formula, limits, inputs, walkthrough …) and keeps its own id, group, previous
    /// ids and saved test cases, and records the entry as it is now. Refused (false) for an entry that owns input pages: add it again from the
    /// library instead, so the pages are copied with it.
    /// </summary>
    public static bool UpdateFromLibrary(SuiteTest copy, LibraryEntry entry)
    {
        if (entry.Pages.Count > 0 || entry.IsUnreadable) return false;
        // The same object is updated in place, so an open editor of the copy stays bound to it.
        var fresh = SuiteDefinition.FromJson(new SuiteDefinition { Tests = { entry.Test } }.ToJson()).Tests[0];
        copy.Name = fresh.Name;
        copy.Kind = fresh.Kind;
        copy.Reference = fresh.Reference;
        copy.Criteria = fresh.Criteria;
        copy.Inputs = fresh.Inputs;
        copy.Formula = fresh.Formula;
        copy.ResultUnit = fresh.ResultUnit;
        copy.Decimals = fresh.Decimals;
        copy.Limits = fresh.Limits;
        copy.Walkthrough = fresh.Walkthrough;
        copy.Sample = fresh.Sample;
        copy.When = fresh.When;
        copy.Applies = fresh.Applies;
        copy.ForEach = fresh.ForEach;
        copy.ChangeFlagPercent = fresh.ChangeFlagPercent;
        copy.Minutes = fresh.Minutes;
        MarkCopied(copy, entry);
        return true;
    }
}
