using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.SKCharts;
using Microsoft.Data.Sqlite;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services.Imaging;
using SkiaSharp;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// Builds the <see cref="ReportContext"/> of a test report on the UI thread: database reads, the typeset formula and
/// chart pictures, key images. It prepares only what the blocks of the template version's layout need, and a failure
/// preparing one optional item (a chart, a formula picture) is logged and leaves that entry out; the report is still made.
/// </summary>
public static class ReportContextBuilder
{
    private const int ChartWidth = 480;
    private const double FormulaFontSize = 11;
    private const double FormulaScale = 3;
    private static readonly ContentImageStore StepImages = new("TestSuites/images");
    private static readonly ContentImageStore TemplateImages = new("ReportTemplates/images");

    /// <summary>
    /// Builds the context for one test report: the resolved suite, protocol, release name, letterhead and current user
    /// always, and the previous test session, key images, follow-ups, chart history and bitmaps only when a block of
    /// <paramref name="layout"/> needs them. Call it on the UI thread.
    /// </summary>
    public static Task<ReportContext> CreateAsync(Sites site, Units unit, TestSession session, ReportLayout layout, CancellationToken ct) =>
        BuildAsync(site, unit, session, layout, typesetFormulas: true, ct);

    /// <summary>
    /// Builds the same context as <see cref="CreateAsync"/>, but does the database reads, charts and key images on the thread pool
    /// so a big test session does not hold up the window (RPT-05). Only the formula pictures are typeset back on the calling thread,
    /// which must be the UI thread (they need Avalonia's <c>RenderTargetBitmap</c>).
    /// </summary>
    public static async Task<ReportContext> CreateInBackgroundAsync(Sites site, Units unit, TestSession session, ReportLayout layout, CancellationToken ct)
    {
        var context = await Task.Run(() => BuildAsync(site, unit, session, layout, typesetFormulas: false, ct), ct);
        ct.ThrowIfCancellationRequested();
        if (context.Suite is null || context.Bitmaps is not Dictionary<string, byte[]> bitmaps) return context;
        PrepareFormulas(AllBlocks(layout), context.Session, context.Suite, bitmaps);
        return context;
    }

    private static async Task<ReportContext> BuildAsync(Sites site, Units unit, TestSession session, ReportLayout layout, bool typesetFormulas, CancellationToken ct)
    {
        // Every block, counter and token reads the rows that count: not those kept for tests the session's formula rules leave out (WP-69).
        session = session.Counted();
        var blocks = AllBlocks(layout);
        ResolvedSuite? suite = null;
        if (session.SuiteVersionId is not null)
        {
            try { suite = ReleaseManager.AssignmentFor(session)?.Resolved; }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogService.Warn("The suite version of the test session could not be read; making the report from the stored results.", ex);
                suite = null;
            }
        }

        var bitmaps = new Dictionary<string, byte[]>();
        var history = new Dictionary<string, IReadOnlyList<ReportHistoryPoint>>();

        TestSession? previous = null;
        var layoutText = LayoutJson.Write(layout);
        if (NeedsPrevious(blocks, layoutText))
            previous = Optional("the previous test session", () => unit.id is { } unitId
                ? TestManager.GetPreviousCompleted(unitId, session.Id, session.TestDate, sameUnit: true)?.Counted() : null);

