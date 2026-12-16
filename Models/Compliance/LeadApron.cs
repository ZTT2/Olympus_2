using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Compliance;

/// <summary>Where one item of lead protection stands (Q42): never checked, due, current, on the reject list or retired.</summary>
public enum ApronState { NeverChecked, Due, Current, Rejected, Retired }

public sealed record ApronItem(int Id, int SiteId, string Kind, string ItemCode, string? Description, string? Location, DateTime? InService, DateTime? Retired, string? RetiredReason, string? Notes)
{
    public string KindText => LeadApron.KindText(Kind);
}

public sealed record ApronCheck(int Id, int ItemId, DateTime Date, string Kind, string Result, string? Findings, string? CheckedBy)
{
    public bool IsReject => Result == LeadApron.Reject;

    public string KindText => Kind == LeadApron.Fluoroscopic ? "Fluoroscopic check" : "Visual check";
}

/// <summary>An item with its checks and what is due: the row of the site's list (Q42).</summary>
public sealed record ApronLine(ApronItem Item, ApronCheck? LastVisual, ApronCheck? LastFluoroscopic, ApronState State, string StateText)
{
    public bool OnRejectList => State == ApronState.Rejected;
}

/// <summary>
/// A site's lead aprons, thyroid shields and gloves (Q42; tables <c>LeadApronItems</c> and <c>LeadApronChecks</c>, synced, staff only). Each item has its own code. A visual
/// check and a fluoroscopic check are each due once a year (<see cref="DueMonths"/> months); an item is on the reject list when its newest check of
/// either kind is a Reject, until a later check passes or the item is retired. Photos are <c>RecordAttachments</c> on a check. The site gets the reject
/// list as a PDF (<c>ApronRejectListPdf</c>), because the app has no page for a site's contact to read it on.
/// </summary>
public static class LeadApron
{
    public const string Visual = "Visual", Fluoroscopic = "Fluoroscopic", Pass = "Pass", Reject = "Reject";

    public const int DueMonths = 12;

    public const string ItemEntity = "LeadApronItem", CheckEntity = "LeadApronCheck", CheckTable = "LeadApronChecks";

    public static readonly IReadOnlyList<(string Key, string Text)> Kinds = [("Apron", "Lead apron"), ("ThyroidShield", "Thyroid shield"), ("Gloves", "Lead gloves"), ("Other", "Other")];

