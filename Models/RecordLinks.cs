using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>What a record link (glossary: QR label) opens: a unit or a test instrument.</summary>
public enum RecordLinkKind
{
    Unit,
    Instrument,

    /// <summary>A signed test report's QR code (RPT.04): the test session and its verification code.</summary>
    Report,

    /// <summary>A site (SHL.06, Copy Link in the header): opens it in Site Workspace.</summary>
    Site
}

/// <summary>A record link read from a QR label: <c>olympus://unit/&lt;uid&gt;</c> or <c>olympus://instrument/&lt;uid&gt;</c>.</summary>
public sealed record RecordLink(RecordLinkKind Kind, string Uid, string? Code = null)
{
    public string Text => Code is null ? RecordLinks.Format(Kind, Uid) : RecordLinks.ReportLink(Uid, Code);
}

/// <summary>One label of a QR label sheet: the record link in the QR code, then the record's name, where it is and its serial number.</summary>
public sealed record RecordLabel(string Link, string Title, string Place, string? SerialNumber);

/// <summary>
/// Record links (glossary: QR label): the text of a unit's or instrument's QR label, made from the record's sync Uid (the same on
/// every installation, unlike its local ID). A USB barcode scanner types the text and Enter into the search box (Ctrl+K), which
/// opens the record. The <c>olympus:</c> scheme is only read inside Olympus; nothing registers it with the operating system.
/// </summary>
public static class RecordLinks
{
    public const string Scheme = "olympus";

    private const string Prefix = Scheme + "://";

    public static string Format(RecordLinkKind kind, string uid) =>
        $"{Prefix}{kind switch { RecordLinkKind.Unit => "unit", RecordLinkKind.Report => "report", RecordLinkKind.Site => "site", _ => "instrument" }}/{uid}";

    /// <summary>The QR code text of a signed test report (RPT.04): <c>olympus://report/&lt;session uid&gt;/&lt;verification code&gt;</c>.</summary>
    public static string ReportLink(string sessionUid, string code) => $"{Prefix}report/{sessionUid}/{code}";

    /// <summary>Reads a record link (any letter case, spaces around it ignored); null for any other text.</summary>
    public static RecordLink? Parse(string? text)
    {
        var t = text?.Trim();
        if (t is null || !t.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var parts = t[Prefix.Length..].TrimEnd('/').Split('/');
        static bool Safe(string s) => s.Length > 0 && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
        if (parts is ["report", var sessionUid, var code] && Safe(sessionUid) && Safe(code))
            return new RecordLink(RecordLinkKind.Report, sessionUid.ToLowerInvariant(), code.ToUpperInvariant());
        if (parts is [var reportKind, var reportUid] && reportKind.Equals("report", StringComparison.OrdinalIgnoreCase) && Safe(reportUid))
            return new RecordLink(RecordLinkKind.Report, reportUid.ToLowerInvariant());
        if (parts is not [var kind, var uid] || uid.Length == 0 || !uid.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) return null;
        if (kind.Equals("unit", StringComparison.OrdinalIgnoreCase)) return new RecordLink(RecordLinkKind.Unit, uid.ToLowerInvariant());
        if (kind.Equals("instrument", StringComparison.OrdinalIgnoreCase)) return new RecordLink(RecordLinkKind.Instrument, uid.ToLowerInvariant());
        if (kind.Equals("site", StringComparison.OrdinalIgnoreCase)) return new RecordLink(RecordLinkKind.Site, uid.ToLowerInvariant());
        return null;
    }

    /// <summary>The Uids of these rows of <paramref name="table"/> (Units or TestInstruments), by ID; a row without one is left out.</summary>
    private static Dictionary<int, string> Uids(string table, IEnumerable<int> ids)
    {
        var wanted = ids.ToHashSet();
        if (wanted.Count == 0) return new Dictionary<int, string>();
        return Db.Query($"SELECT ID, Uid FROM {table} WHERE Uid IS NOT NULL", r => (Id: r.GetInt32(0), Uid: r.Str(1) ?? ""))
            .Where(x => wanted.Contains(x.Id) && x.Uid.Length > 0)
            .ToDictionary(x => x.Id, x => x.Uid);
    }

    /// <summary>The labels of these units, in the order given (a unit without a Uid is left out).</summary>
    public static List<RecordLabel> UnitLabels(IReadOnlyList<Units> units)
    {
        var uids = Uids("Units", units.Where(u => u.id is not null).Select(u => u.id!.Value));
        var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name);
        return units
            .Where(u => u.id is { } id && uids.ContainsKey(id))
            .Select(u => new RecordLabel(Format(RecordLinkKind.Unit, uids[u.id!.Value]), $"{Units.MakeModelLabel(u)} · {u.Modality}",
                string.Join(" · ", new[] { u.SiteID is { } s && sites.TryGetValue(s, out var n) ? n : null, Prefixed("Room ", u.Room) }
                    .Where(x => !string.IsNullOrWhiteSpace(x))),
                u.SerialNumber.NullIfBlank()))
            .ToList();
    }

    /// <summary>The labels of these test instruments, in the order given (one without a Uid is left out).</summary>
    public static List<RecordLabel> InstrumentLabels(IReadOnlyList<TestInstrument> instruments)
    {
        var uids = Uids("TestInstruments", instruments.Where(i => i.Id is not null).Select(i => i.Id!.Value));
        return instruments
            .Where(i => i.Id is { } id && uids.ContainsKey(id))
            .Select(i => new RecordLabel(Format(RecordLinkKind.Instrument, uids[i.Id!.Value]), i.Name,
                string.Join(" · ", new[] { "Test equipment", i.MakeModel }.Where(x => !string.IsNullOrWhiteSpace(x))),
                i.SerialNumber.NullIfBlank()))
            .ToList();
    }

