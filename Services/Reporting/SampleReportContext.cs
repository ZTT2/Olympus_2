using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services.Imaging;
using SkiaSharp;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Services.Reporting;

/// <summary>The sample data the report designer's canvas draws a template with (the scenario chips).</summary>
public enum SampleScenario
{
    /// <summary>A completed test with one failed result and its follow-up.</summary>
    Typical,

    /// <summary>A completed test where every result passes.</summary>
    AllPass,

    /// <summary>A draft with no readings: how a template looks before anything is recorded.</summary>
    NothingRecorded,

    /// <summary>A completed test with long names and notes, to show how a block wraps.</summary>
    LongText
}

/// <summary>
/// The sample data the report designer's canvas draws with: the context (<see cref="SampleReportContext.ForLayout"/> applied) and a
/// key that changes whenever the data changes, so a cached block picture drawn with other data is never shown.
/// </summary>
public sealed record SampleReport(ReportContext Context, string Key);

/// <summary>
/// A made-up test report context for the report designer's canvas (D289): a sample unit, site and signed test session of a
/// modality, filled from the demonstration reading cases (<see cref="DemoDataService"/>) on the modality's suite, so an MRI
/// template shows MRI readings and a CT template CT readings. Nothing is read from or written to the database except the suite
/// of the template's scope when the caller passes it; with no suite the practice suite built into Olympus is used.
/// <see cref="Build"/> makes the data (any thread); <see cref="ForLayout"/> adds what depends on the template's blocks (charts,
/// formulas, input pages, key images, template images) and must run on the UI thread (formulas are typeset there).
/// </summary>
public static class SampleReportContext
{
    /// <summary>The date of the sample test session.</summary>
    public static readonly DateTime SampleDate = new(2026, 10, 14, 9, 30, 0);

    /// <summary>The physicist of the sample test session.</summary>
    public const string SamplePhysicist = "Dana Whitfield, PhD, DABR";

    private static readonly ConcurrentDictionary<string, ResolvedSuite?> PracticeSuites = new(StringComparer.Ordinal);

    /// <summary>The modality a template scope draws with: the scope's modality, or CT for "Any" and unknown scopes.</summary>
    public static string ModalityOf(string? scope) =>
        Modalities.Normalize(scope) is { } m && Modalities.All.Contains(m) ? m : Modalities.CT;

    /// <summary>The practice suite built into Olympus for the modality, resolved for no make; null when it can't be read. Cached.</summary>
    public static ResolvedSuite? PracticeSuite(string modality) => PracticeSuites.GetOrAdd(modality, m =>
    {
        try
        {
            if (PracticeDefaults.Files.FirstOrDefault(f => f.Modality == m) is not { } file) return null;
            var read = SuiteJson.ReadFile(PracticeDefaults.ReadResource(file.SuiteFile));
            return read.Result.Ok && read.Result.Definition is { } definition ? SuiteResolver.Resolve(definition, null, null) : null;
        }
        catch (Exception ex)
        {
            LogService.Warn($"The practice suite of {m} could not be read for the report designer's sample data.", ex);
            return null;
        }
    });

    /// <summary>
    /// The sample data for the report designer's canvas: <paramref name="baseContext"/> (made with <see cref="Build"/>; the practice
    /// letterhead is <see cref="PracticeLetterhead"/>) prepared for <paramref name="layout"/>'s blocks, under <paramref name="key"/>.
    /// Null when it could not be made: the reason is logged, and the canvas then draws block cards.
    /// </summary>
    public static SampleReport? TryMake(Func<ReportContext> baseContext, ReportLayout layout, string key)
    {
        try
        {
            return new SampleReport(ForLayout(baseContext(), layout), key);
        }
        catch (Exception ex)
        {
            LogService.Warn("The sample data of the report designer's canvas could not be made; the canvas shows block cards.", ex);
            return null;
        }
    }

    /// <summary>The practice's letterhead for the sample data, or null (the sample letterhead) when it cannot be read.</summary>
    public static ReportLetterhead? PracticeLetterhead()
    {
        try
        {
            return PracticeBrandManager.LoadLetterhead();
        }
        catch (Exception ex)
        {
            LogService.Warn("The practice letterhead could not be read for the canvas's sample data; using a sample letterhead.", ex);
            return null;
        }
    }

