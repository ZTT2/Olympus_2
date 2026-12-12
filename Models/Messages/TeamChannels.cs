using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Records;

namespace Olympus_2.Models.Messages;

/// <summary>A staff-only team channel (MSG.07): a name, an optional site it is about, who started it, and whether it is closed.</summary>
public sealed record TeamChannel(int Id, string Name, int? SiteId, string? Purpose, string? CreatedByName, DateTime CreatedDate, bool IsClosed)
{
    public override string ToString() => Name;
}

/// <summary>
/// Team channels on the Messages page (MSG.07; table <c>TeamChannels</c>, synced, staff only: client accounts never receive it):
/// physicist-to-physicist talk beside the client conversations, about one site ("# North Clinic") or a topic ("# MR QA ideas").
/// A channel's posts are record comments on it (shared block 2, entity <see cref="Entity"/>), so @mentions ring the bell as on Boards.
/// Administrators and physicists add, rename and close channels; changes are audited (TeamChannel).
/// </summary>
public static class TeamChannels
{
    /// <summary>The record-comment and audit entity of a channel.</summary>
    public const string Entity = "TeamChannel";

    public const int MaxNameLength = 80;

    internal static void CreateTables(SqliteConnection connection) =>
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TeamChannels (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL,
                                   SiteID  INTEGER,
                                   Purpose  TEXT,
                                   CreatedByUserID  INTEGER,
                                   CreatedByName  TEXT,
                                   CreatedDate  TEXT NOT NULL,
                                   IsClosed  INTEGER NOT NULL DEFAULT 0);
                               """);

    /// <summary>Every channel, open ones first, by name; empty for a client account (and when the table is missing).</summary>
    public static IReadOnlyList<TeamChannel> All()
    {
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser)) return [];
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "TeamChannels")) return [];
        return Db.Query(connection, "SELECT ID, Name, SiteID, Purpose, CreatedByName, CreatedDate, IsClosed FROM TeamChannels ORDER BY IsClosed, Name COLLATE NOCASE, ID",
            r => new TeamChannel(r.Int(0) ?? 0, r.Str(1) ?? "Channel", r.Int(2), r.Str(3), r.Str(4), r.Date(5) ?? DateTime.MinValue, r.Bool(6) == true));
    }

    /// <summary>Adds a channel (staff only) and returns its ID. A blank or too long name, or a name another open channel has, is refused.</summary>
    public static int Add(string name, int? siteId, string? purpose, User actor, DateTime now)
    {
        ClientAccess.EnsureCanEdit(actor);
        var title = Clean(name);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TeamChannels WHERE IsClosed = 0 AND Name = $n COLLATE NOCASE", ("$n", title)) > 0)
            throw new InvalidOperationException($"There is already a channel called {title}.");
        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO TeamChannels (Name, SiteID, Purpose, CreatedByUserID, CreatedByName, CreatedDate)
                                             VALUES ($n, $s, $p, $u, $by, $d)
                                             """, ("$n", title), ("$s", siteId), ("$p", purpose.NullIfBlank()), ("$u", actor.UserId), ("$by", actor.DisplayName),
            ("$d", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Name", null, title);
        transaction.Commit();
        return id;
    }

    /// <summary>Closes or reopens a channel (staff only); a closed channel keeps its posts but takes no new ones.</summary>
    public static void SetClosed(int channelId, bool closed, User actor)
    {
        ClientAccess.EnsureCanEdit(actor);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Execute(transaction, "UPDATE TeamChannels SET IsClosed = $c WHERE ID = $id", ("$c", closed), ("$id", channelId)) == 0)
            throw new InvalidOperationException("That channel no longer exists.");
        AuditTrail.Record(transaction, Entity, Key(channelId), AuditTrail.Changed, "IsClosed", (!closed).ToString(), closed.ToString());
        transaction.Commit();
    }

    /// <summary>The channel's posts, oldest first (record comments, block 2; private notes only to their author).</summary>
    public static IReadOnlyList<RecordComment> Posts(int channelId, int? viewerId) =>
        RecordComments.Get(Entity, channelId, viewerId).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).ToList();

    /// <summary>Posts in a channel (staff only; a closed channel refuses). Returns the post.</summary>
    public static RecordComment Post(int channelId, string text, User author)
    {
        var channel = All().FirstOrDefault(c => c.Id == channelId) ?? throw new InvalidOperationException("That channel no longer exists.");
        if (channel.IsClosed) throw new InvalidOperationException("The channel is closed. Reopen it to post.");
        return RecordComments.Add(Entity, channelId, CommentKind.Comment, text, author);
    }

    private static string Clean(string name)
    {
        var title = name.NullIfBlank()?.TrimStart('#').Trim() ?? throw new ArgumentException("Give the channel a name.", nameof(name));
        if (title.Length == 0) throw new ArgumentException("Give the channel a name.", nameof(name));
        if (title.Length > MaxNameLength) throw new ArgumentException($"Keep the name under {MaxNameLength} characters.", nameof(name));
        return title;
    }

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
