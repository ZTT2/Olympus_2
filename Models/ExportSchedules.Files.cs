using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Lists;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.Models;

/// <summary>The file one scheduled run makes (Q80): its name, bytes, and what it is of in words.</summary>
public sealed record ExportFile(string FileName, byte[] Data, string Title, string Period);

// What a scheduled export sends (Q80): a PDF or CSV file made off screen from the same repositories and the same PDF code as the
// page's Export button; the email's body is one short line.
public static partial class ExportSchedules
{
    public static string PracticeName() => PracticeBrandManager.LoadLetterhead().Name is { Length: > 0 } name ? name : "your practice";

    /// <summary>
    /// The list as CSV (UTF-8, quoted where needed), one line per row, the header first. It goes through <see cref="CsvWriter"/>, so text a spreadsheet could
    /// run as a formula (a leading =, +, -, @) stays text. Billing and Mileage cells were guarded when their own CSV was made; a guarded cell starts with an
    /// apostrophe and is not guarded again.
    /// </summary>
    public static byte[] Csv(ListSnapshot list) => new UTF8Encoding(false).GetBytes(CsvWriter.Build(list.Headers, list.Rows));

    /// <summary>The words that say what a run sends, for the dialog: "Units, as a PDF, for Practice, with today's rows."</summary>
    public static string WhatIsSent(ExportSchedule s)
    {
        var what = s.ListName is { Length: > 0 } list && !IsReport(s.Source) ? list : SourceLabel(s.Source);
        var of = IsReport(s.Source) ? (s.SiteName is { Length: > 0 } site ? $" of {site}" : " of every site") : "";
        List<string> kept = string.IsNullOrWhiteSpace(s.Search) ? [.. s.ColumnFilters] : [$"Search: {s.Search}", .. s.ColumnFilters];
        var filters = IsReport(s.Source) ? "" : kept.Count > 0 ? $" with the filters of the list now ({string.Join("; ", kept)})" : ", without filters";
        var expenses = s.Source != ExportSource.Mileage ? ""
            : s.IncludeExpenses ? ", with the visit expenses that you may see: hotel, meals and other costs, with names and notes" : ", without the visit expenses";
        return $"{what}{of} as a {(s.Format == ExportFormat.Csv && !IsReport(s.Source) ? "CSV file" : "PDF file")}{filters}{expenses}, made again from the current data at each run. The email only names it; the data is in the file.";
    }

    /// <summary>The short line of the email: what, the period, and the practice. The data is only in the file.</summary>
    public static string Body(ExportFile file, DateTime now) =>
        $"{file.Title} ({file.Period}) for {PracticeName()}, made {now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}. It is attached.";

    /// <summary>Makes the file of one run from the data as it is now. Throws <see cref="ArgumentException"/> with a sentence when nothing can be made.</summary>
    public static ExportFile MakeFile(ExportSchedule schedule, DateTime now)
    {
        var letterhead = PracticeBrandManager.LoadLetterhead();
        var today = now.Date;
        var ownSite = RecordMerges.KeptSite(schedule.SiteId);   // the site it names may be merged into another one since (Q72)
        if (SiteArchive.IsArchived(ownSite))
            throw new ArgumentException("The site is archived, so its report is not made. Restore the site or choose another one.");
        var tree = TakesGroup(schedule.Source) && schedule.GroupKey is not null ? HealthSystemTree.Read() : HealthSystemTree.Empty;
        var group = tree.FindKey(schedule.GroupKey);
        // Never the report of every site instead.
        if (TakesGroup(schedule.Source) && schedule.GroupKey is not null && group is null) throw new ArgumentException("The site group no longer exists. Choose another one.");
        switch (schedule.Source)
        {
            case ExportSource.SiteAnnualSummary when group is not null:
            {
                var period = AnnualPeriod.LastTwelveMonths(today);
                var data = HealthSystemSummary.Read(group.System.Id, period, now) ?? throw new ArgumentException("The site group no longer exists. Choose another one.");
                if (data.Sites.Count == 0) throw new ArgumentException("The site group has no site in use.");
                return new ExportFile(HealthSystemSummary.DefaultFileName(group.System, period), data.ToPdf(), $"Site group summary of {group.System.Name}", period.Label);
            }
            case ExportSource.SiteAnnualSummary:
            {
                var siteId = ownSite ?? throw new ArgumentException("The site is not set.");
                var period = AnnualPeriod.LastTwelveMonths(today);
                var data = AnnualSiteSummaryData.Read(siteId, period, now) ?? throw new ArgumentException("The site no longer exists.");
                var site = EquipmentManager.GetSite(siteId)!;
                return new ExportFile(AnnualSiteSummaryService.DefaultFileName(site, period), ReportDocuments.AnnualSummaryPdf(data), $"Site summary of {site.Name}", period.Label);
            }
            case ExportSource.DoseYearSummary:
            {
                var siteId = ownSite ?? throw new ArgumentException("The site is not set.");
                var site = EquipmentManager.GetSite(siteId) ?? throw new ArgumentException("The site no longer exists.");
                var year = today.AddMonths(-1).Year;   // a run in January sums up the year that ended
                var summary = DoseYearSummaryService.Build(site.Name ?? "Site", year, DoseDisplays(siteId, site.Name));
                return new ExportFile(DoseYearSummaryService.FileName(summary), DoseYearSummaryService.GeneratePdf(summary, letterhead),
                    $"Dose year summary of {site.Name}", year.ToString(CultureInfo.InvariantCulture));
            }
            case ExportSource.QcWeeklyDigest:
            {
                if (ownSite is { } named && EquipmentManager.GetSite(named) is null) throw new ArgumentException("The site no longer exists.");
                var week = QcWeeklyDigest.LastWeek(today);
                var digests = QcWeeklyDigest.Read(week, today, ownSite, group is null ? null : tree.SitesBelow(group.System.Id));
                if (digests.Count == 0) throw new ArgumentException("No site has QC checks for last week.");
                var name = group?.System.Name ?? (digests.Count == 1 ? digests[0].SiteName : "All sites");
                return new ExportFile(QcDigestPdfService.FileName(name, week), QcDigestPdfService.GeneratePdf(digests), $"Weekly QC digest of {name}",
                    "week of " + week.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }
            default:
            {
                if (!schedule.NamesFilters && schedule.ListName is "Units" or "Follow-ups" or "Open follow-ups") throw new ArgumentException(OlderSchedule);
                var list = Refine(Build(schedule.Source, now, schedule.IncludeExpenses), schedule);
                var stem = ListPdfService.FileName(list)[..^4];
                var period = schedule.Source is ExportSource.Billing or ExportSource.Mileage
                    ? new DateTime(now.Year, now.Month, 1).AddMonths(-1).ToString("yyyy-MM", CultureInfo.InvariantCulture)
                    : "as of " + today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                return schedule.Format == ExportFormat.Csv
                    ? new ExportFile(stem + ".csv", Csv(list), list.Title, period)
                    : new ExportFile(stem + ".pdf", ListPdfService.GeneratePdf(list, letterhead), list.Title, period);
            }
        }
    }

    private static List<DoseReportDisplay> DoseDisplays(int siteId, string? siteName)
    {
        var units = EquipmentManager.GetUnits().Where(u => u.id is not null && u.SiteID == siteId).ToDictionary(u => u.id!.Value);
        var reports = DoseReports.ForSites([siteId]);
        var levels = DoseNotificationLevels.ReadTable();
        var told = DoseReportNotifications.ForReports(reports.Select(r => r.Id ?? 0).ToList());
        return reports.Select(r => new DoseReportDisplay(r, siteName, r.UnitIds.Where(units.ContainsKey).Select(id => units[id]).ToList())
        {
            Level = levels.Check(r, siteName),
            Notifications = r.Id is { } id && told.TryGetValue(id, out var n) ? n : Array.Empty<DoseNotificationRecord>()
        }).ToList();
    }

    // ------------------------------------------------------------------ more lists

    private static ListSnapshot SitesList()
    {
        var units = EquipmentManager.GetUnits().Where(u => u.RetiredDate is null).GroupBy(u => u.SiteID ?? 0).ToDictionary(g => g.Key, g => g.Count());
        var rows = EquipmentManager.GetSites().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => (IReadOnlyList<string>)[s.Name ?? "", s.City ?? "", units.GetValueOrDefault(s.SiteID ?? 0).ToString(CultureInfo.InvariantCulture)]).ToList();
        return new ListSnapshot("Sites", ["Site", "City", "Units"], rows);
    }