    public static string KindText(string kind) => Kinds.FirstOrDefault(k => k.Key == kind).Text ?? kind;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS LeadApronItems (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   Kind  TEXT NOT NULL,
                                   ItemCode  TEXT NOT NULL,
                                   Description  TEXT,
                                   Location  TEXT,
                                   InServiceDate  TEXT,
                                   RetiredDate  TEXT,
                                   RetiredReason  TEXT,
                                   Notes  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_LeadApronItems_Site ON LeadApronItems(SiteID);
                               CREATE TABLE IF NOT EXISTS LeadApronChecks (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   ItemID  INTEGER NOT NULL,
                                   CheckDate  TEXT NOT NULL,
                                   Kind  TEXT NOT NULL,
                                   Result  TEXT NOT NULL,
                                   Findings  TEXT,
                                   CheckedBy  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_LeadApronChecks_Item ON LeadApronChecks(ItemID, CheckDate);
                               """);
    }

    private static ApronItem ReadItem(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "Other", r.Str(3) ?? "", r.Str(4), r.Str(5), r.Date(6), r.Date(7), r.Str(8), r.Str(9));

    private static ApronCheck ReadCheck(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Date(2) ?? DateTime.MinValue, r.Str(3) ?? Visual, r.Str(4) ?? Pass, r.Str(5), r.Str(6));

    private const string ItemColumns = "ID, SiteID, Kind, ItemCode, Description, Location, InServiceDate, RetiredDate, RetiredReason, Notes";

    private const string CheckColumns = "ID, ItemID, CheckDate, Kind, Result, Findings, CheckedBy";

    /// <summary>Pure: the state of an item from its checks on <paramref name="today"/>.</summary>
    public static ApronLine Line(ApronItem item, IEnumerable<ApronCheck> checks, DateTime today)
    {
        var list = checks.OrderByDescending(c => c.Date).ThenByDescending(c => c.Id).ToList();
        var visual = list.FirstOrDefault(c => c.Kind == Visual);
        var fluoro = list.FirstOrDefault(c => c.Kind == Fluoroscopic);
        if (item.Retired is not null) return new ApronLine(item, visual, fluoro, ApronState.Retired, $"Retired {item.Retired:d MMM yyyy}");
        if (list.Count > 0 && list[0].IsReject) return new ApronLine(item, visual, fluoro, ApronState.Rejected, $"Reject, {list[0].Date:d MMM yyyy}");
        if (list.Count == 0) return new ApronLine(item, visual, fluoro, ApronState.NeverChecked, "Never checked");
        var limit = today.Date.AddMonths(-DueMonths);
        var late = new List<string>();
        if (visual is null || visual.Date.Date <= limit) late.Add("visual");
        if (fluoro is null || fluoro.Date.Date <= limit) late.Add("fluoroscopic");
        return late.Count == 0 ? new ApronLine(item, visual, fluoro, ApronState.Current, "Current")
            : new ApronLine(item, visual, fluoro, ApronState.Due, "Due: " + string.Join(" and ", late) + " check");
    }

    /// <summary>Every item of a site (retired ones last) with its state.</summary>
    public static List<ApronLine> ForSite(int siteId, DateTime today)
    {
        ClientAccess.EnsureCanEdit();
        var items = Db.Query($"SELECT {ItemColumns} FROM LeadApronItems WHERE SiteID = $s", ReadItem, ("$s", siteId));
        var checks = Db.Query($"SELECT {CheckColumns} FROM LeadApronChecks WHERE ItemID IN (SELECT ID FROM LeadApronItems WHERE SiteID = $s)", ReadCheck, ("$s", siteId))
            .ToLookup(c => c.ItemId);
        return items.Select(i => Line(i, checks[i.Id], today)).OrderBy(l => l.State == ApronState.Retired).ThenBy(l => l.Item.Kind).ThenBy(l => l.Item.ItemCode, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static List<ApronCheck> ChecksOf(int itemId)
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query($"SELECT {CheckColumns} FROM LeadApronChecks WHERE ItemID = $i ORDER BY CheckDate DESC, ID DESC", ReadCheck, ("$i", itemId));
    }

    /// <summary>The reject list of a site: the items whose newest check is a Reject.</summary>
    public static List<ApronLine> RejectList(int siteId, DateTime today) => ForSite(siteId, today).Where(l => l.OnRejectList).ToList();

    public static string? ItemProblem(string? kind, string? code) =>
        Kinds.All(k => k.Key != kind) ? "Choose the kind of item."
        : string.IsNullOrWhiteSpace(code) ? "Enter the item's code (the number on its tag)."
        : code.Trim().Length > 100 ? "Keep the code to 100 characters." : null;

    public static int SaveItem(int id, int siteId, string kind, string? code, string? description, string? location, DateTime? inService, string? notes)
    {
        ClientAccess.EnsureCanEdit();
        if (ItemProblem(kind, code) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var clash = Db.QueryFirst(transaction, "SELECT ID FROM LeadApronItems WHERE SiteID = $s AND ItemCode = $c COLLATE NOCASE AND ID <> $id", r => r.Int(0), ("$s", siteId), ("$c", code!.Trim()), ("$id", id));
        if (clash is not null) throw new InvalidOperationException($"This site already has an item with the code {code.Trim()}.");
        var parameters = new (string, object?)[] { ("$s", siteId), ("$k", kind), ("$c", code.Trim()), ("$d", description.NullIfBlank()), ("$l", location.NullIfBlank()), ("$in", inService?.ToIsoDay()), ("$n", notes.NullIfBlank()) };
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, "INSERT INTO LeadApronItems (SiteID, Kind, ItemCode, Description, Location, InServiceDate, Notes) VALUES ($s, $k, $c, $d, $l, $in, $n)", parameters);
            AuditTrail.Record(transaction, ItemEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Item", null, $"{KindText(kind)} {code.Trim()}");
        }
        else
        {
            Db.Execute(transaction, "UPDATE LeadApronItems SET Kind = $k, ItemCode = $c, Description = $d, Location = $l, InServiceDate = $in, Notes = $n WHERE ID = $id AND SiteID = $s", [.. parameters, ("$id", id)]);
            AuditTrail.Record(transaction, ItemEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Item", null, $"{KindText(kind)} {code.Trim()}");
        }

        transaction.Commit();
        return id;
    }

    /// <summary>Retires an item (it leaves the due list and the reject list) or brings it back (<paramref name="reason"/> null).</summary>
    public static void Retire(int id, DateTime? day, string? reason)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var item = Db.QueryFirst(transaction, $"SELECT {ItemColumns} FROM LeadApronItems WHERE ID = $id", ReadItem, ("$id", id));
        if (item is null) return;
        Db.Execute(transaction, "UPDATE LeadApronItems SET RetiredDate = $d, RetiredReason = $r WHERE ID = $id", ("$d", day?.ToIsoDay()), ("$r", reason.NullIfBlank()), ("$id", id));
        AuditTrail.Record(transaction, ItemEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Retired", item.Retired?.ToIsoDay(), day?.ToIsoDay());
        transaction.Commit();
    }

    public static string? CheckProblem(string? kind, string? result, DateTime? date, string? findings) =>
        kind is not (Visual or Fluoroscopic) ? "Choose a visual or a fluoroscopic check."
        : result is not (Pass or Reject) ? "Choose Pass or Reject."
        : date is null ? "Enter the day of the check."
        : date.Value.Date > DateTime.Today ? "A check can't be dated in the future."
        : result == Reject && string.IsNullOrWhiteSpace(findings) ? "Say what is wrong with a rejected item (a crack, a hole, a tear)."
        : null;

    public static int AddCheck(int itemId, string kind, string result, DateTime? date, string? findings, string? checkedBy)
    {
        ClientAccess.EnsureCanEdit();
        if (CheckProblem(kind, result, date, findings) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var item = Db.QueryFirst(transaction, $"SELECT {ItemColumns} FROM LeadApronItems WHERE ID = $id", ReadItem, ("$id", itemId)) ?? throw new InvalidOperationException("That item no longer exists.");
        if (item.Retired is not null) throw new InvalidOperationException("A retired item is not checked. Bring it back first.");
        var by = checkedBy.NullIfBlank() ?? AuditTrail.CurrentUserName;
        var id = (int)Db.Insert(transaction, "INSERT INTO LeadApronChecks (ItemID, CheckDate, Kind, Result, Findings, CheckedBy) VALUES ($i, $d, $k, $r, $f, $by)",
            ("$i", itemId), ("$d", date!.Value.ToIsoDay()), ("$k", kind), ("$r", result), ("$f", findings.NullIfBlank()), ("$by", by));
        AuditTrail.Record(transaction, CheckEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Result", null, $"{item.KindText} {item.ItemCode}: {kind} check, {result}");
        transaction.Commit();
        return id;
    }

    /// <summary>Deletes an item with its checks and photos.</summary>
    public static void DeleteItem(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var item = Db.QueryFirst(transaction, $"SELECT {ItemColumns} FROM LeadApronItems WHERE ID = $id", ReadItem, ("$id", id));
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM LeadApronChecks WHERE ItemID = $id", ("$id", id)) > 0) ClientAccess.EnsureAdministrator("Only an administrator deletes an item that has checks. Retire it instead.");
        if (item is null) return;
        RecordAttachments.DeleteFor(transaction, CheckTable, "ItemID = $id", ("$id", id));
        Db.Execute(transaction, "DELETE FROM LeadApronChecks WHERE ItemID = $id", ("$id", id));
        Db.Execute(transaction, "DELETE FROM LeadApronItems WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, ItemEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Item", $"{item.KindText} {item.ItemCode}", null);
        transaction.Commit();
    }

    /// <summary>Items on the reject list and items due across every site the account sees: counts for Needs attention.</summary>
    public static (int Rejected, int Due, int NeverChecked) Counts(IEnumerable<int> siteIds, DateTime today)
    {
        var rejected = 0; var due = 0; var never = 0;
        foreach (var site in siteIds)
            foreach (var line in ForSite(site, today))
                switch (line.State)
                {
                    case ApronState.Rejected: rejected++; break;
                    case ApronState.Due: due++; break;
                    case ApronState.NeverChecked: never++; break;
                }
        return (rejected, due, never);
    }
}
