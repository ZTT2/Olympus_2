using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Lists;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

// Schedule this list (Q80): a list shown on a page is scheduled by its name; each run reads the rows again from the data.
public static partial class ExportSchedules
{
    /// <summary>The line shown for a list with patient data.</summary>
    public const string PatientDataRefusal = "Lists with patient data cannot be scheduled.";

    private static readonly string[] PatientWords = ["patient", "dose", "stud", "exposure", "exam", "protocol", "image"];

    /// <summary>True for a list whose title says it holds patient or dose data.</summary>
    public static bool HasPatientData(string title) => PatientWords.Any(w => title.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>The export that reads the list called <paramref name="title"/> from the data, or null when no export does (that list has no entry yet).</summary>
    public static ExportSource? SourceForTitle(string title)
    {
        var t = title.Trim();
        if (t.Equals("Sites", StringComparison.OrdinalIgnoreCase)) return ExportSource.Sites;
        if (t.Equals("Equipment Register", StringComparison.OrdinalIgnoreCase)) return ExportSource.EquipmentRegister;
        if (t.StartsWith("Test equipment", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Calibration", StringComparison.OrdinalIgnoreCase)) return ExportSource.CalibrationDue;
        if (t.StartsWith("QC status", StringComparison.OrdinalIgnoreCase)) return ExportSource.QcStatus;
        if (t.StartsWith("Billing", StringComparison.OrdinalIgnoreCase)) return ExportSource.Billing;
        if (t.StartsWith("Mileage", StringComparison.OrdinalIgnoreCase)) return ExportSource.Mileage;
        if (t.Equals("Units", StringComparison.OrdinalIgnoreCase)) return ExportSource.Units;
        if (t.Equals("Follow-ups", StringComparison.OrdinalIgnoreCase) || t.Equals("Open follow-ups", StringComparison.OrdinalIgnoreCase)) return ExportSource.OpenFollowUps;
        if (t.StartsWith("Test schedule", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Tests due", StringComparison.OrdinalIgnoreCase) || t.Equals("Due", StringComparison.OrdinalIgnoreCase)) return ExportSource.DueTests;
        return null;
    }

    /// <summary>Why <paramref name="userId"/> may not run <paramref name="source"/> now, or null. The export runs with that account's rights.</summary>
    public static string? AccessProblem(int userId, ExportSource source)
    {
        var user = GlobalConfig.currentUser;
        if (user is null || user.UserId != userId) return "this account is not the one signed in.";
        if (!user.CanSignIn(DateTime.Today)) return "this account is not active.";
        if (!user.CanUsePhysicistApplications) return "this account no longer has the right to this list.";
        if (source is ExportSource.Billing && !Permissions.Has(user, Permission.ExportBilling)) return "this account no longer has the right to export billing.";
        if (source is ExportSource.CalibrationDue or ExportSource.QcStatus or ExportSource.Sites && ClientAccess.IsClient(user)) return "this account no longer has the right to this list.";
        return null;
    }

    /// <summary>The rows of the list, filtered and sorted as when it was scheduled (words only; the rows themselves are fresh).</summary>
    public static ListSnapshot Refine(ListSnapshot list, ExportSchedule schedule)
    {
        IEnumerable<IReadOnlyList<string>> rows = list.Rows;
        if (!string.IsNullOrWhiteSpace(schedule.Search))
            rows = rows.Where(r => r.Any(c => c.Contains(schedule.Search, StringComparison.CurrentCultureIgnoreCase)));
        foreach (var filter in schedule.ColumnFilters)
        {
            var at = filter.IndexOf(": ", StringComparison.Ordinal);
            if (at <= 0) continue;
            var column = list.Headers.ToList().FindIndex(h => string.Equals(h, filter[..at], StringComparison.OrdinalIgnoreCase));
            if (column < 0) continue;
            var kept = filter[(at + 2)..].Split(", ", StringSplitOptions.RemoveEmptyEntries);
            rows = rows.Where(r => column < r.Count && kept.Contains(r[column], StringComparer.CurrentCultureIgnoreCase));
        }

        IOrderedEnumerable<IReadOnlyList<string>>? ordered = null;
        foreach (var level in schedule.Sort)
        {
            var bar = level.LastIndexOf('|');
            if (bar <= 0) continue;
            var column = list.Headers.ToList().FindIndex(h => string.Equals(h, level[..bar], StringComparison.OrdinalIgnoreCase));
            if (column < 0) continue;
            var descending = level[(bar + 1)..] == "desc";
            Func<IReadOnlyList<string>, string> key = r => column < r.Count ? r[column] : "";
            var comparer = Comparer<string>.Create((a, b) => ListStatistics.TryParse(a, out var x) && ListStatistics.TryParse(b, out var y)
                ? x.CompareTo(y) : string.Compare(a, b, StringComparison.CurrentCultureIgnoreCase));
            ordered = ordered is null ? (descending ? rows.OrderByDescending(key, comparer) : rows.OrderBy(key, comparer))
                : (descending ? ordered.ThenByDescending(key, comparer) : ordered.ThenBy(key, comparer));
        }

        return new ListSnapshot(list.Title, list.Headers, (ordered ?? rows).ToList());
    }

    /// <summary>"Search: MRI" or the word after it.</summary>
    private static string? SearchOf(ListSnapshot list) =>
        list.Filters.FirstOrDefault(f => f.StartsWith("Search: ", StringComparison.OrdinalIgnoreCase)) is { } s ? s["Search: ".Length..] : null;

    /// <summary>
    /// A schedule for the list as shown (Ctrl+Shift+E, or "Schedule this list…"): its filters and sort as words, to the account's own address,
    /// monthly on the first Monday at 08:00. Nothing is saved: the dialog does that when the user presses Save. Returns the problem when the list
    /// cannot be scheduled (patient data, no export reads it, a client account), else null.
    /// </summary>
    public static string? DraftFromList(ListSnapshot list, User? user, out ExportSchedule? draft)
    {
        draft = null;
        if (user is null || ClientAccess.IsClient(user) || !user.CanUsePhysicistApplications) return "Sign in with a staff account to schedule a list.";
        if (HasPatientData(list.Title)) return PatientDataRefusal;
        if (SourceForTitle(list.Title) is not { } source) return $"\"{list.Title}\" cannot be scheduled yet. Billing, mileage, sites, units, the equipment register, follow-ups, tests due, QC status and test equipment can.";
        draft = new ExportSchedule { Source = source, ListName = list.Title, Search = SearchOf(list) };
        if (user.EMail?.Trim() is { Length: > 0 } address) draft.Recipients.Add(address);
        draft.ColumnFilters.AddRange(list.Filters.Where(f => !f.StartsWith("Search: ", StringComparison.OrdinalIgnoreCase)));
        draft.Sort.AddRange(list.Sort.Select(s => $"{s.Column}|{(s.Descending ? "desc" : "asc")}"));
        return null;
    }

    private static ListSnapshot UnitsList()
    {
        var sites = EquipmentManager.GetSites().ToDictionary(s => s.SiteID ?? 0, s => s.Name ?? "");
        var rows = EquipmentManager.GetUnits().Select(u => (IReadOnlyList<string>)
            [sites.GetValueOrDefault(u.SiteID ?? 0, ""), Units.MakeModelLabel(u), u.Modality ?? "", u.SerialNumber ?? ""]).ToList();
        return new ListSnapshot("Units", ["Site", "Unit", "Modality", "Serial"], rows);
    }

    private static ListSnapshot DueList(DateTime now)
    {
        var items = TestSchedule.GetSchedule(EquipmentManager.GetUnits(), EquipmentManager.GetSites(), now.Date)
            .Where(i => i.State is DueState.Overdue or DueState.DueSoon or DueState.NeverTested).OrderBy(i => i.NextDue ?? DateTime.MinValue);
        return new ListSnapshot("Tests due and overdue", ["Site", "Unit", "Status", "Next due"],
            items.Select(i => (IReadOnlyList<string>)[i.SiteName ?? "", i.UnitLabel, i.StateText, i.NextDue?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? ""]).ToList());
    }

    /// <summary>Staff and site contacts with an email address, as "Name (Site)  address" choices for the recipient picker.</summary>
    public static List<(string Label, string Address)> PickableRecipients()
    {
        var list = new List<(string, string)>();
        try
        {
            list.AddRange(UserManager.GetUsers().Where(u => !string.IsNullOrWhiteSpace(u.EMail) && u.CanUsePhysicistApplications)
                .Select(u => ($"{u.DisplayName} (staff)", u.EMail!.Trim())));
            list.AddRange(Db.Query($"""
                                   SELECT COALESCE(c.Name, ''), COALESCE(s.SiteName, ''), c.Email FROM SiteContacts c LEFT JOIN Sites s ON s.ID = c.SiteID
                                   WHERE c.Email IS NOT NULL AND TRIM(c.Email) <> '' AND {LiveRecords.SiteId("c.SiteID")} ORDER BY s.SiteName COLLATE NOCASE, c.Name COLLATE NOCASE
                                   """, r => ($"{r.GetString(0)} ({r.GetString(1)})", r.GetString(2).Trim())));
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            // No picker entries until the data can be read.
        }

        return list.DistinctBy(x => x.Item2, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
