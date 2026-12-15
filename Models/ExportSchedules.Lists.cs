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
    /// Ctrl+Shift+E on a list: schedules it (monthly, first Monday 08:00, to the account's own address) with its filters and sort
    /// as words. Returns the sentence to show. Refuses a list with patient data, a list no export reads, and an account with no address.
    /// </summary>
    public static string AddFromList(ListSnapshot list, User? user, ExportScheduleStore? store = null)
    {
        if (user?.UserId is not { } id) return "Sign in to schedule a list.";
        if (HasPatientData(list.Title)) return PatientDataRefusal;
        if (SourceForTitle(list.Title) is not { } source) return $"\"{list.Title}\" cannot be scheduled yet. Billing, mileage, units, follow-ups and tests due can.";
        var address = user.EMail?.Trim();
        if (string.IsNullOrEmpty(address)) return "Add your email address in Settings first: the list is sent to it.";
        store ??= ExportScheduleStore.Default;
        var state = store.Load(id);
        var schedule = new ExportSchedule { Source = source, Recipients = [address], Search = SearchOf(list) };
        schedule.ColumnFilters.AddRange(list.Filters.Where(f => !f.StartsWith("Search: ", StringComparison.OrdinalIgnoreCase)));
        schedule.Sort.AddRange(list.Sort.Select(s => $"{s.Column}|{(s.Descending ? "desc" : "asc")}"));
        if (Problem(schedule, state.Schedules.Count) is { } problem) return problem;
        state.Schedules.Add(schedule);
        store.Save(id, state);
        return $"Scheduled {SourceLabel(source)}: first Monday of each month at 08:00, to {address}. Change it in Settings.";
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
            list.AddRange(Db.Query("""
                                   SELECT COALESCE(c.Name, ''), COALESCE(s.SiteName, ''), c.Email FROM SiteContacts c LEFT JOIN Sites s ON s.ID = c.SiteID
                                   WHERE c.Email IS NOT NULL AND TRIM(c.Email) <> '' ORDER BY s.SiteName COLLATE NOCASE, c.Name COLLATE NOCASE
                                   """, r => ($"{r.GetString(0)} ({r.GetString(1)})", r.GetString(2).Trim())));
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            // No picker entries until the data can be read.
        }

        return list.DistinctBy(x => x.Item2, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