    /// <summary>
    /// The sample context of a modality and scenario, without the bitmaps and input pages a template's blocks need (see
    /// <see cref="ForLayout"/>). <paramref name="suite"/> is the suite of the template's scope; null uses the practice suite.
    /// Seeded: the same arguments give the same data.
    /// </summary>
    public static ReportContext Build(string modality, SampleScenario scenario, ResolvedSuite? suite = null, ReportLetterhead? letterhead = null)
    {
        var unitType = ModalityOf(modality);
        suite ??= PracticeSuite(unitType);
        var spec = DemoDataService.Specs.FirstOrDefault(s => s.UnitType == unitType);
        var longText = scenario == SampleScenario.LongText;

        var site = new Sites
        {
            SiteID = 1,
            Name = longText ? "Riverside Regional Medical Center and Outpatient Imaging Pavilion, North Campus" : "Riverside Imaging Center",
            AddressLine1 = "1200 Harbor Way, Suite 300",
            City = "Portland",
            State = "OR",
            ZIP = "97209",
            Shortcode = "RIC"
        };
        var unit = new Units
        {
            id = 1,
            SiteID = 1,
            Modality = unitType,
            Make = spec?.Make ?? "Sample Make",
            Model = spec?.Model ?? "Sample Model",
            SerialNumber = "SN-" + (48213 + Math.Abs(StableHash(unitType)) % 40000),
            LocalID = Abbreviation(unitType) + "-2",
            Room = longText ? "Imaging suite 2, ground floor east wing (behind registration)" : "Imaging 2",
            Department = "Radiology",
            SoftwareVersion = "VB20A",
            InstallDate = SampleDate.AddYears(-4).AddMonths(-3)
        };

        var session = suite is null
            ? new TestSession { UnitType = unitType, TestDate = SampleDate, Physicist = SamplePhysicist, TestType = "Annual survey" }
            : TestSessionFactory.NewSample(unitType, "Annual survey", SampleDate, SamplePhysicist, suite);
        session.Id = 1;
        session.UnitId = 1;
        if (suite is not null && scenario != SampleScenario.NothingRecorded)
            Fill(session, suite, unitType, spec, fail: scenario is SampleScenario.Typical or SampleScenario.LongText);

        if (scenario == SampleScenario.NothingRecorded)
        {
            session.Status = TestSession.Draft;
            session.Notes = null;
        }
        else
        {
            session.Status = TestSession.Complete;
            session.OverallResult = TestStatus.Overall(session.CountedResults.Select(r => r.Status));
            session.SignedBy = SamplePhysicist;
            session.SignedCredentials = "PhD, DABR";
            session.SignedDate = SampleDate.AddDays(2);
        }
        if (longText) Lengthen(session);
        session.Instruments = DemoDataService.SampleInstruments(unitType, SampleDate);
        session = session.Counted();

        var previous = scenario == SampleScenario.NothingRecorded ? null : PreviousOf(session);
        var followUps = scenario == SampleScenario.NothingRecorded
            ? (IReadOnlyList<ReportFollowUp>)Array.Empty<ReportFollowUp>()
            : session.Results.Where(r => r.Status == TestStatus.Fail)
                .Select(r => new ReportFollowUp(r.TestName, "Major", true))
                .Append(new ReportFollowUp("Collimator light field alignment", "Minor", false))
                .ToList();

        return new ReportContext
        {
            Site = site,
            Unit = unit,
            Session = session,
            Suite = suite,
            ReleaseName = "Practice defaults",
            Previous = previous,
            FollowUps = followUps,
            UnitAttributes = UnitAttributeReader.FromSnapshot(session.UnitAttributes, unitType),
            Letterhead = letterhead is { Name: not null } ? letterhead : SampleLetterhead,
            SignedEmail = scenario == SampleScenario.NothingRecorded ? null : "dana.whitfield@example.org",
            // A peer review for {review.by} and {review.date} in the designer's preview (D306); no trainee, so no supervised line.
            Review = scenario == SampleScenario.NothingRecorded ? null : new ReportReview("Morgan Reyes", SampleDate.AddDays(1), null, null),
            PhysicistEmail = "dana.whitfield@example.org",
            UserName = "Dana Whitfield",
            UserCredentials = "PhD, DABR",
            Now = SampleDate.AddDays(2).AddHours(6)
        };
    }

