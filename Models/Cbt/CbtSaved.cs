using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Cbt;

/// <summary>
/// An account's saved CBT items (CBT.08; glossary: My Saved): table <c>CbtSaved</c>, one row per account and item it starred. The
/// CBT start page shows them as My Saved beside Recently viewed. Synced (staff only, like <c>CbtProgress</c>), written only for the
/// signed-in account, never audited (a reading mark). Deleted with its item (<see cref="CbtLibrary.Delete"/>).
/// </summary>
public static class CbtSaved
{
    public static void CreateTables(SqliteConnection connection) =>
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS CbtSaved (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UserID  INTEGER NOT NULL,
                                   NodeID  INTEGER NOT NULL,
                                   SavedAt  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_CbtSaved_User ON CbtSaved(UserID, NodeID);
                               CREATE INDEX IF NOT EXISTS IX_CbtSaved_Node ON CbtSaved(NodeID);
                               """);

    /// <summary>The items <paramref name="userId"/> saved, newest first.</summary>
    public static List<int> SavedBy(int userId) =>
        Db.Query("SELECT NodeID FROM CbtSaved WHERE UserID = $user GROUP BY NodeID ORDER BY MAX(SavedAt) DESC", r => r.GetInt32(0), ("$user", userId));

    /// <summary>The signed-in account's saved items, newest first; none when no one is signed in or there is no table.</summary>
    public static List<int> SavedByCurrentUserIfAny()
    {
        if (GlobalConfig.currentUser?.UserId is not { } id) return new List<int>();
        try
        {
            return SavedBy(id);
        }
        catch (SqliteException)
        {
            return new List<int>();
        }
    }

    /// <summary>
    /// Saves (or un-saves) <paramref name="nodeId"/> for <paramref name="userId"/>, which must be the signed-in account (the sync
    /// service takes an account's own rows only, D321); saving twice keeps one row.
    /// </summary>
    public static void SetSaved(int userId, int nodeId, bool saved)
    {
        if (GlobalConfig.currentUser?.UserId != userId)
            throw new UnauthorizedAccessException("My Saved can be changed only for the signed-in account.");
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var has = Db.Query(tx, "SELECT 1 FROM CbtSaved WHERE UserID = $user AND NodeID = $node LIMIT 1", r => 1,
            ("$user", userId), ("$node", nodeId)).Count > 0;
        if (saved && !has)
            Db.Execute(tx, "INSERT INTO CbtSaved (UserID, NodeID, SavedAt) VALUES ($user, $node, $at)",
                ("$user", userId), ("$node", nodeId), ("$at", DateTime.UtcNow));
        else if (!saved && has)
            Db.Execute(tx, "DELETE FROM CbtSaved WHERE UserID = $user AND NodeID = $node", ("$user", userId), ("$node", nodeId));
        tx.Commit();
    }
}
