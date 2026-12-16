using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>Which picture a site group has now: another <see cref="Number"/> means another picture.</summary>
public readonly record struct SiteGroupImageStamp(int RowId, string Number);

/// <summary>A new picture for a site group, or none any more (<see cref="Png"/> null).</summary>
public sealed record SiteGroupImageChange(byte[]? Png);

/// <summary>
/// The pictures of the site groups (D378; table <c>SiteGroupImages</c>, one row per group, the small PNG in the row). Apart from the group, so a
/// rename on one computer and a picture set on another both stay and no list of groups reads the pictures. Staff only, like the groups. Two
/// computers can each add a row for one group; the newest counts until sync leaves one.
/// </summary>
public static class SiteGroupImages
{
    public const string PictureSet = "Picture set";
    public const string PictureRemoved = "Picture removed";

    /// <summary>A picture was set or removed on this computer. Any thread.</summary>
    public static event Action? Changed;

    internal static void RaiseChanged() => Changed?.Invoke();

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS SiteGroupImages (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   HealthSystemID  INTEGER NOT NULL,
                                   Image  BLOB NOT NULL,
                                   ModifiedDate  TEXT,
                                   ModifiedBy  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_SiteGroupImages_Group ON SiteGroupImages(HealthSystemID);
                               """);
    }

    private static bool MayRead => GlobalConfig.currentUser is not { CanUsePhysicistApplications: false };

    /// <summary>The groups that have a picture, by <see cref="HealthSystemNode.Key"/>; the pictures are not read. None for an account that is not staff.</summary>
    public static IReadOnlyDictionary<string, SiteGroupImageStamp> Stamps()
    {
        if (!MayRead) return new Dictionary<string, SiteGroupImageStamp>();
        return Db.Query("""
                        SELECT g.Uid, g.ID, i.ID, i.ModifiedDate, length(i.Image) FROM SiteGroupImages i JOIN HealthSystems g ON g.ID = i.HealthSystemID
                        ORDER BY i.ModifiedDate DESC, i.ID DESC
                        """, r => (Key: r.Str(0) is { Length: > 0 } uid ? uid : "#" + r.GetInt32(1), Stamp: new SiteGroupImageStamp(r.GetInt32(2), $"{r.Str(3)}/{r.Int(4)}")))
            .DistinctBy(i => i.Key).ToDictionary(i => i.Key, i => i.Stamp);
    }

    /// <summary>The PNG of one row of <see cref="Stamps"/>; null when it is gone. It may come from another computer: check it before it is decoded.</summary>
    public static byte[]? Read(int rowId) =>
        !MayRead ? null : Db.Query("SELECT Image FROM SiteGroupImages WHERE ID = $id", r => r.GetValue(0) as byte[], ("$id", rowId)).FirstOrDefault();

    /// <summary>The PNG of a group; null for none.</summary>
    public static byte[]? Of(int groupId) =>
        !MayRead ? null : Db.Query("SELECT Image FROM SiteGroupImages WHERE HealthSystemID = $g ORDER BY ModifiedDate DESC, ID DESC LIMIT 1", r => r.GetValue(0) as byte[], ("$g", groupId)).FirstOrDefault();

    /// <summary>Gives a group a picture (made by <c>Services/Imaging/SiteGroupPicture</c>) or takes it away (null).</summary>
    public static void Set(int groupId, byte[]? png)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Write(transaction, groupId, HealthSystems.NameOf(transaction, groupId) ?? throw new InvalidOperationException("This site group no longer exists."), png);
        transaction.Commit();
        RaiseChanged();
    }

    internal static void Write(SqliteTransaction transaction, int groupId, string groupName, byte[]? png)
    {
        if (png is not null && SiteGroupImageRules.Problem(png) is { } problem) throw new ArgumentException(problem);
        var rows = Db.Query(transaction, "SELECT ID, Image FROM SiteGroupImages WHERE HealthSystemID = $g ORDER BY ModifiedDate DESC, ID DESC", r => (Id: r.GetInt32(0), Png: r.GetValue(1) as byte[]), ("$g", groupId));
        if (png is null ? rows.Count == 0 : rows is [var same, ..] && same.Png is { } now && now.AsSpan().SequenceEqual(png)) return;   // nothing to send
        foreach (var row in png is null ? rows : rows.Skip(1)) Db.Execute(transaction, "DELETE FROM SiteGroupImages WHERE ID = $id", ("$id", row.Id));
        if (png is not null && rows.Count == 0 && RemovedUid(transaction, groupId) is { } uid)
            Db.Execute(transaction, "INSERT INTO SiteGroupImages (HealthSystemID, Image, ModifiedDate, ModifiedBy, Uid) VALUES ($g, $p, $at, $by, $u)",
                ("$g", groupId), ("$p", png), ("$at", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)), ("$by", AuditTrail.CurrentUserName), ("$u", uid));
        else if (png is not null)
            Db.Execute(transaction, rows.Count == 0 ? "INSERT INTO SiteGroupImages (HealthSystemID, Image, ModifiedDate, ModifiedBy) VALUES ($g, $p, $at, $by)"
                    : "UPDATE SiteGroupImages SET Image = $p, ModifiedDate = $at, ModifiedBy = $by WHERE ID = $id",
                ("$g", groupId), ("$p", png), ("$at", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)), ("$by", AuditTrail.CurrentUserName), ("$id", rows.FirstOrDefault().Id));
        AuditTrail.Record(transaction, HealthSystems.Entity, groupId.ToString(CultureInfo.InvariantCulture), png is null ? PictureRemoved : PictureSet, "Name", null, groupName);
    }

    /// <summary>
    /// The Uid of a picture of this group that was removed here, when the sync service has not heard of it yet: the next picture takes that Uid, so it
    /// goes out as the next version of the same row. Under another Uid the service would hold two rows for one group.
    /// </summary>
    private static string? RemovedUid(SqliteTransaction transaction, int groupId) =>
        !Db.TableExists(transaction.Connection!, "SyncDeleteMarkers") ? null
            : Db.Query(transaction, """
                                    SELECT m.RowUid FROM SyncDeleteMarkers m JOIN HealthSystems g ON g.Uid = m.ParentUid
                                    WHERE m.TableName = 'SiteGroupImages' AND m.PushedSeq IS NULL AND g.ID = $g ORDER BY m.DeletedAt DESC LIMIT 1
                                    """, r => r.Str(0), ("$g", groupId)).FirstOrDefault();

    internal static void DeleteWithGroup(SqliteTransaction transaction, int groupId) =>
        Db.Execute(transaction, "DELETE FROM SiteGroupImages WHERE HealthSystemID = $g", ("$g", groupId));
}