    /// <summary>
    /// The context with what the template's blocks need: chart history and pictures (made-up history around the sample values),
    /// formula pictures, input pages, key images and the template's own images. Call on the UI thread.
    /// </summary>
    public static ReportContext ForLayout(ReportContext context, ReportLayout layout)
    {
        var blocks = ReportContextBuilder.AllBlocks(layout);
        var bitmaps = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var history = new Dictionary<string, IReadOnlyList<ReportHistoryPoint>>(StringComparer.Ordinal);
        var empty = context.Session.Status == TestSession.Draft;

        foreach (var block in blocks.Where(b => b.Type == "chart"))
        {
            var count = (int)Math.Clamp(block.Num("sessions") ?? 10, 2, 30);
            var passRate = string.Equals(block.Str("kind"), "passRate", StringComparison.OrdinalIgnoreCase);
            var points = empty ? new List<ReportHistoryPoint>() : HistoryOf(context, block.Str("testId"), passRate, count);
            history[block.Id] = points;
            var height = (int)Math.Clamp(block.Num("height") ?? 160, 40, 600);
            try
            {
                if (ReportContextBuilder.DrawChart(points, passRate, layout.Styles.Accent, height) is { } png) bitmaps["chart:" + block.Id] = png;
            }
            catch (Exception ex)
            {
                LogService.Warn($"The sample chart {block.Id} could not be drawn.", ex);
            }
        }

        IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<ReportPageTable>>> pages =
            new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<ReportPageTable>>>();
        if (context.Suite is { } suite)
        {
            ReportContextBuilder.PrepareFormulas(blocks, context.Session, suite, bitmaps);
            if (blocks.Any(b => b.Type == "readings" && b.Flag("showPages", true)))
            {
                try { pages = ReportContextBuilder.PagesOf(blocks, context.Session, suite); }
                catch (Exception ex) { LogService.Warn("The sample input pages could not be prepared.", ex); }
            }
        }
        ReportContextBuilder.AddTemplateImages(blocks, bitmaps);

        IReadOnlyDictionary<string, PageSlots>? slots = null;
        if (context.Suite is { Pages.Count: > 0 } paged)
        {
            try { slots = ReportPageData.SlotsOf(context.Session, paged); }
            catch (Exception ex) { LogService.Warn("The sample input page values could not be prepared.", ex); }
        }

        var keyImages = !empty && ReportContextBuilder.NeedsKeyImages(blocks) ? KeyImagesOf(context.Unit.Modality ?? "") : Array.Empty<ReportImage>();
        return context with { Bitmaps = bitmaps, History = history, Pages = pages, KeyImages = keyImages, Slots = slots, Layout = layout };
    }

    /// <summary>The block types <see cref="ForLayout"/> prepares data for.</summary>
    private static readonly HashSet<string> DataBlockTypes = new(StringComparer.Ordinal) { "chart", "formula", "readings", "image", "coverPage" };

    /// <summary>
    /// A key of what <see cref="ForLayout"/> reads from the layout (the chart, formula, readings, image and cover page blocks, the
    /// accent colour and whether key images are needed): two layouts with the same key get the same prepared data.
    /// </summary>
    public static string DataKey(ReportLayout layout)
    {
        var blocks = ReportContextBuilder.AllBlocks(layout);
        var data = new ReportLayout { Styles = new StyleSettings { Accent = layout.Styles.Accent } };
        data.Body.AddRange(blocks.Where(b => DataBlockTypes.Contains(b.Type)).Select(b => new ReportBlock { Type = b.Type, Id = b.Id, Props = b.Props }));
        var canonical = LayoutJson.Canonical(data) + (ReportContextBuilder.NeedsKeyImages(blocks) ? "|images" : "");
        return LayoutJson.ComputeHash(canonical);
    }

