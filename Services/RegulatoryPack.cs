using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>One file of a regulatory pack: where it goes in the ZIP, how the index lists it, and how its bytes are made.</summary>
public sealed record PackEntry(string Path, string Section, string Title, DateTime? Date, string? Note, Func<CancellationToken, Task<byte[]>> Produce);

/// <summary>A pack entry once made: its bytes, or the problem that kept it out (listed in the index).</summary>
public sealed record PackedFile(PackEntry Entry, byte[]? Bytes, string? Problem);

/// <summary>A dose report as the pack's index lists it: no patient details.</summary>
public sealed record PackDoseRow(DateTime ExamDate, string ExamType, string Units, string Level);

/// <summary>A follow-up opened or closed in the pack's period (the follow-up closures list, SWS.18).</summary>
public sealed record PackFollowUpRow(string Unit, string Test, string Severity, DateTime Opened, DateTime? Resolved, string? Resolution);

/// <summary>What a regulatory pack is made from (read by <see cref="RegulatoryPackData.Read"/>).</summary>
public sealed record RegulatoryPackSources(
    AnnualSiteSummary Summary,
    IReadOnlyList<(Units Unit, TestSession Session)> TestReports,
    IReadOnlyList<(Units Unit, ShieldingDesign Design)> Designs,
    IReadOnlyList<(Units Unit, ShieldingDesign Design, Models.Shielding.ShieldingVerification Verification)> Verifications,
    IReadOnlyList<SiteDocument> Documents,
    IReadOnlyList<PackDoseRow> DoseReports,
    DateTime Today)
{
    public Sites Site => Summary.Site;
    public AnnualPeriod Period => Summary.Period;

    /// <summary>The follow-ups opened or closed in the period (SWS.18); none leaves the closures list out.</summary>
    public IReadOnlyList<PackFollowUpRow> FollowUps { get; init; } = Array.Empty<PackFollowUpRow>();
}

/// <summary>How the pack's files are made. <see cref="RegulatoryPackContent"/> renders the real reports; tests pass a stand-in.</summary>
public interface IRegulatoryPackContent
{
    Task<byte[]> SummaryPdf(AnnualSiteSummary summary, CancellationToken ct);
    Task<byte[]> TestReportPdf(Sites site, Units unit, TestSession session, CancellationToken ct);
    Task<byte[]> DesignPdf(Sites site, Units unit, ShieldingDesign design, CancellationToken ct);
    Task<byte[]> VerificationPdf(Sites site, Units unit, ShieldingDesign design, Models.Shielding.ShieldingVerification verification, CancellationToken ct);
    Task<byte[]> DocumentFile(SiteDocument document, CancellationToken ct);
}

/// <summary>
/// The regulatory pack (glossary): one ZIP per site for inspectors with the annual summary, each unit's latest signed test report
/// (client copy), the approved shielding designs and signed shielding verifications, the site documents and an <c>index.html</c>
/// listing every file with its date (expired documents marked). <see cref="Plan"/> and <see cref="IndexHtml"/> are pure.
/// </summary>
public static class RegulatoryPack
{
    public const string IndexFile = "index.html";
    public const string SummaryFolder = "Annual summary";
    public const string TestReportsFolder = "Test reports";
    public const string ShieldingFolder = "Shielding";
    public const string DocumentsFolder = "Site documents";
    public const string FollowUpsFolder = "Follow-ups";

    /// <summary>e.g. "Prov Test_Regulatory Pack_2025.zip".</summary>
    public static string DefaultFileName(Sites site, AnnualPeriod period) =>
        $"{GlobalConfig.SafeFileName(site.Name, "Site")}_Regulatory Pack_{GlobalConfig.SafeFileName(period.FileLabel, "Period")}.zip";

    /// <summary>The pack's files in order, each with a unique path. Nothing is made yet.</summary>
    public static IReadOnlyList<PackEntry> Plan(RegulatoryPackSources s, IRegulatoryPackContent content)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { IndexFile };
        var entries = new List<PackEntry>();

        void Add(string folder, string name, string extension, string section, string title, DateTime? date, string? note,
            Func<CancellationToken, Task<byte[]>> produce)
        {
            var stem = GlobalConfig.SafeFileName(name, "File");
            var path = $"{folder}/{stem}{extension}";
            for (var n = 2; !used.Add(path); n++) path = $"{folder}/{stem} ({n}){extension}";
            entries.Add(new PackEntry(path, section, title, date, note, produce));
        }

        var summary = s.Summary;
        Add(SummaryFolder, Path.GetFileNameWithoutExtension(AnnualSiteSummaryService.DefaultFileName(s.Site, s.Period)), ".pdf", "Annual summary",
            $"{AnnualSiteSummaryService.Title} · {s.Period.Label}", s.Period.To, s.Period.RangeText, ct => content.SummaryPdf(summary, ct));

