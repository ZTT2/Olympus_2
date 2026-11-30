using System.Diagnostics;
using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Reporting;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The whole demonstration fleet on the practice defaults, as the app adds it: five facilities with photos, 200 and more units of
/// every modality with photos and reference models, one to three years of tests on the practice suites that evaluate cleanly
/// (about one in twenty with a failing result), and a report per modality that renders without formula errors.
/// </summary>
public class DemoDataFleetTests : IClassFixture<DemoDataFleetTests.Fleet>
{
    private static readonly DateTime Today = new(2026, 11, 30);

    /// <summary>A database with the practice defaults and the full demonstration fleet, added once (timed) for every test here.</summary>
    public sealed class Fleet : IDisposable
    {
        private readonly TestDatabase _db;

        public DemoDataResult Result { get; }
        public TimeSpan AddTime { get; }

        public Fleet()
        {
            TestEnvironment.UseInvariantNumbers();
            PracticeDefaults.Enabled = true;
            PracticeDefaults.ResetState();
            DemoDataService.FullFleet = true;
            try
            {
                _db = TestDatabase.Create(includeSuites: true, fromEmpty: true);
                _db.SkipAdminPasswordChange();
                GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
                var watch = Stopwatch.StartNew();
                Result = DemoDataService.Add(Today, includeImages: false);
                AddTime = watch.Elapsed;
            }
            finally
            {
                PracticeDefaults.Enabled = false;
                PracticeDefaults.ResetState();
                DemoDataService.FullFleet = false;
                GlobalConfig.currentUser = null;
            }
        }

        public void Use()
        {
            GlobalConfig.dbLocation_test = _db.Path;
            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        }

        public void Dispose()
        {
            GlobalConfig.currentUser = null;
            _db.Dispose();
        }
    }

    private readonly Fleet _fleet;

    public DemoDataFleetTests(Fleet fleet)
    {
        _fleet = fleet;
        TestEnvironment.UseInvariantNumbers();
        fleet.Use();
    }

    private static List<Units> DemoUnits() =>
        EquipmentManager.GetUnits().Where(u => u.SerialNumber!.StartsWith(DemoDataService.SerialPrefix, StringComparison.Ordinal)).ToList();

    private static List<TestSession> Sessions(IEnumerable<Units> units) =>
        units.SelectMany(u => TestManager.GetSessions(u.id!.Value)).Select(s => TestManager.GetSession(s.Id!.Value)!).ToList();

    [Fact]
    public void Five_facilities_and_200_units_of_every_modality_each_with_a_photo_and_a_reference_model()
    {
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine($"Demonstration Data added in {_fleet.AddTime.TotalSeconds:F1} s: {_fleet.Result.Message}");

        var sites = EquipmentManager.GetSites().Where(s => DemoDataService.Facilities.Any(f => f.Name == s.Name)).ToList();
        Assert.Equal(5, sites.Count);
        Assert.Equal(5, sites.Select(s => s.State).Distinct().Count());
        Assert.All(sites, s => Assert.NotNull(GlobalConfig.ResolveAssetFileIn(s.PhotoPath, GlobalConfig.assetsRoot)));
        Assert.Equal(5, _fleet.Result.Extras!.Facilities);
        Assert.Equal(10, _fleet.Result.Extras.Contacts);

        var units = DemoUnits();
        Assert.True(units.Count >= 200, _fleet.Result.Message);
        Assert.Equal(units.Count, _fleet.Result.Units);
        Assert.Equal(5, units.Select(u => u.SiteID).Distinct().Count());
        Assert.Equal(Modalities.All.OrderBy(m => m), units.Select(u => u.Modality!).Distinct().OrderBy(m => m));
        Assert.All(units, u => Assert.NotNull(GlobalConfig.ResolveAssetFileIn(u.PhotoPath, GlobalConfig.assetsRoot)));
        Assert.All(units, u => Assert.NotNull(u.ReferenceModelID));
        Assert.Equal(units.Count, units.Select(u => u.SerialNumber).Distinct().Count());
        // Several photo variants per unit type, so a fleet doesn't look like one unit copied.
        Assert.True(units.Select(u => u.PhotoPath).Distinct().Count() >= 40);
        output?.WriteLine(string.Join("; ", units.GroupBy(u => u.Modality).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")));
    }

    [Fact]
    public void Every_test_is_on_the_practice_suites_with_some_fails_some_in_progress_and_most_signed()
    {
        var units = DemoUnits();
        var sessions = Sessions(units);
        var practice = ReleaseManager.GetReleases().Single(r => r.Name == PracticeDefaults.ReleaseName);
        var originals = sessions.Where(s => s.RetestOfSessionId is null).ToList();

        Assert.All(originals, s => Assert.Equal(practice.Id, s.ReleaseId));
        Assert.All(units, u => Assert.InRange(originals.Count(s => s.UnitId == u.id), 1, 3));
        var failing = originals.Count(s => s.OverallResult == TestStatus.Fail);
        Assert.InRange(failing / (double)originals.Count, 0.03, 0.16);
        Assert.Contains(sessions, s => !s.IsComplete);
        Assert.True(sessions.Count(s => s.IsSigned) > sessions.Count / 2);
        Assert.Contains(sessions, s => s.Results.Any(r => r.Inputs.GetValueOrDefault(":markedNotPerformed") == "true"));
        Assert.Contains(sessions, s => s.Results.Any(r => r.Status == TestStatus.NotPerformed));
        Assert.NotEmpty(units.SelectMany(u => TestIssues.Get(u.id!.Value, includeResolved: true)));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{sessions.Count} tests ({originals.Count} full, {sessions.Count - originals.Count} retests), {failing} with a failing result, " +
            $"{sessions.Count(s => !s.IsComplete)} in progress, {sessions.Count(s => s.IsSigned)} signed");
    }

    [Fact]
    public void Every_test_re_evaluates_to_its_stored_results_with_no_incomplete_result_or_formula_error()
    {
        var problems = new List<string>();
        foreach (var session in Sessions(DemoUnits()).Where(s => s.RetestOfSessionId is null))
        {
            var resolved = ReleaseManager.AssignmentFor(session)!.Resolved!;
            var entries = new Dictionary<string, PageEntries>(StringComparer.Ordinal);
            var answers = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.Ordinal);
            var marked = new HashSet<string>(StringComparer.Ordinal);
            foreach (var result in session.Results)
            {
                var own = new Dictionary<string, string?>(StringComparer.Ordinal);
                foreach (var (key, value) in result.Inputs)
                {
                    if (key == ":markedNotPerformed") { marked.Add(result.TestId); continue; }
                    if (!PageKeys.TryParse(key, out var k)) { own[key] = value; continue; }
                    var e = entries.TryGetValue(k.Page, out var found) ? found : entries[k.Page] = new PageEntries();
                    if (k.Table is null) e.Cell(k.Cell!, value);
                    else e.TableCell(k.Table, k.Column!, k.Row!.Value, value);
                }
                if (own.Count > 0) answers[result.TestId] = own;
            }
            var unit = UnitAttributeReader.FromSnapshot(session.UnitAttributes, session.UnitType);
            var again = DemoDataService.Evaluate(resolved, entries, answers, marked, unit);
            var label = $"{session.UnitType} {session.OverrideMake} {session.TestDate:yyyy-MM-dd}";
            foreach (var r in again.Values)
            {
                if (r.Evaluation.Status == TestStatus.Incomplete) problems.Add($"{label} {r.TestId}: Incomplete ({r.Error?.Code} {r.Error?.Message})");
                else if (r.Error is { } error && r.Evaluation.Status != TestStatus.NotPerformed) problems.Add($"{label} {r.TestId}: {error.Code} {error.Message}");
            }
            foreach (var stored in session.Results)
                if (again.TryGetValue(stored.TestId, out var r) && r.Evaluation.Status != stored.Status)
                    problems.Add($"{label} {stored.TestId}: stored {stored.Status}, evaluates to {r.Evaluation.Status}");
        }
        Assert.True(problems.Count == 0, $"{problems.Count} problems:\n" + string.Join("\n", problems.Distinct().Take(60)));
    }

