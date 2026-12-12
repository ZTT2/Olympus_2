using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Cbt;

/// <summary>An earlier version of a CBT text: its text and format as they were before <see cref="SavedBy"/> changed them.</summary>
public sealed record CbtTextVersion(int Id, int NodeId, string? Body, string? Format, string? SavedBy, DateTime? SavedAt)
{
    public bool IsTypst => CbtFormats.IsTypst(Format);

    /// <summary>"Replaced by J. Lee on 2 Dec 2026 14:05".</summary>
    public string SavedAtText => SavedAt is { } at ? at.ToLocalTime().ToString("d MMM yyyy HH:mm", CultureInfo.CurrentCulture) : "Unknown time";

    public string Byline =>
        $"Replaced{(string.IsNullOrWhiteSpace(SavedBy) ? "" : " by " + SavedBy)}{(SavedAt is { } at ? " on " + at.ToLocalTime().ToString("d MMM yyyy HH:mm", CultureInfo.CurrentCulture) : "")}";
}

/// <summary>
/// The version history of CBT texts (CBT.10; glossary: CBT text version): table <c>CbtTextVersions</c>. Each save that changes a text's
/// words or format keeps the text as it was, with who replaced it and when; Restore saves an old version as the text again (so the
/// version it replaces is kept too). Synced (staff only) and deleted with the text. The newest <see cref="MaxVersions"/> are kept.
/// </summary>
public static class CbtTextVersions
{
    /// <summary>The most versions kept per text.</summary>
    public const int MaxVersions = 50;

    public static void CreateTables(SqliteConnection connection) =>
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS CbtTextVersions (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   NodeID  INTEGER NOT NULL,
                                   Body  TEXT,
                                   Format  TEXT,
                                   SavedBy  TEXT,
                                   SavedAt  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_CbtTextVersions_Node ON CbtTextVersions(NodeID, SavedAt);
                               """);

    /// <summary>Keeps <paramref name="before"/>'s text as a version, inside the caller's write (the text's update).</summary>
    internal static void Keep(SqliteTransaction transaction, CbtNode before, string? by)
    {
        Db.Execute(transaction, "INSERT INTO CbtTextVersions (NodeID, Body, Format, SavedBy, SavedAt) VALUES ($node, $body, $format, $by, $at)",
            ("$node", before.Id), ("$body", before.Body), ("$format", before.Format), ("$by", by),
            ("$at", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)));
        Db.Execute(transaction, """
                                DELETE FROM CbtTextVersions WHERE NodeID = $node AND ID NOT IN
                                    (SELECT ID FROM CbtTextVersions WHERE NodeID = $node ORDER BY SavedAt DESC, ID DESC LIMIT $max)
                                """, ("$node", before.Id), ("$max", MaxVersions));
    }

    /// <summary>A text's earlier versions, newest first.</summary>
    public static List<CbtTextVersion> Of(int nodeId) =>
        Db.Query("SELECT ID, NodeID, Body, Format, SavedBy, SavedAt FROM CbtTextVersions WHERE NodeID = $node ORDER BY SavedAt DESC, ID DESC",
            r => new CbtTextVersion(r.GetInt32(0), r.GetInt32(1), r.Str(2), r.Str(3), r.Str(4), r.Date(5)), ("$node", nodeId));

    /// <summary>
    /// Saves version <paramref name="versionId"/>'s text and format as its text again (administrators and physicists); the text it
    /// replaces becomes a version. Returns the text as saved.
    /// </summary>
    public static CbtNode Restore(int versionId)
    {
        ClientAccess.EnsureCanEdit();
        var version = Db.QueryFirst("SELECT ID, NodeID, Body, Format, SavedBy, SavedAt FROM CbtTextVersions WHERE ID = $id",
                          r => new CbtTextVersion(r.GetInt32(0), r.GetInt32(1), r.Str(2), r.Str(3), r.Str(4), r.Date(5)), ("$id", versionId))
                      ?? throw new ArgumentException("This version no longer exists. Another computer may have removed it.");
        var current = CbtLibrary.Get(version.NodeId) ?? throw new ArgumentException("This text no longer exists. Another computer may have deleted it.");
        CbtLibrary.Update(current with { Body = version.Body, Format = version.Format });
        return CbtLibrary.Get(version.NodeId)!;
    }

    /// <summary>Deletes a text's versions inside the caller's delete.</summary>
    internal static void DeleteFor(SqliteTransaction transaction, int nodeId) =>
        Db.Execute(transaction, "DELETE FROM CbtTextVersions WHERE NodeID = $node", ("$node", nodeId));
}
