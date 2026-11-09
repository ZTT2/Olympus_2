using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>One modality whose suite version differs between two releases.</summary>
public sealed record ReleaseItemChange(string Modality, int? OldVersionId, int? NewVersionId);

/// <summary>Compares the items of two releases.</summary>
public static class ReleaseDiff
{
    /// <summary>The modalities added, removed or pointing at another suite version.</summary>
    public static IReadOnlyList<ReleaseItemChange> Compare(IReadOnlyList<ReleaseItem> a, IReadOnlyList<ReleaseItem> b) =>
        throw new NotImplementedException();
}
