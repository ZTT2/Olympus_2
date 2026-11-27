using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Perf;

/// <summary>
/// WP-20 baselines for the test designer and the Test Suites page (WP-22a, WP-22b) on the X-ray room example suite as a draft
/// (20 input pages, 2 layers) among the seeded suites. Explicit: the default `dotnet test` skips them. Run:
///
///     dotnet Tests/Olympus_2.Tests/bin/Release/net10.0/Olympus_2.Tests.dll -explicit only -class "Olympus_2.Tests.Perf.BaselineDesignerTests" -diagnostics
/// </summary>
public sealed class BaselineDesignerTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly TestSuite _suite;
    private readonly SuiteVersion _draft;

    public BaselineDesignerTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        TestUsers.SignInAsAdmin(_db);
        TestEnvironment.UseInvariantNumbers();
        var published = StressData.PublishXRayRoomSuite();
        _suite = SuiteManager.GetSuiteByModality(Modalities.XRayRoom)!;
        _draft = SuiteManager.CreateDraft(_suite.Id, published.Id, replaceExistingDraft: true);
    }

    public void Dispose()
    {
        SuiteDraftViewModel.TimerFactory = null;
        SuiteDraftViewModel.ValidationTimerFactory = null;
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    /// <summary>The page with the X-ray room draft open (selected suite, then its draft version, as a click does).</summary>
    private TestSuitesViewModel OpenDraft()
    {
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == _suite.Id);
        page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == _draft.Id);
        Assert.NotNull(page.Draft);
        return page;
    }

    [AvaloniaFact(Explicit = true)]
    public void Test_suites_page_load_and_selection()
    {
        Baseline.Measure("WP-22b", "Test Suites page: load (no draft open)", () => new TestSuitesViewModel().Dispose());

        using var page = new TestSuitesViewModel();
        var other = page.List.Suites.First(s => s.Id != _suite.Id);
        // The selection cascade: another suite, then the X-ray room suite and its draft (opens the draft editor).
        Baseline.Measure("WP-22b", "Test Suites page: select the suite and open its draft (53 tests, 20 pages)", () =>
        {
            page.List.SelectedSuite = page.List.Suites.First(s => s.Id == _suite.Id);
            page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == _draft.Id);
        }, before: () => page.List.SelectedSuite = other);
        Baseline.Measure("WP-22b", "Test Suites page: select another suite (draft open on the first)", () => page.List.SelectedSuite = other,
            before: () =>
            {
                page.List.SelectedSuite = page.List.Suites.First(s => s.Id == _suite.Id);
                page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == _draft.Id);
            });
        Baseline.Measure("WP-22b", "Releases tab: refresh", () => page.Releases.Refresh());
    }

    [AvaloniaFact(Explicit = true)]
    public void Designer_edits()
    {
        // As in the app (WP-22a): the autosave, Problems strip and validation pause run on timers; these never tick, so a run times
        // one keystroke, and the validation the pause runs is timed on its own below.
        SuiteDraftViewModel.TimerFactory = () => new FakeTimer();
        SuiteDraftViewModel.ValidationTimerFactory = () => new FakeTimer();
        var page = OpenDraft();
        var draft = page.Draft!;

        // Test form: one keystroke in the selected test's name.
        draft.SelectedTest = draft.Tests[3];
        var n = 0;
        Baseline.Measure("WP-22a", "designer edit: test form (Name)", () => draft.Editor!.Name = "Edited " + n++);
        Baseline.Measure("WP-22a", "designer edit: validation after the pause (draft)", () => draft.EnsureValidated(),
            before: () => draft.Editor!.Name = "Edited " + n++);

        // Page editor: one keystroke in a table label of a shared page.
        var card = page.InputPages!;
        card.SelectedPage = card.Pages.First(p => p.Page.Test is null && p.Page.Tables.Count > 0);
        card.OpenCommand.Execute(null);
        var m = 0;
        Baseline.Measure("WP-22a", "designer edit: page editor (table label)", () => card.Editor!.Tables[0].Label = "Label " + m++);

        // Scope: one keystroke in a layer's test.
        var scope = page.Scope!;
        scope.SelectedLayer = scope.Layers.First();
        scope.SelectedTest = scope.Tests.First();
        var k = 0;
        Baseline.Measure("WP-22a", "designer edit: scope (layer test Name)", () => scope.Editor!.Name = "Layer " + k++);
        page.Dispose();
    }
}
