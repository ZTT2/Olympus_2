using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The columns of a site or unit that only a merge, an archive and their undo change (Q72, Q75), by the column that says when it was done.
/// Every edit carries them, so an edit made on an older version must not decide them; a <see cref="EndedState"/> says that a person did.
/// </summary>
public static class RecordStates
{
    public static IReadOnlyList<(string When, IReadOnlyList<string> Columns)> All { get; } =
    [
        ("MergedDate", ["MergedIntoID", "MergedDate", "MergedBy", "MergedValues"]), ("ArchivedDate", ["ArchivedDate", "ArchivedBy", "ArchivedReason"])
    ];

    public static bool Covers(string table) => table is "Sites" or "Units";

    /// <summary>Gives <paramref name="row"/> the state of <paramref name="from"/>.</summary>
    public static void Copy(IReadOnlyList<string> columns, JsonObject from, JsonObject row)
    {
        foreach (var column in columns.Where(c => row.ContainsKey(c) || from.ContainsKey(c))) row[column] = from[column]?.DeepClone();
    }
}

/// <summary>
/// A merge or archive that a person undid, named by the column and value that said when it was done. A change without that state sends
/// the ones it knows of, so the service can tell an undo made on an older version, or sent again after a service restore, from an old edit.
/// </summary>
public sealed record EndedState(string Column, string Value);
