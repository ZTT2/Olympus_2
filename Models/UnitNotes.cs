using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Records;

namespace Olympus_2.Models;

/// <summary>
/// Pinned notes on a unit (glossary: pinned note, SWS.03): a short warning ("Table drifts, use the second phantom") that shows as a
/// banner on the unit's record, during a test in the Site Workspace and on the site's Overview and Units tab. Stored as pinned
/// comments of the shared comment thread (<see cref="RecordComments"/>, block #2) on entity <see cref="Entity"/>; staff only.
/// </summary>
public static class UnitNotes
{
    /// <summary>The audit trail's name for a unit (the comment's entity).</summary>
    public const string Entity = "Unit";

    /// <summary>The longest pinned note kept (a banner, not a report).</summary>
    public const int MaxLength = 300;

    /// <summary>The pinned notes of the units, newest first.</summary>
    public static List<RecordComment> Pinned(IReadOnlyCollection<int> unitIds) => RecordComments.Pinned(Entity, unitIds);

    /// <summary>Why the note can't be pinned, or null.</summary>
    public static string? Problem(string? text) =>
        string.IsNullOrWhiteSpace(text) ? "Write the note first."
        : text.Trim().Length > MaxLength ? $"A pinned note is {MaxLength} characters at most: keep it short." : null;

    /// <summary>Pins a note on the unit (refused for a client account).</summary>
    public static RecordComment Pin(int unitId, string text, User author)
    {
        if (Problem(text) is { } problem) throw new InvalidOperationException(problem);
        return RecordComments.Add(Entity, unitId, CommentKind.Pinned, text.Trim(), author);
    }

    /// <summary>Removes a pinned note (its author or an administrator).</summary>
    public static void Unpin(long noteId, User actor) => RecordComments.Delete(noteId, actor);

    /// <summary>Removes every comment of the unit inside the caller's transaction (the unit is being deleted).</summary>
    public static void DeleteFor(Microsoft.Data.Sqlite.SqliteTransaction transaction, int unitId)
    {
        if (Data.Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $n", ("$n", RecordComments.Table)) > 0)
            RecordComments.DeleteAll(transaction, Entity, unitId);
    }

    /// <summary>The notes of one unit from a site's list.</summary>
    public static IReadOnlyList<RecordComment> Of(IEnumerable<RecordComment> notes, int? unitId) =>
        unitId is { } id ? notes.Where(n => n.EntityId == id).ToList() : Array.Empty<RecordComment>();
}