        IReadOnlyList<ReportImage> keyImages = Array.Empty<ReportImage>();
        if (NeedsKeyImages(blocks) && session.Id is { } sessionId)
        {
            try { keyImages = await ReportImages.ForSessionAsync(sessionId, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogService.Warn("The key images of the test report could not be prepared; leaving them out.", ex);
            }
        }

        // TST.02: each test's photos print under the test in the readings block (with its notes).
        if (session.Id is { } photoSession && blocks.Any(b => b.Type == "readings" && b.Flag("showNotes", true)))
            AddTestPhotos(photoSession, bitmaps);

        IReadOnlyList<ReportFollowUp> followUps = Array.Empty<ReportFollowUp>();
        if (blocks.Any(b => b.Type is "followUps" or "failedTests"))
            followUps = Optional("the follow-ups", () => FollowUpsOf(session, unit)) ?? followUps;

        var charts = blocks.Where(b => b.Type == "chart").ToList();
        if (charts.Count > 0)
            PrepareCharts(charts, unit, session, suite, layout, history, bitmaps);

        if (suite is not null && typesetFormulas)
            PrepareFormulas(blocks, session, suite, bitmaps);

        IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<ReportPageTable>>> pages =
            new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<ReportPageTable>>>();
        if (suite is not null && blocks.Any(b => b.Type == "readings" && b.Flag("showPages", true)))
            pages = Optional("the input pages", () => PagesOf(blocks, session, suite)) ?? pages;

        AddTemplateImages(blocks, bitmaps);

        var (printedSite, printedUnit) = RecordedPlaces.For(session, site, unit);   // the unit and site the test names itself (Q72)
        var extras = Optional("the report's added data", () => ExtrasOf(blocks, layoutText, printedSite, unit, session, previous)) ?? new ReportExtras();

        var user = GlobalConfig.currentUser;
        var accounts = Optional("the user accounts", UserManager.GetUsers) ?? new List<User>();
        var signer = session.IsSigned ? UserNamed(accounts, session.SignedBy) : null;
        return new ReportContext
        {
            Site = printedSite,
            Unit = printedUnit,
            Session = session,
            Suite = suite,
            Protocol = Optional("the protocol", () => TestReportService.ProtocolFor(session)),
            ReleaseName = Optional("the release name", () => ReleaseManager.GetRelease(session.ReleaseId)?.Name),
            Previous = previous,
            FollowUps = followUps,
            History = history,
            Pages = pages,
            KeyImages = keyImages,
            UnitAttributes = Optional("the unit attributes", () => UnitAttributesOf(printedUnit, session)) ?? new Dictionary<string, UnitAttributeValue>(),
            Letterhead = Optional("the letterhead", PracticeBrandManager.LoadLetterhead) ?? ReportLetterhead.None,
            SignatureImage = signer is null ? null : Optional("the signature picture", () => UserSignatures.Default.Get(signer.UserId)),
            SignedEmail = signer?.EMail,
            Review = session.Id is { } reviewed ? Optional("the peer review", () => ReviewOf(reviewed)) : null,
            PhysicistEmail = UserNamed(accounts, session.Physicist)?.EMail,
            UserName = user?.DisplayName,
            UserCredentials = user?.Title,
            Now = DateTime.Now,
            Bitmaps = bitmaps,
            SessionUid = extras.SessionUid,
            StandardTexts = extras.StandardTexts,
            SinceLastVisit = extras.SinceLastVisit,
            Snippets = extras.Snippets,
            SiteLogo = extras.SiteLogo,
            SiteContact = extras.SiteContact
        };
    }

    /// <summary>
    /// The session's approved peer review (D306), or null: the newest review row when it is an approval, with the trainee who
    /// tested it when a supervised trainee asked for it. A self-approval (D326) names its author as "Ann Lee (self-approved)".
    /// </summary>
    internal static ReportReview? ReviewOf(int sessionId)
    {
        var standing = TestReviews.Standing(sessionId);
        return standing.Latest is { IsApproved: true } approved
            ? new ReportReview(approved.IsSelfApproved ? $"{approved.RequestedToName} (self-approved)" : approved.RequestedToName, approved.When,
                approved.Comment, standing.Supervised ? standing.TestedBy : null)
            : null;
    }

    /// <summary>The bitmap key of a test's photo number <paramref name="index"/> (from 0).</summary>
    internal static string TestPhotoKey(string testId, int index) => $"photo:{TestPhotos.KeyOf(testId)}:{index}";

    /// <summary>The picture files on each test of the session (TST.02) as bitmaps under <see cref="TestPhotoKey"/>; a failure leaves them out.</summary>
    private static void AddTestPhotos(int sessionId, Dictionary<string, byte[]> bitmaps)
    {
        try
        {
            foreach (var (test, files) in TestPhotos.For(sessionId))
            {
                var index = 0;
                foreach (var file in TestPhotos.PrintedPhotos(files))
                    if (RecordAttachments.Data(file.Id) is { Length: > 0 } data && ReportPhoto(data) is { } png)
                        bitmaps[$"photo:{test}:{index++}"] = png;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogService.Warn("The test photos of the report could not be read; leaving them out.", ex);
        }
    }

    /// <summary>A photo as a JPEG at most 1024 px wide for the report, or null when it can't be decoded.</summary>
    internal static byte[]? ReportPhoto(byte[] data)
    {
        using var decoded = SkiaSharp.SKBitmap.Decode(data);
        if (decoded is null) return null;
        var scale = Math.Min(1.0, 1024.0 / Math.Max(1, decoded.Width));
        using var sized = scale < 1
            ? decoded.Resize(new SkiaSharp.SKImageInfo((int)(decoded.Width * scale), Math.Max(1, (int)(decoded.Height * scale))),
                new SkiaSharp.SKSamplingOptions(SkiaSharp.SKFilterMode.Linear))
            : decoded.Copy();
        if (sized is null) return null;
        using var image = SkiaSharp.SKImage.FromBitmap(sized);
        using var encoded = image.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 85);
        return encoded?.ToArray();
    }

