using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// How to get into a site and work there (glossary: site access and rules, SWS.02): parking, badge or escort, PPE, MRI zone
/// rules, the best hours to call, door codes and when each room is free for testing. Every field is optional text.
/// </summary>
public sealed record SiteAccessInfo(
    int SiteId,
    string? Parking = null,
    string? Entry = null,
    string? Ppe = null,
    string? MriRules = null,
    string? ContactHours = null,
    string? DoorCodes = null,
    string? RoomHours = null)
{
    public bool IsEmpty => new[] { Parking, Entry, Ppe, MriRules, ContactHours, DoorCodes, RoomHours }.All(string.IsNullOrWhiteSpace);

    /// <summary>The filled fields as label and value, in the order the card and the briefing sheet show them.</summary>
    public IReadOnlyList<(string Label, string Value)> Lines() => new (string Label, string? Value)[]
        {
            ("Parking", Parking), ("Badge or escort", Entry), ("PPE", Ppe), ("MRI zone rules", MriRules),
            ("Best contact hours", ContactHours), ("Door codes", DoorCodes), ("Room availability", RoomHours)
        }
        .Where(l => !string.IsNullOrWhiteSpace(l.Value)).Select(l => (l.Label, l.Value!.Trim())).ToList();

    /// <summary>
    /// The room availability lines as room and window ("CT 2: after 17:00" gives ("CT 2", "after 17:00")); a line with no colon is a
    /// window for every room (room empty).
    /// </summary>
    public IReadOnlyList<(string Room, string Window)> RoomWindows() => SiteAccess.ParseRoomWindows(RoomHours);
}

/// <summary>
/// The site access and rules card's store (table <c>SiteAccess</c>, one row per site, synced with the site, staff only: door codes
/// never go to a client account). Writes are audited like a site's own fields.
/// </summary>
public static class SiteAccess
{
    private const string Entity = "Site";
    public const int MaxLength = 1000;

