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
            var column = at <= 0 ? -1 : list.Headers.ToList().FindIndex(h => string.Equals(h, filter[..at], StringComparison.OrdinalIgnoreCase));
            // Never skipped: without it the export would hold more than the list its owner scheduled, also other clients' sites.
            if (column < 0) throw new ArgumentException(CannotKeep(filter));
            string[] kept = [filter[(at + 2)..], .. filter[(at + 2)..].Split(", ", StringSplitOptions.RemoveEmptyEntries)];   // one value can have a comma in it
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

    private const string OlderSchedule = "This schedule was made before Olympus kept every filter of a list, so it may hold more than the list you saw. Open it, read what is sent, and save it again.";

    private static string CannotKeep(string filter) => $"This list has a filter that a scheduled export cannot keep ({filter}). Take the filter off, or filter by a column of the list, then schedule it again.";

    /// <summary>
    /// The month's travel and, when a person chose it, each visit expense (Q47) as its own line in the same columns: date, site, note and person, with the amount in
    /// columns of its own. So a filter that the schedule keeps, such as one site, holds for the expenses too.
    /// </summary>
    private static ListSnapshot MileageList(DateTime month, bool includeExpenses)
    {
        var travel = Services.MileageCsv.Read(month, month);
        var list = FromCsv("Mileage " + month.ToString("yyyy-MM", CultureInfo.InvariantCulture), Services.MileageCsv.Build(travel));
        if (!includeExpenses) return list;
        var expenses = Services.MileageCsv.ReadExpenses(month, month);
        if (expenses.Count == 0) return list;
        var rows = list.Rows.ToList();
        rows.InsertRange(travel.Count, expenses.OrderBy(e => e.Day).ThenBy(e => e.SiteName, StringComparer.CurrentCultureIgnoreCase).Select(e => (IReadOnlyList<string>)
            [e.Day.ToIsoDay(), e.SiteName, "", "", "", "", e.Note ?? "", e.PersonName, e.Kind.ToString(), Olympus.Sync.Contracts.MoneyMath.Store(e.Amount)!, e.Currency]));
        return new ListSnapshot(list.Title, [.. list.Headers, "Expense", "Amount", "Currency"], rows);
    }

    /// <summary>The columns of the list <see cref="Build"/> makes for <paramref name="source"/>: the filters a schedule can keep.</summary>
    public static IReadOnlyList<string> ColumnsOf(ExportSource source) => source switch
    {
        ExportSource.Billing => Services.BillingCsv.Headers,
        ExportSource.Mileage => Services.MileageCsv.Headers,
        ExportSource.Units => ["Site", "Unit", "Modality", "Serial"],
        ExportSource.DueTests => ["Site", "Unit", "Status", "Next due"],
        ExportSource.Sites => ["Site", "City", "Units"],
        ExportSource.EquipmentRegister => ["Site", "Unit", "Modality", "Serial", "Status", "Next due", "Open follow-ups"],
        ExportSource.CalibrationDue => ["Equipment", "Detail", "Status", "Calibration due"],
        ExportSource.QcStatus => ["Site", "Units", "Checks", "Done", "Due", "Missed", "Outside limits"],
        ExportSource.OpenFollowUps => ["Site", "Unit", "Test", "Severity", "Opened", "Responsible"],
        _ => []
    };

    /// <summary>"Search: MRI" or the word after it.</summary>
    private static bool IsSearch(string filter) => filter.StartsWith("Search: ", StringComparison.OrdinalIgnoreCase);

    private static string? SearchOf(ListSnapshot list) =>
        list.Filters.FirstOrDefault(IsSearch) is { } s ? s["Search: ".Length..] : null;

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
        if (!list.NamesFilters) return "Olympus cannot tell which filters this list has, so it cannot be scheduled here. Schedule it from the page that lists every site.";
        var columns = ColumnsOf(source);
        if (list.Filters.FirstOrDefault(f => !IsSearch(f) && !(f.IndexOf(": ", StringComparison.Ordinal) is > 0 and var at && columns.Contains(f[..at], StringComparer.OrdinalIgnoreCase))) is { } lost)
            return CannotKeep(lost);
        draft = new ExportSchedule { Source = source, ListName = list.Title, Search = SearchOf(list), NamesFilters = true };
        if (user.EMail?.Trim() is { Length: > 0 } address) draft.Recipients.Add(address);
        draft.ColumnFilters.AddRange(list.Filters.Where(f => !IsSearch(f)));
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