    /// <summary>
    /// The search result a scanned record link opens, for this account, or null when no record it may see has that Uid: a unit
    /// (opened like any unit result) at a site the account sees; an instrument (Test Equipment, physicists and administrators) as
    /// the action Open … in Test Equipment.
    /// </summary>
    public static SearchHit? Resolve(RecordLink link, User? user)
    {
        if (link.Kind == RecordLinkKind.Unit)
        {
            var found = Db.Query("SELECT ID, SiteID FROM Units WHERE lower(Uid) = $u", r => (Id: r.GetInt32(0), SiteId: r.Int(1)), ("$u", link.Uid));
            if (found is not [var row]) return null;
            var visible = ClientAccess.VisibleSiteIds(user);
            if (visible is not null && (row.SiteId is not { } siteId || !visible.Contains(siteId))) return null;
            if (EquipmentManager.GetUnit(row.Id) is not { } unit || !ClientAccess.InArea(user, unit.Modality)) return null;
            var site = row.SiteId is { } sid ? EquipmentManager.GetSite(sid)?.Name : null;
            return new SearchHit(SearchHit.Unit, $"{Units.MakeModelLabel(unit)} · {unit.Modality}",
                string.Join(" · ", new[] { site, Prefixed("S/N ", unit.SerialNumber), Prefixed("Room ", unit.Room) }.Where(x => !string.IsNullOrWhiteSpace(x))),
                row.Id, row.SiteId, row.Id);
        }

        if (link.Kind == RecordLinkKind.Report) return ResolveReport(link, user);
        if (link.Kind == RecordLinkKind.Site) return ResolveSite(link, user);

        if (user?.CanUsePhysicistApplications != true) return null;
        var ids = Db.Query("SELECT ID FROM TestInstruments WHERE lower(Uid) = $u", r => r.GetInt32(0), ("$u", link.Uid));
        if (ids is not [var instrumentId] || InstrumentManager.GetInstrument(instrumentId) is not { } instrument) return null;
        return new SearchHit(SearchHit.ActionKind, $"Open {instrument.Name} in Test Equipment",
            string.Join(" · ", new[] { instrument.MakeModel, Prefixed("S/N ", instrument.SerialNumber) }.Where(x => !string.IsNullOrWhiteSpace(x))),
            instrumentId)
        {
            Action = new SearchAction(SearchActionKind.OpenInstrument, InstrumentId: instrumentId)
        };
    }

    /// <summary>
    /// A scanned report QR code (RPT.04): the unit of the test session, when the account may see its site, with a subtitle that says
    /// whether the printed verification code matches the stored, signed session ("Signed report verified" or "does not match").
    /// </summary>
    private static SearchHit? ResolveReport(RecordLink link, User? user)
    {
        var found = Db.Query("SELECT ID FROM TestSessions WHERE lower(Uid) = $u", r => r.GetInt32(0), ("$u", link.Uid));
        if (found is not [var sessionId] || TestManager.GetSession(sessionId) is not { } session) return null;
        if (EquipmentManager.GetUnit(session.UnitId) is not { } unit || !ClientAccess.InArea(user, unit.Modality)) return null;
        var visible = ClientAccess.VisibleSiteIds(user);
        if (visible is not null && (unit.SiteID is not { } siteId || !visible.Contains(siteId))) return null;
        // A client sees only signed reports, as in the Client Report Viewer.
        if (visible is not null && !session.IsSigned) return null;
        var verdict = !session.IsSigned ? "Not signed"
            : link.Code is null ? "Signed report"
            : Reporting.ReportVerification.Matches(session, link.Code) ? "Signed report verified: the code matches"
            : "The code does not match this signed report";
        var site = unit.SiteID is { } sid ? EquipmentManager.GetSite(sid)?.Name : null;
        return new SearchHit(SearchHit.Unit, $"{session.TestType} {session.TestDate.ToIsoDay()} · {Units.MakeModelLabel(unit)}",
            string.Join(" · ", new[] { verdict, site, Prefixed("S/N ", unit.SerialNumber) }.Where(x => !string.IsNullOrWhiteSpace(x))),
            unit.id ?? 0, unit.SiteID, unit.id);
    }

    /// <summary>A site link (SHL.06): the site, opened like any site result, when the account sees it.</summary>
    private static SearchHit? ResolveSite(RecordLink link, User? user)
    {
        var found = Db.Query("SELECT ID FROM Sites WHERE lower(Uid) = $u", r => r.GetInt32(0), ("$u", link.Uid));
        if (found is not [var siteId]) return null;
        var visible = ClientAccess.VisibleSiteIds(user);
        if (visible is not null && !visible.Contains(siteId)) return null;
        if (EquipmentManager.GetSite(siteId) is not { } site) return null;
        return new SearchHit(SearchHit.Site, site.Name ?? "Site",
            string.Join(" · ", new[] { site.FacilityName, site.City }.Where(x => !string.IsNullOrWhiteSpace(x))), siteId, siteId);
    }

    /// <summary>
    /// The link of the site or unit on screen (SHL.06, Copy Link in the header), or null when the record has no Uid yet: a unit's
    /// link when <paramref name="unitId"/> is set, else the site's.
    /// </summary>
    public static string? LinkFor(int siteId, int? unitId)
    {
        var (table, id, kind) = unitId is { } u ? ("Units", u, RecordLinkKind.Unit) : ("Sites", siteId, RecordLinkKind.Site);
        return Uids(table, [id]).TryGetValue(id, out var uid) ? Format(kind, uid) : null;
    }

    private static string? Prefixed(string prefix, string? s) => string.IsNullOrWhiteSpace(s) ? null : prefix + s.Trim();
}
