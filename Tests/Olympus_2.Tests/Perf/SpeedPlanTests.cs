using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Imaging.Mpr;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Perf;

/// <summary>
/// The speed plan's harness (docs/speed/plan.md): start-up steps, the main page opens on the stress database
/// (300 sites, 3,000 units, 30,000 sessions) and window/level on a large frame. Explicit: the default run skips them.
/// Each page is timed twice: "total" runs every read on the calling thread (the work a page does), "UI thread"
/// sends the heavy reads to the pool as the desktop app does (what the user waits for before the window responds).
/// Run, after `dotnet build -c Release`, one class at a time:
///
///     dotnet Tests/Olympus_2.Tests/bin/Release/net10.0/Olympus_2.Tests.dll -explicit only -parallel none -class "Olympus_2.Tests.Perf.SpeedPlanTests"
///
/// Lines start with SPEED and also go to olympus-baselines.txt in the temp folder.
/// </summary>
public sealed class SpeedPlanTests
{
    private static void Time(string what, Action action, int runs = 3)
    {
        var first = Stopwatch.StartNew();
        action();
        first.Stop();
        var times = new List<double>();
        for (var i = 0; i < runs; i++)
        {
            var watch = Stopwatch.StartNew();
            action();
            watch.Stop();
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        Baseline.Report($"SPEED {what}: first={first.Elapsed.TotalMilliseconds:F0} ms median={times[times.Count / 2]:F0} ms");
    }

    private static void Page(string name, Func<object> open)
    {
        Time($"page {name} (total)", () => (open() as IDisposable)?.Dispose());
        var heavy = Loader.RunHeavyInline;
        Loader.RunHeavyInline = false;
        try { Time($"page {name} (UI thread)", () => (open() as IDisposable)?.Dispose()); }
        finally { Loader.RunHeavyInline = heavy; }
    }

    [AvaloniaFact(Explicit = true)]
    public void Start_up_steps_on_a_small_database()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Time("start-up: schema step (database already up to date)", () => DatabaseSchema.EnsureCreated());
        Time("start-up: test protocol files", TestProtocolService.EnsureFiles);
    }

    [AvaloniaFact(Explicit = true)]
    public void Start_up_and_pages_on_a_large_database()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        StressData.Fill(db);
        StressData.AddQc(db);
        DatabaseSchema.EnsureCreated();   // the one-off suite seed of the filled database, not timed
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            Time("start-up: schema step (3,000 units, up to date)", () => DatabaseSchema.EnsureCreated(), runs: 2);
            Page("Dashboard", () => new DashboardViewModel());
            Page("Equipment Manager", () => new EquipmentManagerViewModel());
            Page("Site Workspace", () => new SiteWorkspaceViewModel());
            Page("QC", () => new QualityControlViewModel());
            Page("Follow-ups", () => new FollowUpsViewModel());
            Page("Resources", () => new ResourceViewModel());
            Page("Shielding", () => new ShieldingViewModel());
            Page("Test Suites", () => new TestSuitesViewModel());
            Page("Settings", () => new SettingsViewModel());
            Page("Client Report Viewer", () => new ClientReportViewerViewModel());
        }
        finally { GlobalConfig.currentUser = null; }
    }

    /// <summary>Each Dashboard chart's own read on the 3,000-unit database, to find the slow ones.</summary>
    [Fact(Explicit = true)]
    public void Dashboard_charts_one_by_one_on_a_large_database()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        try
        {
            StressData.Fill(db);
            StressData.AddQc(db);
            DatabaseSchema.EnsureCreated();
            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
            var units = EquipmentManager.GetUnits();
            var sites = EquipmentManager.GetSites();
            var titles = new List<string>();
            DashboardCharts.Load(units, sites, DateTime.Today, t => { titles.Add(t); return false; });
            foreach (var title in titles)
                Time($"Dashboard chart {title}", () => DashboardCharts.Load(units, sites, DateTime.Today, t => t == title), runs: 2);

            // The QC page's cross-site list (QC Lens) step by step.
            var ids = units.Where(u => u.id is not null && !u.IsRetired).Select(u => u.id!.Value).ToList();
            Time("QC Lens: whole read", () => Olympus_2.Models.Qc.QcLensData.Read(DateTime.Today), runs: 2);
            Time("QC Lens: sites and units", () => Olympus_2.Services.SitesAndUnits.Read(), runs: 2);
            Time("QC Lens: standing of every unit", () => Olympus_2.Models.Qc.QualityControl.StandingFor(ids, DateTime.Today, DateTime.Today, withUnitRecords: false), runs: 2);
            Time("QC Lens: awaiting review", () => Olympus_2.Models.Qc.QcLensData.AwaitingReview(), runs: 2);
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [Fact(Explicit = true)]
    public void Window_level_on_a_large_frame()
    {
        const int size = 3000;
        var random = new Random(1);
        var values = new float[size * size];
        for (var i = 0; i < values.Length; i++) values[i] = random.Next(0, 4096);
        var frame = new ImageFrame(size, size, values);
        var centre = 2000.0;
        Time("W/L: one drag step, 3000 x 3000 frame (ToBgra)", () => ImageRenderer.ToBgra(frame, new WindowLevel(centre++, 1500), false), runs: 5);
        var small = new ImageFrame(512, 512, values.AsSpan(0, 512 * 512).ToArray());
        Time("W/L: one drag step, 512 x 512 frame (ToBgra)", () => ImageRenderer.ToBgra(small, new WindowLevel(centre++, 1500), false), runs: 5);
    }

    [Fact(Explicit = true)]
    public void Mpr_on_a_200_slice_ct()
    {
        const int size = 512, slices = 200;
        var random = new Random(2);
        var frames = new List<ImageFrame>();
        for (var k = 0; k < slices; k++)
        {
            var values = new float[size * size];
            for (var i = 0; i < values.Length; i++) values[i] = random.Next(-1024, 2000);
            frames.Add(new ImageFrame(size, size, values)
            {
                RowSpacingMm = 0.7, ColumnSpacingMm = 0.7, Position = [0, 0, k * 1.0], Orientation = [1, 0, 0, 0, 1, 0],
            });
        }

        MprVolume? volume = null;
        Time("MPR: build the volume (512 x 512 x 200)", () => volume = MprVolume.Build(frames).Volume, runs: 2);
        var centre = volume!.Centre;
        var u = new MprVector(1, 0, 0);
        var v = new MprVector(0, 0.6, 0.8);   // an oblique plane
        var plane = new MprPlane(centre, u, v, 0.7, size, size);
        Time("MPR: oblique plane, one sample", () => MprRenderer.Render(volume, plane), runs: 5);
        Time("MPR: oblique plane, 20 mm MIP slab", () => MprRenderer.Render(volume, plane, 20, MprSlabMode.Maximum), runs: 3);
    }
}
