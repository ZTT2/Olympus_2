using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Cbt;

/// <summary>
/// A trainee's Done marks in the CBT library (CBT-09, glossary: CBT progress): table <c>CbtProgress</c>, one row per account and item
/// marked Done (Mark as Done, or a video watched to 90 %). Synced (group B, staff only: client accounts never see CBT), so an account's
/// progress follows it to every computer; written only for the signed-in account. Not audited (a reading mark, like the page choices).
/// Deleted with its item (<see cref="CbtLibrary.Delete"/>).
/// </summary>
public static class CbtProgress
{
    /// <summary>A video watched this far (of its length) marks itself Done.</summary>
    public const double WatchedFraction = 0.9;

    public static void CreateTables(SqliteConnection connection)
    {
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS CbtProgress (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UserID  INTEGER NOT NULL,
                                   NodeID  INTEGER NOT NULL,
                                   DoneAt  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_CbtProgress_User ON CbtProgress(UserID, NodeID);
                               CREATE INDEX IF NOT EXISTS IX_CbtProgress_Node ON CbtProgress(NodeID);
                               """);
    }

    /// <summary>The items <paramref name="userId"/> marked Done.</summary>
    public static HashSet<int> DoneBy(int userId) =>
        Db.Query("SELECT NodeID FROM CbtProgress WHERE UserID = $user", r => r.GetInt32(0), ("$user", userId)).ToHashSet();

    /// <summary>The signed-in account's Done items; none when no one is signed in or there is no table to read.</summary>
    public static HashSet<int> DoneByCurrentUserIfAny()
    {
        if (GlobalConfig.currentUser?.UserId is not { } id) return [];
        try
        {
            return DoneBy(id);
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    /// <summary>
    /// Marks <paramref name="nodeId"/> Done (or not) for <paramref name="userId"/>. Marking twice keeps one row; un-marking removes every
    /// row of the pair (two computers may each have marked it before they synced).
    /// </summary>
    public static void SetDone(int userId, int nodeId, bool done)
    {
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var has = Db.Query(tx, "SELECT 1 FROM CbtProgress WHERE UserID = $user AND NodeID = $node LIMIT 1", r => 1,
            ("$user", userId), ("$node", nodeId)).Count > 0;
        if (done && !has)
            Db.Execute(tx, "INSERT INTO CbtProgress (UserID, NodeID, DoneAt) VALUES ($user, $node, $at)",
                ("$user", userId), ("$node", nodeId), ("$at", DateTime.UtcNow));
        else if (!done && has)
            Db.Execute(tx, "DELETE FROM CbtProgress WHERE UserID = $user AND NodeID = $node", ("$user", userId), ("$node", nodeId));
        tx.Commit();
    }

    /// <summary>
    /// "8 of 12 done" counts (pure): the content blocks (not sections, attachments or addenda) under <paramref name="sectionId"/>
    /// (null: the whole of <paramref name="library"/>) and how many of them are in <paramref name="done"/>.
    /// </summary>
    public static (int Done, int Total) Count(IReadOnlyList<CbtNode> all, string library, int? sectionId, IReadOnlySet<int> done)
    {
        ArgumentNullException.ThrowIfNull(all);
        var byId = all.ToDictionary(n => n.Id);
        IEnumerable<CbtNode> scope = sectionId is { } id ? CbtLibrary.Subtree(all, id) : all.Where(n => n.Library == library);
        var blocks = scope.Where(n => !n.IsSection && !n.IsAttachment
                                      && (n.ParentId is null || (byId.TryGetValue(n.ParentId.Value, out var parent) && parent.IsSection))).ToList();
        return (blocks.Count(n => done.Contains(n.Id)), blocks.Count);
    }
}