    private static ListSnapshot RegisterList(DateTime now)
    {
        var sites = EquipmentManager.GetSites();
        var open = OpenFollowUpsByUnit();
        var rows = TestSchedule.GetSchedule(EquipmentManager.GetUnits(), sites, now.Date).OrderBy(i => i.SiteName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(i => i.UnitLabel, StringComparer.CurrentCultureIgnoreCase)
            .Select(i => (IReadOnlyList<string>)[i.SiteName ?? "", i.UnitLabel, i.Unit.Modality ?? "", i.Unit.SerialNumber ?? "", i.StateText,
                i.NextDue?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "", open.GetValueOrDefault(i.Unit.id ?? 0).ToString(CultureInfo.InvariantCulture)]).ToList();
        return new ListSnapshot("Equipment Register", ["Site", "Unit", "Modality", "Serial", "Status", "Next due", "Open follow-ups"], rows);
    }

    private static Dictionary<int, int> OpenFollowUpsByUnit()
    {
        try
        {
            return Db.Query("SELECT s.UnitID, COUNT(*) FROM TestIssues i JOIN TestSessions s ON s.ID = i.SessionID WHERE i.ResolvedDate IS NULL GROUP BY s.UnitID",
                r => (r.GetInt32(0), r.GetInt32(1))).ToDictionary(x => x.Item1, x => x.Item2);
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    private static ListSnapshot CalibrationList(DateTime now) =>
        new("Test equipment with calibration due", ["Equipment", "Detail", "Status", "Calibration due"],
            InstrumentManager.GetCalibrationsDue(now.Date).Select(i => (IReadOnlyList<string>)[i.Label, i.Detail, i.StateText,
                i.Instrument.CalibrationDue?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? ""]).ToList());

    private static ListSnapshot QcStatusList(DateTime now)
    {
        var rows = new List<IReadOnlyList<string>>();
        foreach (var site in EquipmentManager.GetSites().Where(s => s.SiteID is not null).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var data = QcToday.Load(null, site.SiteID, now.Date);
            if (data.Site?.SiteID != site.SiteID) continue;
            var (due, missed, outside, done, total) = QcToday.Counts(data.Units.SelectMany(u => u.Checks));
            rows.Add([site.Name ?? "", data.Units.Count.ToString(CultureInfo.InvariantCulture), total.ToString(CultureInfo.InvariantCulture), done.ToString(CultureInfo.InvariantCulture),
                due.ToString(CultureInfo.InvariantCulture), missed.ToString(CultureInfo.InvariantCulture), outside.ToString(CultureInfo.InvariantCulture)]);
        }

        return new ListSnapshot("QC status", ["Site", "Units", "Checks", "Done", "Due", "Missed", "Outside limits"], rows);
    }
}
