using System.Collections.Generic;

namespace Olympus_2.Models.Lists;

/// <summary>
/// A list that is not a grid (a list of cards, a table of tiles) gives its columns and rows as a <see cref="ListSnapshot"/>, from the
/// same column definitions as its CSV export, so Copy (Ctrl+C) and Print (Ctrl+P) work on it too (QOL Q3, Q54). A page view
/// view model implements it and the view sets <c>ListTools.Source</c> on the list.
/// </summary>
public interface IListSnapshotSource
{
    /// <summary>The list as shown now; <paramref name="selected"/> holds the selected items (empty: none) and the snapshot then has just those rows. Null when there is nothing to give.</summary>
    ListSnapshot? SnapshotList(IReadOnlyList<object> selected);
}
