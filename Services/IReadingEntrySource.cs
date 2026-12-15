namespace Olympus_2.Services;

/// <summary>
/// What a reading box's view model tells the reading entry (Q1, Q7): the unit of the field, so a typed "850 mR" can be
/// converted, and the last value of the same reading, so a value in the wrong unit can be noticed. Both may be null.
/// </summary>
public interface IReadingEntrySource
{
    /// <summary>The unit of the field ("mGy"), or null when it has none.</summary>
    string? EntryUnit { get; }

    /// <summary>The last value of this reading (the previous test's, or yesterday's), or null.</summary>
    double? EntryPrevious { get; }
}
