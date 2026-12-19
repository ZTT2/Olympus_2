using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;

namespace Olympus_2.Services;

/// <summary>A signed test report that an account may see: the site, the unit (a retired one too) and the test.</summary>
public sealed record SignedReport(Sites Site, Units Unit, TestSession Session)
{
    public DateTime TestDate => Session.TestDate;
}

/// <summary>
/// The signed test reports of a site as one ZIP (Q78): every report of a year, or of one unit, in the client-copy form, with an <c>index.html</c>.
/// It is made on this computer from the records that are here already: a client account's computer holds only what the client may see, and
/// <see cref="Read"/> applies the account's sites and modalities again for a computer it shares with staff.
/// </summary>
public static class SignedReportArchive
{
    /// <summary>The signed reports of the sites that <paramref name="viewer"/> may see (or of one of them), newest first.</summary>
    public static IReadOnlyList<SignedReport> Read(User? viewer, int? siteId = null)
    {
        var visible = ClientAccess.VisibleSiteIds(viewer);
        // An archived site stays closed, but its signed reports stay the client's to read (Q75).
        var sites = EquipmentManager.GetAllSites().Where(s => s.SiteID is { } id && (visible is null || visible.Contains(id)) && (siteId is null || id == siteId))
            .ToDictionary(s => s.SiteID!.Value);
        return EquipmentManager.GetAllUnits()
            .Where(u => u.id is not null && u.SiteID is { } site && sites.ContainsKey(site) && ClientAccess.InArea(viewer, u.Modality))
            .SelectMany(u => TestManager.GetSessions(u.id!.Value).Where(s => s is { IsComplete: true, IsSigned: true, Id: not null })
                .Select(s => new SignedReport(sites[u.SiteID!.Value], u, s)))
            .OrderByDescending(r => r.TestDate).ThenByDescending(r => r.Session.Id).ToList();
    }

    /// <summary>The reports of a site, narrowed to a unit and a year (null: all of them).</summary>
    public static IReadOnlyList<SignedReport> Choose(IEnumerable<SignedReport> reports, int siteId, int? unitId, int? year) =>
        reports.Where(r => r.Site.SiteID == siteId && (unitId is null || r.Unit.id == unitId) && (year is null || r.TestDate.Year == year)).ToList();

    /// <summary>"Harbor Clinic_Signed reports_2026.zip", "Harbor Clinic_Example Optima 660_Signed reports_2026.zip".</summary>
    public static string FileName(IReadOnlyList<SignedReport> reports, bool oneUnit, int? year) => string.Join("_", new[]
    {
        GlobalConfig.SafeFileName(reports[0].Site.Name, "Site"), oneUnit ? GlobalConfig.SafeFileName(ExportService.UnitLabel(reports[0].Unit), "Unit") : null,
        "Signed reports", year?.ToString(CultureInfo.InvariantCulture)
    }.Where(p => p is not null)) + ".zip";

    /// <summary>
    /// Makes each report and writes the ZIP: a folder for each unit, and the index. A report that can't be made is left out and named in the
    /// index and in the result. Call it on the UI thread (a report's context is built there).
    /// </summary>
    public static async Task<(byte[] Zip, IReadOnlyList<PackedFile> Files)> BuildAsync(IReadOnlyList<SignedReport> reports, IProgress<string>? progress, CancellationToken ct,
        Func<SignedReport, CancellationToken, Task<byte[]>>? make = null)
    {
        make ??= ClientCopyAsync;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { RegulatoryPack.IndexFile };
        var files = new List<PackedFile>();
        foreach (var report in reports)
        {
            ct.ThrowIfCancellationRequested();
            var label = ExportService.UnitLabel(report.Unit);
            var folder = GlobalConfig.SafeFileName(string.IsNullOrWhiteSpace(report.Unit.SerialNumber) ? label : $"{label} SN {report.Unit.SerialNumber}", "Unit");
            var stem = Path.GetFileNameWithoutExtension(TestReportService.DefaultFileName(report.Site, report.Unit, report.Session));
            var path = $"{folder}/{stem}.pdf";
            for (var n = 2; !used.Add(path); n++) path = $"{folder}/{stem} ({n}).pdf";
            var entry = new PackEntry(path, label, report.Session.TestType.TextOr("Test"), report.TestDate, report.Session.OverallResult, c => make(report, c));
            progress?.Report($"Making report {files.Count + 1} of {reports.Count}…");
            try
            {
                files.Add(new PackedFile(entry, await entry.Produce(ct), null));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogService.Warn($"Signed reports: {path} was left out.", e);
                files.Add(new PackedFile(entry, null, "Could not be made"));
            }
        }

        progress?.Report("Writing the ZIP file…");
        var index = IndexHtml(reports[0].Site.Name, files, DateTime.Now);
        return (await Task.Run(() => RegulatoryPack.Zip(files, index), ct), files);
    }

