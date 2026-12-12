using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Documents;

/// <summary>
/// The Library shelf (RES.01): the documents an account pinned and the last <see cref="RecentLimit"/> it read, newest first. One
/// <c>ResourcePins</c> row per account, document and kind. Staff only; a read by an account that cannot edit is not recorded.
/// </summary>
public static class DocumentShelf
{
    public const string PinKind = "Pin";
    public const string RecentKind = "Recent";
    public const int RecentLimit = 5;

    /// <summary>The resource IDs the account pinned, newest first.</summary>
    public static List<int> Pinned(int? userId) => Ids(userId, PinKind);

    /// <summary>The resource IDs the account read last, newest first.</summary>
    public static List<int> Recent(int? userId) => Ids(userId, RecentKind);

    public static bool IsPinned(int? userId, int? resourceId) => resourceId is { } id && Pinned(userId).Contains(id);

    /// <summary>Pins or unpins a document for the signed-in account; returns whether it is pinned now.</summary>
    public static bool TogglePin(ResourceItem document)
    {
        ClientAccess.EnsureCanEdit();
        if (document.Id is not { } id || GlobalConfig.currentUser?.UserId is not { } userId) return false;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var removed = Db.Execute(transaction, "DELETE FROM ResourcePins WHERE UserID = $u AND ResourceID = $r AND Kind = $k",
            ("$u", userId), ("$r", id), ("$k", PinKind));
        if (removed == 0)
            Db.Insert(transaction, "INSERT INTO ResourcePins (UserID, ResourceID, Kind, At) VALUES ($u, $r, $k, $at)",
                ("$u", userId), ("$r", id), ("$k", PinKind), ("$at", DateTime.UtcNow));
        transaction.Commit();
        return removed == 0;
    }

    /// <summary>Moves the document to the top of the account's recent reads and keeps the last <see cref="RecentLimit"/>.</summary>
    public static void RecordRead(ResourceItem document)
    {
        var user = GlobalConfig.currentUser;
        if (document.Id is not { } id || user?.UserId is not { } userId || !ClientAccess.CanEdit(user)) return;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM ResourcePins WHERE UserID = $u AND ResourceID = $r AND Kind = $k",
            ("$u", userId), ("$r", id), ("$k", RecentKind));
        Db.Insert(transaction, "INSERT INTO ResourcePins (UserID, ResourceID, Kind, At) VALUES ($u, $r, $k, $at)",
            ("$u", userId), ("$r", id), ("$k", RecentKind), ("$at", DateTime.UtcNow));
        Db.Execute(transaction, """
                                DELETE FROM ResourcePins WHERE UserID = $u AND Kind = $k AND ID NOT IN (
                                    SELECT ID FROM ResourcePins WHERE UserID = $u AND Kind = $k ORDER BY At DESC, ID DESC LIMIT $n)
                                """, ("$u", userId), ("$k", RecentKind), ("$n", RecentLimit));
        transaction.Commit();
    }

    /// <summary>The shelf's documents in order, dropping IDs no longer among <paramref name="documents"/>.</summary>
    public static List<ResourceItem> Resolve(IEnumerable<int> ids, IReadOnlyList<ResourceItem> documents)
    {
        var byId = documents.Where(d => d.Id is not null).ToDictionary(d => d.Id!.Value);
        return ids.Select(id => byId.GetValueOrDefault(id)).OfType<ResourceItem>().ToList();
    }

    private static List<int> Ids(int? userId, string kind) => userId is null
        ? new List<int>()
        : Db.Query("SELECT ResourceID FROM ResourcePins WHERE UserID = $u AND Kind = $k ORDER BY At DESC, ID DESC",
            reader => reader.GetInt32(0), ("$u", userId), ("$k", kind));
}