    /// <summary>The sample letterhead when the practice has none: a name and two contact lines, no logo.</summary>
    public static ReportLetterhead SampleLetterhead { get; } = new("Cascade Medical Physics",
        new[] { "4410 SW Macadam Ave, Portland, OR 97239", "(503) 555-0142 · physics@example.org" }, null);

    // ------------------------------------------------------------------ session

    private static void Fill(TestSession session, ResolvedSuite suite, string unitType, DemoDataService.DemoSpec? spec, bool fail)
    {
        var seed = 7000 + Math.Abs(StableHash(unitType)) % 1000;
        try
        {
            if (!DemoDataService.FillSample(session, suite, unitType, spec?.Cases ?? Array.Empty<string>(), seed, fail))
            {
                // No reading case fits the suite: made-up readings around each test's typical value.
                var random = new Random(seed);
                var inputs = suite.TestList.ToDictionary(t => t.Id, t => DemoDataService.MakeInputs(t, random, fail ? 0.4 : 0), StringComparer.Ordinal);
                DemoDataService.FillResults(session.Results, suite, inputs, null, session.UnitAttributes, unitType);
                session.Notes = "The evaluation identified no problems with this imaging system that would affect the quality of diagnostic " +
                                "images. This unit can be used for clinical studies.";
            }
        }
        catch (Exception ex)
        {
            LogService.Warn($"The sample readings of {unitType} could not be made; the canvas shows the tests without readings.", ex);
        }
        session.Notes = session.Notes?.Replace(" (Demonstration data.)", "", StringComparison.Ordinal);
        foreach (var r in session.Results.Where(r => r.Notes is not null))
            r.Notes = r.Notes!.Replace(" (demonstration data)", "", StringComparison.Ordinal);
    }

    private static void Lengthen(TestSession session)
    {
        session.Notes = (session.Notes ?? "") + " The unit was tested after the detector replacement in August; the service engineer " +
                        "recalibrated the gain and offset maps on site and the physicist repeated the uniformity, noise and dose " +
                        "measurements at every clinical protocol listed in the attached table. Results are compared with the " +
                        "acceptance test and with the last annual survey; trends are within the expected range.";
        foreach (var r in session.Results.Take(3))
            r.Notes = "Measured at the clinical protocol and at the vendor's reference protocol; the larger deviation is reported. " +
                      "Repeated twice after a warm-up scan with the same result.";
    }

    /// <summary>Last year's test: the same results about 2 % lower, a year earlier, every result passing.</summary>
    private static TestSession PreviousOf(TestSession session) => new()
    {
        Id = 0,
        UnitId = session.UnitId,
        UnitType = session.UnitType,
        TestDate = session.TestDate.AddYears(-1).AddDays(-9),
        TestType = "Annual survey",
        Physicist = session.Physicist,
        Status = TestSession.Complete,
        OverallResult = TestStatus.Pass,
        Results = session.Results.Select(r => new TestResult
        {
            TestId = r.TestId,
            TestName = r.TestName,
            Section = r.Section,
            Method = r.Method,
            ResultValue = r.ResultValue * 0.98,
            ResultUnit = r.ResultUnit,
            Decimals = r.Decimals,
            Status = r.Status == TestStatus.Fail ? TestStatus.Pass : r.Status,
            LimitMin = r.LimitMin,
            LimitMax = r.LimitMax,
            SortOrder = r.SortOrder
        }).ToList()
    };

    // ------------------------------------------------------------------ charts