    /// <summary>A signed report drawn as it is now, the copy the client gets: what a reissue keeps with the test (B3.11).</summary>
    public static Task<byte[]> IssuedCopyAsync(SignedReport report, CancellationToken ct) => ClientCopyAsync(report, ct);

    private static async Task<byte[]> ClientCopyAsync(SignedReport report, CancellationToken ct)
    {
        // Read again: the test could have been opened for a correction since the list was made.
        var session = report.Session.Id is { } id ? TestManager.GetSession(id) : null;
        if (session is not { IsComplete: true, IsSigned: true }) throw new InvalidOperationException("The test is no longer signed.");
        return await TestReportService.GeneratePdfAsync(report.Site, report.Unit, session, new RenderOptions(ClientCopy: true), ct);
    }

    /// <summary>The list of the files, by unit, with the test date and the result.</summary>
    public static string IndexHtml(string? site, IReadOnlyList<PackedFile> files, DateTime made)
    {
        static string H(string? text) => WebUtility.HtmlEncode(text ?? string.Empty);
        var html = new StringBuilder("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>Signed reports · ").Append(H(site)).Append("</title>\n")
            .Append("<style>body{font-family:Lato,Segoe UI,Arial,sans-serif;font-size:14px;color:#111113;margin:32px}h1{font-size:22px;margin:0}h2{font-size:15px;margin:24px 0 6px}")
            .Append("table{border-collapse:collapse;width:100%}th,td{text-align:left;padding:4px 8px;border-bottom:1px solid #D4D4D8}th{background:#F4F4F5}.warn{color:#B42318}</style></head><body>\n")
            .Append("<h1>Signed reports · ").Append(H(site)).Append("</h1>\n<p>")
            .Append(H($"Made {made.ToString("g", CultureInfo.CurrentCulture)} by Olympus · {files.Count(f => f.Bytes is not null)} of {files.Count} reports")).Append("</p>\n");
        foreach (var unit in files.GroupBy(f => f.Entry.Path[..f.Entry.Path.IndexOf('/')]))
        {
            html.Append("<h2>").Append(H(unit.Key)).Append("</h2>\n<table><tr><th>Test date</th><th>Test</th><th>Result</th><th>File</th></tr>\n");
            foreach (var file in unit)
            {
                var name = H(Path.GetFileName(file.Entry.Path));
                html.Append("<tr><td>").Append(H(file.Entry.Date?.ToIsoDay())).Append("</td><td>").Append(H(file.Entry.Title)).Append("</td><td>").Append(H(file.Entry.Note))
                    .Append("</td><td>").Append(file.Problem is { } problem
                        ? $"<span class=\"warn\">{name}: {H(problem)}</span>"
                        : $"<a href=\"{H(Uri.EscapeDataString(file.Entry.Path).Replace("%2F", "/", StringComparison.Ordinal))}\">{name}</a>").Append("</td></tr>\n");
            }

            html.Append("</table>\n");
        }

        return html.Append("</body></html>\n").ToString();
    }
}
