using System.Collections.Frozen;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// Who may write the per-account rows of the Sim Physics training bench (D318), checked by the sync service on push
/// (<c>TrainingWriteCheck</c>) as the desktop does in <c>Competencies</c> and <c>Flashcards</c>. A competency sign-off
/// (<c>TrainingSignOffs</c>) is added only, by a physicist or an administrator in its own name, for another account; it is never
/// changed (an administrator may only clear the signer's link when the signer's account is deleted) and only an administrator
/// deletes one. A drill result (<c>TrainingDrillResults</c>) is added only, by the account that took the drill. Flashcard boxes
/// (<c>TrainingFlashcards</c>) are written by their own account. A trainee account (D163: its own education work only) writes its
/// own drill results and flashcards, never a sign-off or a case.
/// </summary>
public static class TrainingWrites
{
    public const string SignOffs = "TrainingSignOffs";
    public const string DrillResults = "TrainingDrillResults";
    public const string Flashcards = "TrainingFlashcards";

    /// <summary>The account a training row belongs to.</summary>
    public const string UserColumn = "UserID";

    /// <summary>The sign-off's link to the account that signed it.</summary>
    public const string SignerColumn = "SignedByUserID";

    /// <summary>The sign-off's signer name: on push, the signer's display name.</summary>
    public const string SignerNameColumn = "SignedBy";

    private static readonly FrozenSet<string> TableNames = new[] { SignOffs, DrillResults, Flashcards }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>True for the training tables whose rows are checked one by one (<see cref="Problem"/>).</summary>
    public static bool Covers(string table) => TableNames.Contains(table);

    /// <summary>True when a trainee account may write some rows of the table (its own drill results and flashcards).</summary>
    public static bool TraineeMayWrite(string table) =>
        string.Equals(table, DrillResults, StringComparison.OrdinalIgnoreCase) || string.Equals(table, Flashcards, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Null when the account <paramref name="me"/> may write <paramref name="written"/> over <paramref name="stored"/> (the stored
    /// row's synced columns; null for a new row), else the reason. <paramref name="signs"/> is true for a physicist or an
    /// administrator; <paramref name="administrator"/> for an administrator. Sending back the stored row unchanged is no change and
    /// is checked by the caller.
    /// </summary>
    public static string? Problem(string table, JsonObject written, JsonObject? stored, string me, bool signs, bool administrator)
    {
        var user = SyncPayload.LinkUid(written, UserColumn);
        if (string.Equals(table, SignOffs, StringComparison.OrdinalIgnoreCase))
        {
            if (!signs) return "only a physicist or an administrator signs a competency";
            if (stored is not null)
                return administrator && OnlySignerCleared(written, stored) ? null : "a sign-off is never changed";
            if (SyncPayload.LinkUid(written, SignerColumn) != me) return "a sign-off is signed in the pushing account's own name";
            if (user is null || user == me) return "nobody signs their own competency";
            return null;
        }

        if (string.Equals(table, DrillResults, StringComparison.OrdinalIgnoreCase))
        {
            if (stored is not null) return "a drill result is never changed";
            return user == me ? null : "a drill result is written by the account that took the drill";
        }

        if (string.Equals(table, Flashcards, StringComparison.OrdinalIgnoreCase))
        {
            if (administrator) return null;
            if (user != me) return "flashcard boxes are written by their own account";
            if (stored is not null && SyncPayload.LinkUid(stored, UserColumn) != me) return "flashcard boxes are written by their own account";
            return null;
        }

        return "not a training table";
    }

    /// <summary>
    /// True when the only change is the signer's link cleared (<c>TrainingSchema.ForgetUser</c> when the signer's account is deleted).
    /// </summary>
    public static bool OnlySignerCleared(JsonObject written, JsonObject stored)
    {
        if (SyncPayload.LinkUid(written, SignerColumn) is not null) return false;
        var names = written.Select(p => p.Key).Union(stored.Select(p => p.Key), StringComparer.Ordinal);
        return names.All(name => name == SignerColumn || SyncPayload.Canonical(written[name]) == SyncPayload.Canonical(stored[name]));
    }
}