        foreach (var (unit, session) in s.TestReports)
            Add(TestReportsFolder, $"{ExportService.UnitLabel(unit)}_{session.TestType}_{session.TestDate.ToIsoDay()}", ".pdf", "Test reports",
                $"{ExportService.UnitLabel(unit)} · {session.TestType}", session.TestDate,
                $"Signed by {session.SignedBy.TextOr("—")} {session.SignedDate?.ToIsoDay()}".Trim() + " · client copy",
                ct => content.TestReportPdf(s.Site, unit, session, ct));

        foreach (var (unit, design) in s.Designs)
            Add(ShieldingFolder, $"Design_{ExportService.UnitLabel(unit)}_{design.Name.TextOr("Design")}_Rev {design.Revision ?? 1}", ".pdf",
                "Shielding designs", $"{ExportService.UnitLabel(unit)} · {design.Name.TextOr("Design")} (Rev {design.Revision ?? 1})",
                (design.ModifiedDate ?? design.CreatedDate)?.ToLocalTime(), design.Status, ct => content.DesignPdf(s.Site, unit, design, ct));

        foreach (var (unit, design, verification) in s.Verifications)
            Add(ShieldingFolder, $"Verification_{ExportService.UnitLabel(unit)}_{verification.Date.ToIsoDay()}", ".pdf",
                "Shielding verifications", $"{ExportService.UnitLabel(unit)} · {design.Name.TextOr("Design")}", verification.Date,
                $"Result: {verification.Result.TextOr("—")} · signed by {verification.SignedBy.TextOr("—")}",
                ct => content.VerificationPdf(s.Site, unit, design, verification, ct));

        foreach (var document in s.Documents)
        {
            var extension = Path.GetExtension(document.FilePath ?? string.Empty);
            Add(DocumentsFolder, $"{document.DocumentType}_{document.Title.TextOr("Document")}", extension, "Site documents",
                $"{document.DocumentType} · {document.Title.TextOr("Document")}", document.DocumentDate, ExpiryNote(document, s.Today),
                ct => content.DocumentFile(document, ct));
        }

        if (s.FollowUps.Count > 0)
        {
            var csv = FollowUpsCsv(s.FollowUps);
            var closed = s.FollowUps.Count(f => f.Resolved is not null);
            Add(FollowUpsFolder, "Follow-up closures", ".csv", "Follow-up closures", "Follow-ups opened or closed in the period", s.Period.To,
                $"{s.FollowUps.Count} follow-ups, {closed} closed", _ => Task.FromResult(System.Text.Encoding.UTF8.GetPreamble()
                    .Concat(System.Text.Encoding.UTF8.GetBytes(csv)).ToArray()));
        }

