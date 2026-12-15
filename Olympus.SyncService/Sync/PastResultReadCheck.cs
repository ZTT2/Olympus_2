using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// What an app from before imported tests (catalogue 67 or older, or a pull that names no version) gets of them: nothing (Q37). It
/// does not know the status Imported and would let a person complete, sign and report such a test as its own work. The service leaves
/// out the imports, the imported tests with their results, and the files and comments on both, from a pull and from every push answer. After its update an
/// app pulls everything again from the start (<c>SyncEngine</c>, a newer catalogue than the last pull's), so it then gets them.
/// </summary>
public static class PastResultReadCheck
{
    /// <summary>The first catalogue version whose app knows imported tests.</summary>
    public const int FirstCatalogue = 68;

    /// <param name="catalogueVersion">The version the app names; null for an app that names none.</param>
    /// <param name="find">Reads the record that a file or a comment is on.</param>
    public static bool IsHidden(StoredRow row, int? catalogueVersion, Func<string, StoredRow?> find)
    {
        if (catalogueVersion >= FirstCatalogue) return false;
        if (PastResultWriteCheck.Is(row.Table, PastResultWriteCheck.Imports)) return true;
        if (PastResultWriteCheck.IsImportedTest(row)) return true;
        if (!PastResultWriteCheck.Is(row.Table, PastResultWriteCheck.Files) && !RecordCommentWriteCheck.Covers(row.Table)) return false;
        var fields = PastResultWriteCheck.Fields(row);
        return PastResultWriteCheck.Text(fields, "EntityUid") is { Length: > 0 } uid
               && (PastResultWriteCheck.Is(PastResultWriteCheck.Text(fields, "EntityTable") ?? string.Empty, PastResultWriteCheck.Imports)
                   || (find(uid) is { } on && PastResultWriteCheck.IsImportedTest(on)));
    }
}