    [Fact]
    public async Task A_signed_report_of_every_modality_renders_with_its_release_template_and_no_formula_error()
    {
        var practice = ReleaseManager.GetReleases().Single(r => r.Name == PracticeDefaults.ReleaseName);
        var items = ReleaseManager.GetItems(practice.Id).ToDictionary(i => i.Modality, StringComparer.Ordinal);
        var units = DemoUnits();
        var sessions = Sessions(units);
        var problems = new List<string>();
        foreach (var modality in Modalities.All)
        {
            var session = sessions.Where(s => s.UnitType == modality && s.IsSigned && s.RetestOfSessionId is null)
                .OrderByDescending(s => s.OverallResult == TestStatus.Pass).ThenByDescending(s => s.TestDate).First();
            if (items[modality].TemplateVersionID is not null) Assert.NotNull(session.TemplateVersionID);
            var unit = units.Single(u => u.id == session.UnitId);
            var site = EquipmentManager.GetSite(unit.SiteID!.Value)!;
            var pdf = await TestReportService.GeneratePdfAsync(site, unit, session, new RenderOptions(), TestContext.Current.CancellationToken);
            var text = string.Join(" ", PdfText.PageTexts(pdf));
            if (Regex.Match(text, @"\b[EF]\d{3}\b") is { Success: true } m) problems.Add($"{modality}: '{m.Value}' in the report");
            if (!text.Contains(unit.SerialNumber!, StringComparison.Ordinal) && !text.Contains(site.Name!, StringComparison.Ordinal))
                problems.Add($"{modality}: the report names neither the unit nor the site");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void The_fleet_is_the_same_every_time()
    {
        var a = DemoDataService.Fleet(true);
        var b = DemoDataService.Fleet(true);
        Assert.Equal(a.Select(u => u.Serial), b.Select(u => u.Serial));
        Assert.Equal(a.Select(DemoDataService.PhotoFileFor), b.Select(DemoDataService.PhotoFileFor));
        Assert.True(a.Count >= 200);
        // Every model has readings, and every photo it may show ships with Olympus.
        var resources = typeof(DemoDataService).Assembly.GetManifestResourceNames().ToHashSet(StringComparer.Ordinal);
        foreach (var spec in DemoDataService.Specs)
        {
            Assert.All(spec.Cases, c => Assert.NotNull(DemoDataService.DemoReadings.Case(c)));
            Assert.All(spec.Variants, v => Assert.Contains($"DemoData.unit-{spec.Photo}-{v}.jpg", resources));
        }
        Assert.All(DemoDataService.Facilities, f => Assert.Contains("DemoData." + f.Photo, resources));
    }
}
