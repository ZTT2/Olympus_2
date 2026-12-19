using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Perf;

/// <summary>
/// Timing checks on a practice-sized database (300 sites, 3,000 units, 30,000 test sessions, 600,000 results).
/// They are explicit: the default `dotnet test` skips them. To run them:
///
///     dotnet Tests/Olympus_2.Tests/bin/Debug/net10.0/Olympus_2.Tests.dll -explicit only -class "Olympus_2.Tests.Perf.PagePerfTests" -diagnostics
///
/// (run from the repository root after a build; `dotnet test` with the VSTest runner lists explicit facts as Skipped and cannot run them.)
/// Each fact reports its milliseconds as a diagnostic message and asserts under five seconds.
/// </summary>
public class PagePerfTests
{
    private const int LimitMs = 5000;

    private static T Measure<T>(string name, Func<T> build)
    {
        var watch = Stopwatch.StartNew();
        var result = build();
        watch.Stop();
        TestContext.Current.SendDiagnosticMessage($"{name}: {watch.ElapsedMilliseconds} ms");
        Assert.True(watch.ElapsedMilliseconds < LimitMs, $"{name} took {watch.ElapsedMilliseconds} ms (limit {LimitMs} ms)");
        return result;
    }

    private static TestDatabase FilledDatabase()
    {
        var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var watch = Stopwatch.StartNew();
        StressData.Fill(db);
        TestContext.Current.SendDiagnosticMessage($"StressData.Fill: {watch.ElapsedMilliseconds} ms");
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        return db;
    }

    [AvaloniaFact(Explicit = true)]
    public void Dashboard_opens_quickly_on_a_large_database()
    {
        using var db = FilledDatabase();
        try { Measure("DashboardViewModel", () => new DashboardViewModel()); }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact(Explicit = true)]
    public void Equipment_manager_opens_quickly_on_a_large_database()
    {
        using var db = FilledDatabase();
        try { Measure("EquipmentManagerViewModel", () => new EquipmentManagerViewModel()); }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact(Explicit = true)]
    public void Equipment_manager_selects_a_unit_quickly_on_a_large_database()
    {
        using var db = FilledDatabase();
        try
        {
            var page = new EquipmentManagerViewModel();
            Measure("EquipmentManagerViewModel select unit", () =>
            {
                page.SelectSite(GroupedRows.Items(page.SiteGroups).First().SiteID);
                page.SelectUnit(GroupedRows.Items(page.UnitGroups).First().id);
                return page;
            });
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact(Explicit = true)]
    public void Follow_ups_open_quickly_on_a_large_database()
    {
        using var db = FilledDatabase();
        try { Measure("FollowUpsViewModel", () => new FollowUpsViewModel()); }
        finally { GlobalConfig.currentUser = null; }
    }

    /// <summary>What every start pays: the schema step on a database that already exists and is fully migrated.</summary>
    [AvaloniaFact(Explicit = true)]
    public void Schema_check_is_quick_on_an_existing_large_database()
    {
        using (TestDatabase.Create())
            Measure("DatabaseSchema.EnsureCreated (small database)", () => { DatabaseSchema.EnsureCreated(); return 0; });

        using var db = FilledDatabase();
        DatabaseSchema.EnsureCreated();   // the filled database's one-off suite seed (an upgrade, not a normal start): not timed
        try { Measure("DatabaseSchema.EnsureCreated", () => { DatabaseSchema.EnsureCreated(); return 0; }); }
        finally { GlobalConfig.currentUser = null; }
    }
}