        return entries;
    }

    /// <summary>The follow-up closures list: one row per follow-up with its dates and how it was closed (SWS.18).</summary>
    public static string FollowUpsCsv(IEnumerable<PackFollowUpRow> rows)
    {
        var text = new System.Text.StringBuilder("Unit,Test,Severity,Opened,Closed,Resolution\r\n");
        foreach (var r in rows)
            text.Append(string.Join(",", new[] { r.Unit, r.Test, r.Severity, r.Opened.ToIsoDay(), r.Resolved?.ToIsoDay() ?? "Open", r.Resolution }
                .Select(CsvWriter.Field))).Append("\r\n");
        return text.ToString();
    }

    /// <summary>"Expired 2025-03-01", "Expires in 12 days (2026-12-20)", "Valid to 2027-06-30", or null without an expiry date.</summary>
    public static string? ExpiryNote(SiteDocument document, DateTime today) => document.ExpiryDate is not { } expiry ? null
        : document.ExpiryStateOn(today) switch
        {
            DocumentExpiryState.Expired => $"Expired {expiry.ToIsoDay()}",
            DocumentExpiryState.ExpiresSoon => $"{SiteDocumentExpiry.Text(expiry, today)} ({expiry.ToIsoDay()})",
            _ => $"Valid to {expiry.ToIsoDay()}"
        };

    /// <summary>
    /// Makes every entry in turn (reporting "Making 3 of 9: …"), then writes the ZIP on the pool. Call it on the UI thread: a test
    /// report's context is built there. An entry that fails is left out and listed in the index with its problem.
    /// </summary>
    public static async Task<(byte[] Zip, IReadOnlyList<PackedFile> Files)> BuildAsync(RegulatoryPackSources s, IReadOnlyList<PackEntry> entries,
        IProgress<string>? progress, CancellationToken ct)
    {
        var files = new List<PackedFile>();
        for (var i = 0; i < entries.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var entry = entries[i];
            progress?.Report($"Making {i + 1} of {entries.Count}: {entry.Title}");
            try
            {
                files.Add(new PackedFile(entry, await entry.Produce(ct), null));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                LogService.Warn($"Regulatory pack: {entry.Path} was left out.", e);
                files.Add(new PackedFile(entry, null, e is InvalidOperationException or IOException or UnauthorizedAccessException
                    ? e.Message : "Could not be made (see the log)."));
            }
        }

        progress?.Report("Writing the ZIP file…");
        var index = IndexHtml(s, files, DateTime.Now);
        var zip = await Task.Run(() => Zip(files, index), ct);
        return (zip, files);
    }

    /// <summary>The ZIP: <see cref="IndexFile"/> first, then every file that was made.</summary>
    public static byte[] Zip(IReadOnlyList<PackedFile> files, string indexHtml)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, IndexFile, Encoding.UTF8.GetBytes(indexHtml));
            foreach (var file in files.Where(f => f.Bytes is not null)) Write(archive, file.Entry.Path, file.Bytes!);
        }

        return output.ToArray();
    }

    private static void Write(ZipArchive archive, string path, byte[] bytes)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(bytes);
    }

    /// <summary>The pack's index page: the site and period, every file by section with its date and note, and the dose reports.</summary>
    public static string IndexHtml(RegulatoryPackSources s, IReadOnlyList<PackedFile> files, DateTime generated)
    {
        static string H(string? text) => WebUtility.HtmlEncode(text ?? string.Empty);
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>Regulatory pack · ").Append(H(s.Site.Name)).Append("</title>\n")
            .Append("<style>body{font-family:Lato,Segoe UI,Arial,sans-serif;font-size:14px;color:#111113;margin:32px}")
            .Append("h1{font-size:22px;margin:0}h2{font-size:15px;margin:24px 0 6px}p{color:#5F5F66;margin:4px 0}")
            .Append("table{border-collapse:collapse;width:100%}th,td{text-align:left;padding:4px 8px;border-bottom:1px solid #D4D4D8;vertical-align:top}")
            .Append("th{background:#F4F4F5}.warn{color:#B42318}</style></head><body>\n");
        html.Append("<h1>Regulatory pack · ").Append(H(s.Site.Name)).Append("</h1>\n");
        html.Append("<p>").Append(H($"{s.Period.Label} · {s.Period.RangeText}")).Append("</p>\n");
        html.Append("<p>").Append(H($"Generated {generated.ToString("g", CultureInfo.CurrentCulture)} by Olympus · {files.Count(f => f.Bytes is not null)} of {files.Count} files"))
            .Append("</p>\n");

        foreach (var section in files.GroupBy(f => f.Entry.Section))
        {
            html.Append("<h2>").Append(H(section.Key)).Append("</h2>\n<table><tr><th>File</th><th>Title</th><th>Date</th><th>Notes</th></tr>\n");
            foreach (var file in section)
            {
                var e = file.Entry;
                var name = H(e.Path[(e.Path.IndexOf('/') + 1)..]);
                var link = file.Bytes is null ? name : $"<a href=\"{H(Uri.EscapeDataString(e.Path).Replace("%2F", "/", StringComparison.Ordinal))}\">{name}</a>";
                var note = file.Problem is { } problem ? $"<span class=\"warn\">Not included: {H(problem)}</span>"
                    : e.Note is { } n && n.StartsWith("Expired", StringComparison.Ordinal) ? $"<span class=\"warn\">{H(n)}</span>" : H(e.Note);
                html.Append("<tr><td>").Append(link).Append("</td><td>").Append(H(e.Title)).Append("</td><td>").Append(H(e.Date?.ToIsoDay() ?? "—"))
                    .Append("</td><td>").Append(note).Append("</td></tr>\n");
            }

            html.Append("</table>\n");
        }

        html.Append("<h2>Dose reports in the period</h2>\n");
        if (s.DoseReports.Count == 0) html.Append("<p>No dose reports in the period.</p>\n");
        else
        {
            html.Append("<p>").Append(H($"{s.DoseReports.Count.Plural("dose report")}, {s.DoseReports.Count(d => d.Level.StartsWith("Above", StringComparison.Ordinal))} above a notification level. Patient details are not included."))
                .Append("</p>\n<table><tr><th>Exam date</th><th>Exam type</th><th>Units</th><th>Notification level</th></tr>\n");
            foreach (var d in s.DoseReports)
                html.Append("<tr><td>").Append(H(d.ExamDate.ToIsoDay())).Append("</td><td>").Append(H(d.ExamType)).Append("</td><td>").Append(H(d.Units))
                    .Append("</td><td>").Append(H(d.Level)).Append("</td></tr>\n");
            html.Append("</table>\n");
        }

        html.Append("</body></html>\n");
        return html.ToString();
    }
}
