using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>One changed field, by path (e.g. "limits.max"); values as text, null when absent.</summary>
public sealed record FieldChange(string Path, string? Old, string? New);

/// <summary>A suite test present in both versions with changes.</summary>
public sealed record TestChange(string Id, string Name, IReadOnlyList<FieldChange> FieldChanges);

/// <summary>A suite test added or removed.</summary>
public sealed record TestRef(string Id, string Name, string Section);

/// <summary>A change to an override layer; <paramref name="Kind"/> is added, removed or changed.</summary>
public sealed record OverrideChange(string Make, string? Model, string Kind, IReadOnlyList<FieldChange> Changes);

/// <summary>The differences between two suite definitions.</summary>
public sealed record SuiteDiffResult(
    IReadOnlyList<FieldChange> HeaderChanges,
    IReadOnlyList<TestRef> Added,
    IReadOnlyList<TestRef> Removed,
    IReadOnlyList<TestChange> Changed,
    IReadOnlyList<OverrideChange> OverrideChanges,
    int FormattingOnlyCount)
{
    /// <summary>True when nothing differs (formatting-only differences do not count).</summary>
    public bool IsEmpty =>
        HeaderChanges.Count == 0 && Added.Count == 0 && Removed.Count == 0 && Changed.Count == 0 && OverrideChanges.Count == 0;

    /// <summary>A one-line plain-English summary, e.g. "2 tests changed, 1 added".</summary>
    public string Summary() => throw new NotImplementedException();
}

/// <summary>Compares two suite definitions.</summary>
public static class SuiteDiff
{
    /// <summary>What changed from <paramref name="a"/> (older) to <paramref name="b"/> (newer).</summary>
    public static SuiteDiffResult Compare(SuiteDefinition a, SuiteDefinition b) => throw new NotImplementedException();
}
