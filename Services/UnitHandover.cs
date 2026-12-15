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
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>
/// The unit handover (glossary, Q99): one ZIP with a unit's whole history for the company that takes it over: a contents page, its
/// tests and results, the reports, the follow-ups, the service log and a list of its images. Our own notes, prices and patient data stay
/// out. The files are written to a temporary folder that is removed afterwards. <see cref="Plan"/> and <see cref="ContentsHtml"/> are pure.
/// </summary>
public static class UnitHandover
{
    public const string ContentsFile = "index.html";
    public const string TestsFolder = "Tests";
    public const string ReportsFolder = "Test reports";
    public const string AttachedFolder = "Attached reports";
    public const string FollowUpsFolder = "Follow-ups";
    public const string ServiceFolder = "Service";
    public const string ImagesFolder = "Images";

    /// <summary>The biggest handover that is made in one file.</summary>
    public const long MaxBytes = 1_000_000_000;

    /// <summary>What is not in the ZIP, as the dialog and the contents page say it. Only the first line depends on a choice.</summary>
    /// <param name="withResolutions"><see cref="UnitHandoverSources.WithResolutions"/></param>
    public static IReadOnlyList<string> LeftOut(bool withResolutions)
    {
        var always = new[]
        {
            "Internal notes: the notes on the unit and its images, the parts of a report marked internal, and who deals with a follow-up and why it waits",
            "Billing: service contracts, prices and invoices",
            "Patient data: dose reports, artifact records, and the text fields of images",
            "The images themselves (only a list of the test images), tests that are not finished, and routine QC records"
        };
        return withResolutions ? always : always.Prepend("How each follow-up was closed (free text)").ToList();
    }

    /// <summary>The folder the temporary files are made in; a test uses its own.</summary>
    internal static string Root { get; set; } = Path.Combine(Path.GetTempPath(), "Olympus", "Handover");

    /// <summary>e.g. "North Clinic_Siemens Ysio_SN-1_Unit History.zip".</summary>
    public static string DefaultFileName(Sites site, Units unit) =>
        $"{GlobalConfig.SafeFileName(string.Join("_", new[] { site.Name, ExportService.UnitLabel(unit), unit.SerialNumber }.Where(t => !string.IsNullOrWhiteSpace(t))), "Unit")}_Unit History.zip";

    /// <summary>The tests a handover lists: finished ones and imported ones, newest first.</summary>
    public static IReadOnlyList<TestSession> TestsOf(UnitHandoverSources s) =>
        s.Tests.Where(t => t.IsComplete || t.IsImported).OrderByDescending(t => t.TestDate).ThenByDescending(t => t.Id).ToList();