    private static readonly string[] Columns = { "Parking", "Entry", "Ppe", "MriRules", "ContactHours", "DoorCodes", "RoomHours" };

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS SiteAccess (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   Parking  TEXT,
                                   Entry  TEXT,
                                   Ppe  TEXT,
                                   MriRules  TEXT,
                                   ContactHours  TEXT,
                                   DoorCodes  TEXT,
                                   RoomHours  TEXT,
                                   ModifiedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_SiteAccess_Site ON SiteAccess(SiteID);
                               """);
    }

    /// <summary>The site's access and rules (empty when none were entered).</summary>
    public static SiteAccessInfo For(int siteId)
    {
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "SiteAccess")) return new SiteAccessInfo(siteId);
        return Db.QueryFirst(connection, $"SELECT SiteID, {string.Join(", ", Columns)} FROM SiteAccess WHERE SiteID = $s ORDER BY ModifiedDate DESC, ID DESC",
            Read, ("$s", siteId)) ?? new SiteAccessInfo(siteId);
    }

    private static SiteAccessInfo Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Str(1), r.Str(2), r.Str(3), r.Str(4), r.Str(5), r.Str(6), r.Str(7));

    private static string?[] Values(SiteAccessInfo a) => new[] { a.Parking, a.Entry, a.Ppe, a.MriRules, a.ContactHours, a.DoorCodes, a.RoomHours };

    /// <summary>Why the access card can't be saved, or null.</summary>
    public static string? Problem(SiteAccessInfo access) =>
        Values(access).Any(v => v is { Length: > MaxLength }) ? $"A field is too long ({MaxLength} characters at most)." : null;

    /// <summary>Saves the site's access and rules (every field empty removes the row). Staff only; audited.</summary>
    public static void Save(SiteAccessInfo access)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(access) is { } problem) throw new ArgumentException(problem, nameof(access));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (!Db.Query(transaction, "SELECT 1 FROM Sites WHERE ID = $s", _ => true, ("$s", access.SiteId)).Any())
            throw new InvalidOperationException("That site no longer exists.");
        // The newest row is the card (natural key SiteID); it is updated in place so it keeps its sync Uid and an old door code
        // never stays live beside the new one. An older second row (left by sync) is deleted.
        var rows = Db.Query(transaction, $"SELECT ID, SiteID, {string.Join(", ", Columns)} FROM SiteAccess WHERE SiteID = $s ORDER BY ModifiedDate DESC, ID DESC",
            r => (Id: r.Int(0) ?? 0, Info: new SiteAccessInfo(r.Int(1) ?? 0, r.Str(2), r.Str(3), r.Str(4), r.Str(5), r.Str(6), r.Str(7), r.Str(8))),
            ("$s", access.SiteId));
        var before = rows.Count > 0 ? rows[0].Info : new SiteAccessInfo(access.SiteId);
        var values = Values(access).Select(v => v.NullIfBlank()).ToArray();
        var keep = access.IsEmpty || rows.Count == 0 ? (int?)null : rows[0].Id;
        foreach (var row in rows.Where(r => r.Id != keep))
            Db.Execute(transaction, "DELETE FROM SiteAccess WHERE ID = $id", ("$id", row.Id));
        if (!access.IsEmpty && !Values(before).Select(v => v.NullIfBlank()).SequenceEqual(values))
        {
            var parameters = Columns.Select((c, i) => ("$" + c, (object?)values[i]))
                .Append(("$s", access.SiteId)).Append(("$id", keep)).Append(("$now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture))).ToArray();
            Db.Execute(transaction, keep is null
                    ? $"INSERT INTO SiteAccess (SiteID, {string.Join(", ", Columns)}, ModifiedDate) VALUES ($s, {string.Join(", ", Columns.Select(c => "$" + c))}, $now)"
                    : $"UPDATE SiteAccess SET {string.Join(", ", Columns.Select(c => $"{c} = ${c}"))}, ModifiedDate = $now WHERE ID = $id",
                parameters);
        }

        var old = Values(before);
        // Door codes are audited as changed, never with their text.
        AuditTrail.RecordChanges(transaction, Entity, access.SiteId.ToString(CultureInfo.InvariantCulture),
            Columns.Select((c, i) => c == "DoorCodes"
                    ? ("Access" + c, old[i].NullIfBlank() is null ? null : "(set)", values[i] is null ? null : old[i].NullIfBlank() == values[i] ? "(set)" : "(changed)")
                    : ("Access" + c, old[i].NullIfBlank(), values[i]))
                .ToArray());
        transaction.Commit();
    }

    /// <summary>Removes a site's access card inside the caller's transaction (the site is being deleted).</summary>
    public static void DeleteForSite(SqliteTransaction transaction, int siteId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'SiteAccess'") > 0)
            Db.Execute(transaction, "DELETE FROM SiteAccess WHERE SiteID = $s", ("$s", siteId));
    }

    /// <summary>Reads "CT 2: after 17:00" lines (one per room); a line without a colon applies to every room.</summary>
    public static IReadOnlyList<(string Room, string Window)> ParseRoomWindows(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<(string, string)>();
        var result = new List<(string, string)>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var colon = line.IndexOf(':');
            // "08:00-12:00" alone is a time, not "room: window": a colon between two digits is part of the time.
            while (colon > 0 && colon < line.Length - 1 && char.IsDigit(line[colon - 1]) && char.IsDigit(line[colon + 1]))
                colon = line.IndexOf(':', colon + 1);
            result.Add(colon > 0 ? (line[..colon].Trim(), line[(colon + 1)..].Trim()) : (string.Empty, line));
        }

        return result;
    }

    /// <summary>The window that applies to <paramref name="room"/>: its own line, else a line for every room, else null.</summary>
    public static string? WindowFor(IReadOnlyList<(string Room, string Window)> windows, string? room)
    {
        var key = room.Norm();
        foreach (var (r, w) in windows)
            if (r.Length > 0 && r.Norm() == key) return w;
        return windows.FirstOrDefault(w => w.Room.Length == 0).Window;
    }
}