    private static List<ReportHistoryPoint> HistoryOf(ReportContext context, string? testId, bool passRate, int count)
    {
        var points = new List<ReportHistoryPoint>();
        var n = Math.Min(count, 6);
        var random = new Random(31 + Math.Abs(StableHash(testId ?? "pass")) % 100);
        if (passRate)
        {
            for (var i = 0; i < n; i++)
            {
                var value = i == n - 1 ? PassRate(context.Session) : 88 + random.NextDouble() * 12;
                points.Add(new ReportHistoryPoint(context.Session.TestDate.AddYears(i - n + 1), Math.Round(value, 1), null));
            }
            return points;
        }

        var result = context.Session.Results.FirstOrDefault(r => string.Equals(r.TestId, testId, StringComparison.OrdinalIgnoreCase))
                     ?? context.Session.Results.FirstOrDefault(r => r.ResultValue is not null);
        if (result?.ResultValue is not { } now) return points;
        for (var i = 0; i < n; i++)
        {
            var last = i == n - 1;
            var value = last ? now : now * (0.96 + 0.06 * random.NextDouble());
            points.Add(new ReportHistoryPoint(context.Session.TestDate.AddYears(i - n + 1), value, last ? result.Status : TestStatus.Pass));
        }
        return points;
    }

    private static double PassRate(TestSession session)
    {
        var passed = session.Results.Count(r => r.Status == TestStatus.Pass);
        var judged = passed + session.Results.Count(r => r.Status == TestStatus.Fail);
        return judged == 0 ? 100 : 100.0 * passed / judged;
    }

    // ------------------------------------------------------------------ key images

    /// <summary>Two made-up phantom images (grey disc with inserts, drawn with SkiaSharp), captioned for the modality.</summary>
    private static IReadOnlyList<ReportImage> KeyImagesOf(string modality)
    {
        try
        {
            return new[]
            {
                new ReportImage(Phantom(0), $"{modality} phantom, uniformity section"),
                new ReportImage(Phantom(1), $"{modality} phantom, contrast section")
            };
        }
        catch (Exception ex)
        {
            LogService.Warn("The sample key images could not be drawn.", ex);
            return Array.Empty<ReportImage>();
        }
    }

    private static byte[] Phantom(int kind)
    {
        const int size = 256;
        using var surface = SKSurface.Create(new SKImageInfo(size, size));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Black);
        using var paint = new SKPaint { IsAntialias = true };
        paint.Color = new SKColor(0x6E, 0x6E, 0x6E);
        canvas.DrawCircle(size / 2f, size / 2f, size * 0.42f, paint);
        var random = new Random(11 + kind);
        for (var i = 0; i < 2600; i++)
        {
            paint.Color = new SKColor(0x80, 0x80, 0x80, (byte)random.Next(10, 40));
            var a = random.NextDouble() * Math.PI * 2;
            var r = Math.Sqrt(random.NextDouble()) * size * 0.4;
            canvas.DrawCircle((float)(size / 2 + Math.Cos(a) * r), (float)(size / 2 + Math.Sin(a) * r), 1.2f, paint);
        }
        if (kind == 1)
        {
            byte[] greys = { 0xA0, 0x90, 0x84, 0x7A };
            for (var i = 0; i < 4; i++)
            {
                paint.Color = new SKColor(greys[i], greys[i], greys[i]);
                var a = Math.PI / 2 * i + Math.PI / 4;
                canvas.DrawCircle((float)(size / 2 + Math.Cos(a) * size * 0.22), (float)(size / 2 + Math.Sin(a) * size * 0.22), size * 0.06f - i * 2, paint);
            }
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    // ------------------------------------------------------------------ helpers

    private static string Abbreviation(string modality) => modality switch
    {
        Modalities.CT => "CT",
        Modalities.MRI => "MR",
        Modalities.Ultrasound => "US",
        Modalities.DEXA => "BD",
        _ when modality.StartsWith("Mammo", StringComparison.Ordinal) => "MG",
        _ when modality.StartsWith("Fluoro", StringComparison.Ordinal) => "RF",
        _ when modality.StartsWith("Nuclear", StringComparison.Ordinal) => "NM",
        _ when modality.StartsWith("Dental", StringComparison.Ordinal) => "DX",
        _ => "XR"
    };

    /// <summary>A hash that is the same in every run (string.GetHashCode is randomised per process).</summary>
    private static int StableHash(string text)
    {
        unchecked
        {
            var hash = 17;
            foreach (var c in text) hash = hash * 31 + c;
            return hash & 0x7FFFFFFF;
        }
    }
}