    /// <summary>The ZIP's files in order, each with a unique path made of safe names. Nothing is made yet.</summary>
    /// <param name="attached">The attached reports the person chose: Olympus can't check what is in them.</param>
    public static IReadOnlyList<PackEntry> Plan(UnitHandoverSources s, IReadOnlyCollection<UnitReport> attached, IUnitHandoverContent content)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ContentsFile };
        var entries = new List<PackEntry>();

        void Add(string folder, string name, string extension, string title, DateTime? date, string? note, Func<CancellationToken, Task<byte[]>> produce)
        {
            var stem = GlobalConfig.SafeFileName(name.Length > 100 ? name[..100] : name, "File");
            var path = $"{folder}/{stem}{extension}";
            for (var n = 2; !used.Add(path); n++) path = $"{folder}/{stem} ({n}){extension}";
            entries.Add(new PackEntry(path, folder, title, date, note, produce));
        }

        void AddCsv(string folder, string name, string title, string note, string csv) =>
            Add(folder, name, ".csv", title, null, note, _ => Task.FromResult(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray()));

        var tests = TestsOf(s);
        AddCsv(TestsFolder, "Tests", "Every finished and imported test", tests.Count.Plural("test"), TestsCsv(tests));
        AddCsv(TestsFolder, "Test results", "Every result with its value, limits and pass or fail", "One row for each result", s.Results);
        foreach (var test in tests.Where(t => (t.IsSigned || t.IsImported) && t.Id is not null))
            Add(ReportsFolder, $"{test.TestDate.ToIsoDay()}_{test.TestType}", ".pdf", $"{test.TestType} · {test.TestDate.ToIsoDay()}", test.TestDate,
                test.ImportedText is { } imported ? $"{imported}. Not done or signed in Olympus" : $"Signed by {test.SignedBy.TextOr("—")} {test.SignedDate?.ToIsoDay()}".Trim() + " · client copy",
                ct => content.TestReportPdf(s.Site, s.Unit, test.Id!.Value, ct));
        foreach (var report in s.AttachedReports.Where(attached.Contains))
            Add(AttachedFolder, $"{report.ReportDate?.ToIsoDay()} {report.Title.TextOr(report.ReportType)}".Trim(), ExtensionOf(report),
                $"{report.ReportType} · {report.Title.TextOr("Report")}", report.ReportDate, "Added as it is", ct => content.AttachedFile(report, ct));
        AddCsv(FollowUpsFolder, "Follow-ups", s.WithResolutions ? "Failed results and how each was closed" : "Failed results and when each was closed",
            $"{s.FollowUps.Count.Plural("follow-up")}, {s.FollowUps.Count(i => i.IsOpen)} open", FollowUpsCsv(s.FollowUps, s.WithResolutions));
        AddCsv(ServiceFolder, "Service log", "Service calls", $"{s.ServiceCalls.Count.Plural("service call")}, {s.ServiceCalls.Count(c => c.IsOpen)} open", ServiceCsv(s.ServiceCalls));
        AddCsv(ImagesFolder, "Image list", "The unit's saved test images (the images are not in this file)", s.Images.Count.Plural("image series", "image series"), ImagesCsv(s.Images, tests));
        return entries;
    }

    /// <summary>The file's own extension when it is a plain one; nothing else of the stored path is used.</summary>
    private static string ExtensionOf(UnitReport report)
    {
        var extension = Path.GetExtension(report.ResolvedFile ?? report.FilePath ?? string.Empty);
        return extension.Length is > 1 and <= 6 && extension.Skip(1).All(char.IsAsciiLetterOrDigit) ? extension.ToLowerInvariant() : string.Empty;
    }

    public static string TestsCsv(IEnumerable<TestSession> tests) => CsvWriter.Build(
        new[] { "Session ID", "Test date", "Test type", "Test suite", "State", "Overall result", "Physicist", "Signed by", "Signed on", "Version", "Imported", "Date in the source" },
        tests.Select(t => new string?[]
        {
            t.Id?.ToString(CultureInfo.InvariantCulture), t.TestDate.ToIsoDay(), t.TestType, t.ProtocolName,
            t.IsImported ? "Imported, not done in Olympus" : t.IsSigned ? "Signed" : "Complete, not signed", t.OverallResult, t.Physicist,
            t.IsImported ? null : t.SignedBy, t.IsImported ? null : t.SignedDate?.ToIsoDay(), t.IsSigned ? t.Version.ToString(CultureInfo.InvariantCulture) : null,
            t.ImportedText, t.OriginalDateText
        }));

    public static string FollowUpsCsv(IEnumerable<TestIssue> issues, bool withResolutions)
    {
        string?[] Row(string? resolution, params string?[] cells) => withResolutions ? cells.Append(resolution).ToArray() : cells;
        return CsvWriter.Build(Row("Resolution", "Test", "Severity", "Opened", "Site told", "Closed").Select(h => h!).ToArray(),
            issues.OrderBy(i => i.OpenedDate).Select(i =>
                Row(i.Resolution, i.TestName, i.Severity, i.OpenedDate.ToIsoDay(), i.NotifiedDate?.ToIsoDay(), i.ResolvedDate?.ToIsoDay() ?? "Open")));
    }

    public static string ServiceCsv(IEnumerable<ServiceCall> calls) => CsvWriter.Build(new[] { "Opened", "Closed", "Vendor", "Description" },
        calls.OrderBy(c => c.OpenedDate).Select(c => new[] { c.OpenedDisplay, c.ClosedDisplay, c.Vendor, c.Description }));

    /// <summary>The image list without any text that came from the images: those fields can name a patient.</summary>
    public static string ImagesCsv(IEnumerable<ImageSeries> images, IReadOnlyList<TestSession> tests) => CsvWriter.Build(
        new[] { "Acquired", "Scan setting", "Kind", "Modality", "Images", "Size (MB)", "Baseline", "Test" },
        images.OrderBy(i => i.AcquisitionDate).Select(i => new[]
        {
            i.AcquisitionDate?.ToIsoDay(), i.ScanSetting, i.Kind, i.Modality, i.ImageCount.ToString(CultureInfo.InvariantCulture),
            (i.SizeBytes / 1_000_000d).ToString("F1", CultureInfo.InvariantCulture), i.IsBaseline ? "Yes" : null,
            tests.FirstOrDefault(t => t.Id == i.TestSessionId) is { } test ? $"{test.TestType} {test.TestDate.ToIsoDay()}" : null
        }));

    /// <summary>
    /// Makes every file in a new temporary folder, reporting "Making 3 of 9: …", zips it and returns the ZIP. The folder is removed on
    /// every way out. A file that fails is left out and the contents page says why. Call it on the UI thread: a report's context is
    /// built there.
    /// </summary>
    public static async Task<(byte[] Zip, IReadOnlyList<PackedFile> Files)> BuildAsync(UnitHandoverSources s, IReadOnlyList<PackEntry> entries,
        IReadOnlyCollection<UnitReport> attached, IProgress<string>? progress, CancellationToken ct)
    {
        var folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
        try
        {
            var content = Path.Combine(folder, "content");
            await Task.Run(() =>
            {
                RemoveOld();
                Directory.CreateDirectory(content);
            }, ct);
            var files = new List<PackedFile>();
            long size = 0;
            for (var i = 0; i < entries.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report($"Making {i + 1} of {entries.Count}: {entries[i].Title}");
                var (problem, bytes) = await Make(entries[i], content, ct);
                size += bytes;
                if (size > MaxBytes) throw new InvalidOperationException("The files are more than 1 GB together. Choose fewer attached reports.");
                files.Add(new PackedFile(entries[i], null, problem));
            }

            progress?.Report("Writing the ZIP file…");
            var html = ContentsHtml(s, files, attached, DateTime.Now);
            var zip = await Task.Run(() => Zip(folder, content, files, html), ct);
            return (zip, files);
        }
        finally
        {
            await Task.Run(() => Cleanup.TryDeleteFolder(folder, "the temporary handover folder"), CancellationToken.None);
        }
    }

    /// <summary>Writes one file into the temporary folder: why it could not be made (null when it was), and its size.</summary>
    private static async Task<(string? Problem, long Bytes)> Make(PackEntry entry, string content, CancellationToken ct)
    {
        try
        {
            var bytes = await entry.Produce(ct);
            var path = Path.GetFullPath(Path.Combine(content, entry.Path));
            if (!GlobalConfig.IsUnder(path, content)) throw new InvalidOperationException("Its name is not a safe file name.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, bytes, ct);
            return (null, bytes.LongLength);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogService.Warn($"Unit handover: {entry.Path} was left out.", e);
            // This goes to another company: no path or other detail of this computer.
            return (e is InvalidOperationException ? e.Message : e is IOException or UnauthorizedAccessException ? "The file could not be read." : "Could not be made.", 0);
        }
    }

    /// <summary>Folders that a crash left behind, from before yesterday.</summary>
    private static void RemoveOld()
    {
        if (!Directory.Exists(Root)) return;
        foreach (var old in Directory.GetDirectories(Root).Where(f => Directory.GetCreationTimeUtc(f) < DateTime.UtcNow.AddDays(-1)))
            Cleanup.TryDeleteFolder(old, "an old handover folder");
    }

    private static byte[] Zip(string folder, string content, IReadOnlyList<PackedFile> files, string html)
    {
        var target = Path.Combine(folder, "handover.zip");
        using (var archive = ZipFile.Open(target, ZipArchiveMode.Create))
        {
            using (var writer = new StreamWriter(archive.CreateEntry(ContentsFile).Open(), new UTF8Encoding(false))) writer.Write(html);
            foreach (var file in files.Where(f => f.Problem is null)) archive.CreateEntryFromFile(Path.Combine(content, file.Entry.Path), file.Entry.Path);
        }

        return File.ReadAllBytes(target);
    }

    /// <summary>The contents page: the unit, every file with its date and note, the attached reports that stayed out, and what is never in a handover.</summary>
    public static string ContentsHtml(UnitHandoverSources s, IReadOnlyList<PackedFile> files, IReadOnlyCollection<UnitReport> attached, DateTime generated)
    {
        static string H(string? text) => WebUtility.HtmlEncode(text ?? string.Empty);
        var unit = s.Unit;
        var tests = TestsOf(s);
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>Unit history · ").Append(H(Units.LabelWithSerial(unit))).Append("</title>\n")
            .Append("<style>body{font-family:Lato,Segoe UI,Arial,sans-serif;font-size:14px;color:#111113;margin:32px}")
            .Append("h1{font-size:22px;margin:0}h2{font-size:15px;margin:24px 0 6px}p,li{color:#5F5F66;margin:4px 0}")
            .Append("table{border-collapse:collapse;width:100%}th,td{text-align:left;padding:4px 8px;border-bottom:1px solid #D4D4D8;vertical-align:top}")
            .Append("th{background:#F4F4F5}.warn{color:#B42318}</style></head><body>\n");
        html.Append("<h1>Unit history · ").Append(H(Units.LabelWithSerial(unit))).Append("</h1>\n");
        html.Append("<p>").Append(H(string.Join(" · ", new[]
        {
            s.Site.Name, unit.Modality, unit.Room is { Length: > 0 } room ? $"Room {room}" : null, unit.ManufactureDate is { } made ? $"Made {made.ToIsoDay()}" : null,
            unit.InstallDate is { } installed ? $"Installed {installed.ToIsoDay()}" : null
        }.Where(t => !string.IsNullOrWhiteSpace(t))))).Append("</p>\n");
        html.Append("<p>").Append(H($"{tests.Count.Plural("test")}: {tests.Count(t => t.IsSigned)} signed, "
                                    + $"{tests.Count(t => t is { IsSigned: false, IsImported: false })} complete and not signed (listed, without a report), "
                                    + $"{tests.Count(t => t.IsImported)} imported from before Olympus")).Append("</p>\n");
        html.Append("<p>").Append(H($"Generated {generated.ToString("g", CultureInfo.CurrentCulture)} by Olympus · {files.Count(f => f.Problem is null)} of {files.Count} files")).Append("</p>\n");

        foreach (var section in files.GroupBy(f => f.Entry.Section))
        {
            html.Append("<h2>").Append(H(section.Key)).Append("</h2>\n<table><tr><th>File</th><th>Title</th><th>Date</th><th>Notes</th></tr>\n");
            foreach (var file in section)
            {
                var e = file.Entry;
                var name = H(e.Path[(e.Path.IndexOf('/') + 1)..]);
                html.Append("<tr><td>")
                    .Append(file.Problem is not null ? name : $"<a href=\"{H(string.Join("/", e.Path.Split('/').Select(Uri.EscapeDataString)))}\">{name}</a>")
                    .Append("</td><td>").Append(H(e.Title)).Append("</td><td>").Append(H(e.Date?.ToIsoDay() ?? "—")).Append("</td><td>")
                    .Append(file.Problem is { } problem ? $"<span class=\"warn\">Not included: {H(problem)}</span>" : H(e.Note)).Append("</td></tr>\n");
            }

            html.Append("</table>\n");
        }

        if (s.AttachedReports.Count(r => !attached.Contains(r)) is > 0 and var others)
            html.Append("<p>").Append(H($"{others.Plural("more attached report")} of the unit {others.PluralWord("is", "are")} not in this file. Ask for {others.PluralWord("it", "them")} if needed."))
                .Append("</p>\n");
        html.Append("<h2>Left out</h2>\n<ul>");
        foreach (var item in LeftOut(s.WithResolutions)) html.Append("<li>").Append(H(item)).Append("</li>");
        html.Append("</ul>\n</body></html>\n");
        return html.ToString();
    }
}