    // ------------------------------------------------------------------ blocks

    /// <summary>Every block of the header, body and footer, including the blocks inside columns.</summary>
    internal static List<ReportBlock> AllBlocks(ReportLayout layout)
    {
        var all = new List<ReportBlock>();
        void Walk(IEnumerable<ReportBlock> blocks)
        {
            foreach (var block in blocks)
            {
                all.Add(block);
                if (block.Children is { } columns)
                    foreach (var column in columns) Walk(column);
            }
        }
        Walk(layout.Header);
        Walk(layout.Body);
        Walk(layout.Footer);
        return all;
    }

    /// <summary>True when a key images block needs the session's images, or a block's <c>when</c> reads <c>{session.imageCount}</c>.</summary>
    internal static bool NeedsKeyImages(IEnumerable<ReportBlock> blocks) =>
        blocks.Any(b => b.Type == "keyImages"
                        || b.When.ContainsText("session.imageCount"));

    /// <summary>True when the layout needs the session's key images (see <see cref="NeedsKeyImages(IEnumerable{ReportBlock})"/>).</summary>
    internal static bool NeedsKeyImages(ReportLayout layout) => NeedsKeyImages(AllBlocks(layout));

    private static T? Optional<T>(string what, Func<T?> read)
    {
        try { return read(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogService.Warn($"The test report could not read {what}; leaving it out.", ex);
            return default;
        }
    }

    /// <summary>The account whose display name or username is <paramref name="name"/> (case ignored), or null.</summary>
    internal static User? UserNamed(IEnumerable<User> users, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var wanted = name.Trim();
        return users.FirstOrDefault(u => string.Equals(u.DisplayName?.Trim(), wanted, StringComparison.OrdinalIgnoreCase))
               ?? users.FirstOrDefault(u => string.Equals(u.Username?.Trim(), wanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The unit's attribute values for <c>{unit.key}</c>: read from the unit and its reference model now, with the values stored
    /// with the session (those the suite read when it was tested) taking their place.
    /// </summary>
    private static IReadOnlyDictionary<string, UnitAttributeValue> UnitAttributesOf(Units unit, TestSession session)
    {
        var values = new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal);
        foreach (var (key, value) in UnitAttributeReader.ValuesFor(unit)) values[key] = value;
        foreach (var (key, value) in UnitAttributeReader.FromSnapshot(session.UnitAttributes, session.UnitType))
            if (value.Value is not null || !values.ContainsKey(key)) values[key] = value;
        return values;
    }

    // ------------------------------------------------------------------ ideas wave RPT

    /// <summary>
    /// True when a block or token of the layout reads the previous test session: the summary table's previous or change column, the
    /// readings' previous column, the findings, failed-test and since-last-visit blocks, or a <c>{findings.…}</c> or
    /// <c>{previous.…}</c> token.
    /// </summary>
    internal static bool NeedsPrevious(IEnumerable<ReportBlock> blocks, string layoutText) =>
        blocks.Any(b => (b.Type == "summaryTable" && b.Strings("columns").Any(c => c is "previous" or "change"))
                        || (b.Type == "readings" && b.Flag("showPrevious"))
                        || b.Type is "findings" or "sinceLastVisit")
        || layoutText.Contains("{findings.", StringComparison.Ordinal) || layoutText.Contains("{previous.", StringComparison.Ordinal);

    private sealed record ReportExtras
    {
        public string? SessionUid { get; init; }
        public IReadOnlyDictionary<string, StandardFinding> StandardTexts { get; init; } = new Dictionary<string, StandardFinding>(StringComparer.OrdinalIgnoreCase);
        public ReportSinceLastVisit? SinceLastVisit { get; init; }
        public IReadOnlyDictionary<string, string> Snippets { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public byte[]? SiteLogo { get; init; }
        public ReportSiteContact? SiteContact { get; init; }
    }

    /// <summary>The data of the RPT blocks, each read only when a block or token needs it.</summary>
    private static ReportExtras ExtrasOf(List<ReportBlock> blocks, string layoutText, Sites site, Units unit, TestSession session, TestSession? previous)
    {
        var extras = new ReportExtras();
        if (blocks.Any(b => b.Type == "verifyQr") && session.Id is { } sessionId)
            extras = extras with
            {
                SessionUid = Optional("the test session's Uid", () => Db.Query("SELECT Uid FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", sessionId)).FirstOrDefault())
            };
        if (blocks.Any(b => b.Type == "failedTests" && b.Flag("showStandardText")))
            extras = extras with { StandardTexts = Optional("the standard findings", () => StandardTextsOf(session, unit)) ?? extras.StandardTexts };
        if (previous is not null && blocks.Any(b => b.Type == "sinceLastVisit"))
            extras = extras with { SinceLastVisit = Optional("the changes since the last visit", () => SinceLastVisitOf(site, unit, session, previous)) };
        if (blocks.Any(b => b.Type == "snippet"))
            extras = extras with { Snippets = Optional("the shared texts", ReportSnippets.TextsByName) ?? extras.Snippets };
        if (blocks.Any(b => b.Type == "coverPage" && b.Flag("useSiteLogo")) && !string.IsNullOrWhiteSpace(site.PhotoPath))
            extras = extras with { SiteLogo = Optional("the site's picture", () => SitePicture(site.PhotoPath)) };
        if (layoutText.Contains("{site.contact", StringComparison.Ordinal) && site.SiteID is { } siteId)
            extras = extras with { SiteContact = Optional("the site's contact", () => SiteContactOf(siteId)) };
        return extras;
    }

    private static IReadOnlyDictionary<string, StandardFinding> StandardTextsOf(TestSession session, Units unit)
    {
        var entries = StandardFindings.List().Where(e => StandardFindings.FitsModality(e, unit.Modality)).ToList();
        var result = new Dictionary<string, StandardFinding>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in session.Results.Where(r => r.Status == TestStatus.Fail || r.Status == TestStatus.Pass))
            if (entries.FirstOrDefault(e => StandardFindings.MatchesTest(e, r.TestId, r.TestName)) is { } entry)
                result[r.TestId] = entry;
        return result;
    }

    private static ReportSinceLastVisit SinceLastVisitOf(Sites site, Units unit, TestSession session, TestSession previous)
    {
        var from = previous.TestDate.Date;
        var to = session.TestDate.Date.AddDays(1);
        var issues = TestIssues.OfSameUnit(unit.id, session.Id);
        var opened = issues.Count(i => i.OpenedDate >= from && i.OpenedDate < to);
        var closed = issues.Count(i => i.ResolvedDate is { } d && d >= from && d < to);
        var added = site.SiteID is { } siteId
            ? Db.Query($"SELECT COUNT(*) FROM Units u WHERE {RecordedPlaces.NamedUid("Units", "u", "SiteID", "Sites")} IS (SELECT Uid FROM Sites WHERE ID = $s) " +
                       "AND u.InstallDate IS NOT NULL AND u.InstallDate >= $f AND u.InstallDate < $t",
                r => r.GetInt32(0), ("$s", siteId), ("$f", from.ToIsoDay()), ("$t", to.ToIsoDay())).FirstOrDefault()
            : 0;
        return new ReportSinceLastVisit(previous.TestDate, opened, closed, added);
    }

    private static byte[]? SitePicture(string? storedPath)
    {
        var path = GlobalConfig.ResolveAssetFileIn(storedPath, GlobalConfig.assetsRoot);
        return path is null ? null : System.IO.File.ReadAllBytes(path);
    }

    private static ReportSiteContact? SiteContactOf(int siteId)
    {
        var contacts = SiteContacts.NamingSite(siteId);
        var primary = contacts.FirstOrDefault(c => c.IsPrimary) ?? contacts.FirstOrDefault();
        return primary is null ? null : new ReportSiteContact(primary.Name, primary.Role, primary.Email, primary.Phone);
    }

    // ------------------------------------------------------------------ follow-ups

    private static IReadOnlyList<ReportFollowUp> FollowUpsOf(TestSession session, Units unit)
    {
        if (session.Id is not { } id) return Array.Empty<ReportFollowUp>();
        return TestIssues.Get(unit.id, includeResolved: true)
            .Where(i => i.SessionId == id)
            .Select(i => new ReportFollowUp(string.IsNullOrWhiteSpace(i.TestName) ? i.TestId : i.TestName, i.Severity, i.IsOpen, i.TestId))
            .ToList();
    }

    // ------------------------------------------------------------------ charts

    private static void PrepareCharts(List<ReportBlock> charts, Units unit, TestSession session, ResolvedSuite? suite,
        ReportLayout layout, Dictionary<string, IReadOnlyList<ReportHistoryPoint>> history, Dictionary<string, byte[]> bitmaps)
    {
        List<ResultPoint> stored;
        try { stored = unit.id is { } unitId ? TestManager.GetResults(new[] { unitId }, shownTo: session.Id, sameUnit: true) : new List<ResultPoint>(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogService.Warn("The test report could not read the history of the unit; leaving the charts out.", ex);
            return;
        }

        foreach (var block in charts)
        {
            try
            {
                var count = (int)Math.Clamp(block.Num("sessions") ?? 10, 2, 30);
                var passRate = string.Equals(block.Str("kind"), "passRate", StringComparison.OrdinalIgnoreCase);
                var testId = block.Str("testId");
                var points = passRate ? PassRatePoints(stored, session, count) : HistoryPoints(stored, session, suite, testId, count);
                history[block.Id] = points;

                var height = (int)Math.Clamp(block.Num("height") ?? 160, 40, 600);
                if (DrawChart(points, passRate, layout.Styles.Accent, height) is { } png) bitmaps["chart:" + block.Id] = png;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogService.Warn($"The chart {block.Id} of the test report could not be drawn; leaving it out.", ex);
            }
        }
    }

    /// <summary>
    /// The unit's completed sessions up to this one (oldest first) plus this one, newest <paramref name="count"/> of them,
    /// as (id, date, results). Sessions after it (a later date, or the same date and a higher id) are left out, so a
    /// report reprinted later shows the history as it was on its date (the imported tests of a signed one: <see cref="TestManager.ShownTo"/>).
    /// </summary>
    private static List<(int Id, DateTime Date, List<(string TestId, double? Value, string Status)> Results, string? Imported)> RecentSessions(
        List<ResultPoint> stored, TestSession session, int count)
    {
        // A session not saved yet sorts after every saved session of its date.
        var id = session.Id ?? int.MaxValue;
        var date = session.TestDate.Date;
        var sessions = stored.GroupBy(p => p.SessionId)
            .Where(g => g.Key != id)
            .Select(g => (Id: g.Key, Date: g.First().Date, Results: g.Select(p => (p.TestId, p.Value, p.Status)).ToList(), Imported: g.First().ImportedText))
            .Where(s => s.Date.Date < date || (s.Date.Date == date && (s.Id < id || s.Imported is not null)))
            .ToList();
        // The test being reported, as it is now (it may not be saved or complete yet).
        sessions.Add((id, session.TestDate, session.Results.Select(r => (r.TestId, r.ResultValue, r.Status)).ToList(), null));
        return sessions.OrderBy(s => s.Date.Date).ThenBy(s => s.Id).TakeLast(count).ToList();
    }

    private static List<ReportHistoryPoint> HistoryPoints(List<ResultPoint> stored, TestSession session, ResolvedSuite? suite,
        string? testId, int count)
    {
        var points = new List<ReportHistoryPoint>();
        if (string.IsNullOrWhiteSpace(testId)) return points;
        var ids = suite?.IdsOf(testId) ?? new[] { testId };
        foreach (var s in RecentSessions(stored, session, count))
        {
            var hit = s.Results.FirstOrDefault(r => ids.Contains(r.TestId, StringComparer.OrdinalIgnoreCase));
            if (hit.TestId is null)
            {
                // A for-each test (D119): its components' rows (testId@key) pool into one point, their mean.
                var rows = s.Results.Where(r => ids.Contains(ForEachKinds.BaseId(r.TestId), StringComparer.OrdinalIgnoreCase)
                    && ForEachKinds.IsInstanceId(r.TestId)).ToList();
                if (rows.Count == 0) continue;
                var values = rows.Where(r => r.Value is not null).Select(r => r.Value!.Value).ToList();
                var status = rows.Any(r => r.Status == TestStatus.Fail) ? TestStatus.Fail : rows[0].Status;
                points.Add(new ReportHistoryPoint(s.Date, values.Count > 0 ? values.Average() : null, status) { ImportedText = s.Imported });
                continue;
            }

            points.Add(new ReportHistoryPoint(s.Date, hit.Value, hit.Status) { ImportedText = s.Imported });
        }
        return points;
    }

    private static List<ReportHistoryPoint> PassRatePoints(List<ResultPoint> stored, TestSession session, int count)
    {
        var points = new List<ReportHistoryPoint>();
        foreach (var s in RecentSessions(stored, session, count))
        {
            var passed = s.Results.Count(r => r.Status == TestStatus.Pass);
            var judged = passed + s.Results.Count(r => r.Status == TestStatus.Fail);
            if (judged == 0) continue;
            points.Add(new ReportHistoryPoint(s.Date, 100.0 * passed / judged, null) { ImportedText = s.Imported });
        }
        return points;
    }

    /// <summary>Draws the points as a line chart off screen in the fixed report colours; null when there is nothing to draw.</summary>
    internal static byte[]? DrawChart(List<ReportHistoryPoint> points, bool passRate, string accentHex, int height)
    {
        var drawn = points.Where(p => p.Value.HasValue).ToList();
        if (drawn.Count == 0) return null;

        var line = SKColor.TryParse(accentHex, out var accent) ? accent : new SKColor(0x1F, 0x4E, 0x79);
        var ink = new SKColor(0x22, 0x22, 0x22);
        var grid = new SKColor(0xDD, 0xDD, 0xDD);
        var yAxis = new Axis
        {
            LabelsPaint = new SolidColorPaint(ink),
            SeparatorsPaint = new SolidColorPaint(grid, 1),
            Name = passRate ? "Passing tests (%)" : null,
            NamePaint = passRate ? new SolidColorPaint(ink) : null
        };
        if (passRate) { yAxis.MinLimit = 0; yAxis.MaxLimit = 100; }

        var chart = new SKCartesianChart
        {
            Width = ChartWidth,
            Height = height,
            Background = SKColors.White,
            Series = new ISeries[]
            {
                new LineSeries<double>
                {
                    Values = drawn.Select(p => p.Value!.Value).ToArray(),
                    Stroke = new SolidColorPaint(line, 2),
                    Fill = null,
                    GeometryStroke = new SolidColorPaint(line, 2),
                    GeometryFill = new SolidColorPaint(SKColors.White),
                    GeometrySize = 8
                },
                // Points of imported tests (Q37), over the line's own points; the block's line under the chart says what they are.
                new LineSeries<double?, LiveChartsCore.SkiaSharpView.Drawing.Geometries.RectangleGeometry>
                {
                    Values = drawn.Select(p => p.ImportedText is null ? null : p.Value).ToArray(),
                    Stroke = null,
                    Fill = null,
                    GeometryStroke = null,
                    GeometryFill = new SolidColorPaint(new SKColor(0x5F, 0x5F, 0x66)),
                    GeometrySize = 9
                }
            },
            XAxes = new[]
            {
                new Axis
                {
                    Labels = drawn.Select(p => p.Date.ToString("d", CultureInfo.CurrentCulture)).ToArray(),
                    LabelsPaint = new SolidColorPaint(ink),
                    SeparatorsPaint = new SolidColorPaint(grid, 1)
                }
            },
            YAxes = new[] { yAxis }
        };
        using var image = chart.GetImage();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    // ------------------------------------------------------------------ input pages

    /// <summary>The input pages every readings block with <c>showPages</c> prints, by block id then suite test id.</summary>
    internal static Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<ReportPageTable>>> PagesOf(
        IEnumerable<ReportBlock> blocks, TestSession session, ResolvedSuite suite)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<ReportPageTable>>>();
        var readings = blocks.Where(b => b.Type == "readings" && b.Flag("showPages", true)).ToList();
        if (readings.Count == 0 || suite.Pages.Count == 0) return result;

        var tests = suite.TestList;
        var analysis = PageReadAnalysis.Analyze(suite.Pages, tests);
        var slots = ReportPageData.SlotsOf(session, suite);

        foreach (var block in readings)
        {
            var sections = block.Strings("sections");
            var byTest = new Dictionary<string, IReadOnlyList<ReportPageTable>>(StringComparer.OrdinalIgnoreCase);
            var placed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var test in tests)
            {
                if (sections.Count > 0 && !sections.Contains(test.Section, StringComparer.OrdinalIgnoreCase)) continue;
                var list = new List<ReportPageTable>();
                foreach (var page in suite.Pages)
                {
                    var owned = page.Test is not null;
                    var mine = owned
                        ? string.Equals(page.Test, test.Id, StringComparison.OrdinalIgnoreCase)
                        : analysis.Readers.TryGetValue(page.Id, out var readers) && readers.Contains(test.Id);
                    if (!mine || !placed.Add(page.Id)) continue;
                    list.Add(PrintedPage(page, slots[page.Id]));
                }
                if (list.Count > 0) byTest[test.Id] = list;
            }
            result[block.Id] = byTest;
        }
        return result;
    }

    private static ReportPageTable PrintedPage(SuitePage page, PageSlots slots)
    {
        var grids = new List<ReportPageGrid>();
        foreach (var table in page.Tables)
        {
            var tableSlots = slots.Tables[table.Id];
            var columns = table.Columns.Select(c => new ReportPageColumn(c.Id, WithUnit(c.Label ?? c.Id, c.Unit), c.Kind)).ToList();
            var rows = new List<ReportPageRow>();
            foreach (var row in tableSlots.UsedRows)
            {
                var label = table.Rows.Mode == PageRows.Fixed
                    ? table.Rows.Labels is { } labels && row <= labels.Count ? labels[row - 1] : string.Empty
                    : row.ToString(CultureInfo.InvariantCulture);
                var cells = table.Columns.Select(c => ReportPageData.CellText(tableSlots.Cell(c.Id, row), c.Kind, c.Decimals,
                    PageGrid.ValueText(table, c, row))).ToList();
                rows.Add(new ReportPageRow(label, cells));
            }
            grids.Add(new ReportPageGrid(table.Label ?? table.Id, table.RowLabel ?? string.Empty, columns, rows));
        }

        var values = page.Cells.Select(c => new ReportPageValue(WithUnit(c.Label ?? c.Id, c.Unit),
            ReportPageData.CellText(slots.Cells[c.Id], c.Kind, c.Decimals, null))).ToList();
        return new ReportPageTable(page.Id, page.Name, grids, values);
    }

    internal static string WithUnit(string label, string? unit) => string.IsNullOrWhiteSpace(unit) ? label : $"{label} ({unit})";

    // ------------------------------------------------------------------ formula and step pictures

    internal static void PrepareFormulas(List<ReportBlock> blocks, TestSession session, ResolvedSuite suite, Dictionary<string, byte[]> bitmaps)
    {
        foreach (var block in blocks.Where(b => b.Type == "formula"))
        {
            // A for-each test's block names the suite test; its instances share the formula, so the first one is drawn (D119).
            if (block.Str("testId") is not { Length: > 0 } id
                || (suite.Find(id) ?? suite.Tests.FirstOrDefault(t => string.Equals(ForEachKinds.BaseId(t.Test.Id), id, StringComparison.OrdinalIgnoreCase))) is not { } test) continue;
            AddFormula(bitmaps, suite, session, test.Test, work: false);
            if (block.Flag("showWork")) AddFormula(bitmaps, suite, session, test.Test, work: true);

            // The renderer looks the picture up by the testId as the block wrote it, so a difference in case still finds it.
            foreach (var prefix in new[] { "formula:", "work:" })
                if (bitmaps.TryGetValue(prefix + test.Test.Id, out var png) && !bitmaps.ContainsKey(prefix + id))
                    bitmaps[prefix + id] = png;
        }

        foreach (var block in blocks.Where(b => b.Type == "readings"))
        {
            var sections = block.Strings("sections");
            foreach (var resolved in suite.Tests)
            {
                var test = resolved.Test;
                if (sections.Count > 0 && !sections.Contains(test.Section, StringComparer.OrdinalIgnoreCase)) continue;
                if (block.Flag("showFormula")) AddFormula(bitmaps, suite, session, test, work: false);
                if (block.Flag("showWork")) AddFormula(bitmaps, suite, session, test, work: true);
                if (block.Flag("showStepImages"))
                    foreach (var step in test.Walkthrough?.Steps ?? new List<WalkthroughStep>())
                        if (!string.IsNullOrWhiteSpace(step.Image))
                            AddStored(bitmaps, "step:" + step.Image, StepImages, step.Image);
            }
        }
    }

    /// <summary>Typesets a test's formula (or its shown work, with the reading values in place) to a picture, as View Suite does.</summary>
    private static void AddFormula(Dictionary<string, byte[]> bitmaps, ResolvedSuite suite, TestSession session, SuiteTest test, bool work)
    {
        var key = (work ? "work:" : "formula:") + test.Id;
        if (bitmaps.ContainsKey(key) || string.IsNullOrWhiteSpace(test.Formula)) return;
        try
        {
            var symbols = new ReportSymbols(test, suite, session);
            var node = FormulaTypesetter.TypesetOrRaw(test.Formula, symbols, substituteValues: work);
            bitmaps[key] = MathRenderer.RenderPng(node, FormulaFontSize, FormulaScale);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogService.Warn($"The formula picture of test {test.Id} could not be made; leaving it out.", ex);
        }
    }

    /// <summary>Adds the template images of the image and cover page blocks (<c>image:&lt;stored path&gt;</c>) to the bitmaps.</summary>
    internal static void AddTemplateImages(IEnumerable<ReportBlock> blocks, Dictionary<string, byte[]> bitmaps)
    {
        foreach (var block in blocks.Where(b => b.Type is "image" or "coverPage"))
            foreach (var name in new[] { "image", "logo", "background" })
                if (block.Str(name) is { Length: > 0 } stored)
                    AddStored(bitmaps, "image:" + stored, TemplateImages, stored);
    }

    /// <summary>Adds a stored image to the bitmaps; a missing or unreadable file means no entry.</summary>
    private static void AddStored(Dictionary<string, byte[]> bitmaps, string key, ContentImageStore store, string storedPath)
    {
        if (bitmaps.ContainsKey(key)) return;
        try
        {
            if (store.ReadBytes(storedPath) is { Length: > 0 } bytes) bitmaps[key] = bytes;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogService.Warn($"The picture {storedPath} could not be read; leaving it out.", ex);
        }
    }

    /// <summary>Symbols from the test's inputs and the suite constants; values from the test session's readings (shown work).</summary>
    internal sealed class ReportSymbols : IFormulaSymbols
    {
        private readonly SuiteTest _test;
        private readonly ResolvedSuite _suite;
        private readonly TestSession _session;

        public ReportSymbols(SuiteTest test, ResolvedSuite suite, TestSession session)
        {
            _test = test;
            _suite = suite;
            _session = session;
        }

        public string? SymbolFor(ReferencePath path)
        {
            var symbol = path.Kind switch
            {
                VariableKind.Input => _test.Inputs.FirstOrDefault(i => i.Id == path.Id)?.Symbol,
                VariableKind.Const => _suite.Constants.FirstOrDefault(c => c.Id == path.Id)?.Symbol,
                _ => null
            };
            return string.IsNullOrWhiteSpace(symbol) ? null : symbol;
        }

        /// <summary>
        /// The number a reference to an input stands for, as the formula evaluator reads it: a reading by position
        /// (<c>.2</c>, <c>.first</c>, <c>.last</c>) or a figure of all its readings (<c>.mean</c>, <c>.sd</c>, <c>.min</c>, ...).
        /// Null when it is not one number (no property on a multi-reading input, an unknown property, a reading not entered),
        /// so the report shows the symbol, never a wrong number.
        /// </summary>
        private static string? ReadingText(SuiteInput input, TestResult result, string? property)
        {
            var slots = ReadingKeys.ReadList(input, result.Inputs);
            var readings = slots.Select(ReadingKeys.ParseNumber).ToList();

            if (property is null)
                return input.IsMultiReading ? null : Text(readings.FirstOrDefault());

            if (property.Length > 0 && char.IsAsciiDigit(property[0]))
                return int.TryParse(property, NumberStyles.None, CultureInfo.InvariantCulture, out var position)
                       && position >= 1 && position <= readings.Count ? Text(readings[position - 1]) : null;

            switch (property.ToLowerInvariant())
            {
                case "first": return readings.Count > 0 ? Text(readings[0]) : null;
                case "last": return readings.Count > 0 ? Text(readings[^1]) : null;
                case "count": return readings.Count.ToString(CultureInfo.InvariantCulture);
            }

            if (readings.Count == 0 || readings.Any(r => r is null)) return null;
            var all = readings.Select(r => r!.Value).ToList();
            switch (property.ToLowerInvariant())
            {
                case "mean":
                case "average":
                    return input.IsMultiReading ? Text(FormulaMath.Mean(all)) : Text(all[0]);
                case "sd": return Text(FormulaMath.Sd(all));
                case "median": return Text(FormulaMath.Median(all));
                case "min": return Text(all.Min());
                case "max": return Text(all.Max());
                case "range": return Text(all.Max() - all.Min());
                case "sum": return Text(all.Sum());
                default: return null;
            }
        }

        private static string? Text(double? value) => value?.ToString("R", CultureInfo.InvariantCulture);

        private static string? Text(MathResult<double> result) => result.Ok ? Text(result.Value) : null;

        public string? ValueTextFor(ReferencePath path)
        {
            switch (path.Kind)
            {
                case VariableKind.Const:
                    return _suite.Constants.FirstOrDefault(c => c.Id == path.Id)?.Value.ToString("R", CultureInfo.InvariantCulture);
                case VariableKind.Input:
                {
                    var input = _test.Inputs.FirstOrDefault(i => i.Id == path.Id);
                    var result = _session.Results.FirstOrDefault(r => string.Equals(r.TestId, _test.Id, StringComparison.OrdinalIgnoreCase));
                    if (input is null || result is null) return null;
                    var property = path.Property;
                    if (string.Equals(property, "target", StringComparison.OrdinalIgnoreCase))
                        return result.Inputs.TryGetValue(ReadingKeys.TargetKey(input.Id), out var target) ? target : input.Nominal?.ToString("R", CultureInfo.InvariantCulture);
                    return ReadingText(input, result, property);
                }
                case VariableKind.Test:
                {
                    var other = _session.Results.FirstOrDefault(r => string.Equals(r.TestId, path.Id, StringComparison.OrdinalIgnoreCase));
                    return other?.ResultValue?.ToString("R", CultureInfo.InvariantCulture);
                }
                default:
                    return null;
            }
        }
    }
}
