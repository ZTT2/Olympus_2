using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The X-ray room example suite (docs/examples/xray-room-suite) in a trial run: the testing dialog opens, shows and takes
/// a reading without hanging. Built the way <c>SuiteDraftViewModel.BuildTrialDialog</c> builds it.
/// </summary>
public class XRayRoomTrialRunTests
{
    private static string SuiteFile([System.Runtime.CompilerServices.CallerFilePath] string here = "")
    {
        var dir = Path.GetDirectoryName(here);
        while (dir is not null && !File.Exists(Path.Combine(dir, "Olympus_2.sln"))) dir = Path.GetDirectoryName(dir);
        return Path.Combine(dir!, "docs", "examples", "xray-room-suite", "xray-room.olympus-suite.json");
    }

    [AvaloniaFact]
    public void A_shared_page_is_drawn_on_its_first_reader_and_moves_when_that_test_is_not_performed()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var definition = SuiteJson.Read(File.ReadAllText(SuiteFile())).Definition!;
        var resolved = SuiteResolver.Resolve(definition, unit.Make, unit.Model, UnitAttributeReader.ValuesFor(unit));
        var assignment = new SuiteAssignment(new SuiteVersion { Id = 0 }, null, "trial", resolved.Make, resolved.Model, null,
            SuiteManager.GetSuiteByModality(Modalities.XRayRoom), resolved, null);
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved,
            TestSessionFactory.NewFromSuite(unit.id ?? 0, Modalities.XRayRoom, TestSession.TestTypes[0], DateTime.Today, null, assignment), false, SessionMode.Trial);

        // The collimation page is shared by the 9 collimation tests: drawn once, on the first of them.
        var readers = editor.Tests.Where(t => t.Pages.Any(p => p.Definition.Id == "collimation")).ToList();
        Assert.Equal(9, readers.Count);
        Assert.Single(readers, t => t.VisiblePages.Any(p => p.Definition.Id == "collimation"));
        Assert.Contains(readers[0].VisiblePages, p => p.Definition.Id == "collimation");
        var link = Assert.Single(readers[1].SharedPagesElsewhere, l => l.PageName == "Collimation, lightfield and PBL");
        Assert.Equal(readers[0].Name, link.HomeName);
        Assert.True(readers[1].HasSharedPagesElsewhere);

        // Marking the home test Not performed moves the page to the next reader.
        readers[0].NotPerformed = true;
        Assert.DoesNotContain(readers[0].VisiblePages, p => p.Definition.Id == "collimation");
        Assert.Contains(readers[1].VisiblePages, p => p.Definition.Id == "collimation");
        Assert.Contains(readers[0].SharedPagesElsewhere, l => l.HomeName == readers[1].Name);

        // An owned page stays on its own card.
        Assert.Contains(editor.Tests.Single(t => t.Definition.Id == "leakage").VisiblePages, p => p.Definition.Id == "leakage");
    }

    [AvaloniaFact]
    public void The_example_suite_opens_in_a_trial_run_on_a_siemens_unit()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        unit.Make = "Siemens";
        unit.Model = "Ysio Max";
        GlobalConfig.currentUser = null;

        var definition = SuiteJson.Read(File.ReadAllText(SuiteFile())).Definition!;
        var attributes = UnitAttributeReader.ValuesFor(unit);
        var resolved = SuiteResolver.Resolve(definition, unit.Make, unit.Model, attributes);
        var snapshot = UnitAttributeReader.ToSnapshot(attributes, UnitAttributeReader.UsedKeys(definition));
        var assignment = new SuiteAssignment(new SuiteVersion { Id = 0 }, null, "trial", resolved.Make, resolved.Model, null,
            SuiteManager.GetSuiteByModality(Modalities.XRayRoom), resolved, snapshot);
        var session = TestSessionFactory.NewFromSuite(unit.id ?? 0, Modalities.XRayRoom, TestSession.TestTypes[0], DateTime.Today, null, assignment);

        // Before the fix this took over 36 s (every reader's card drew the shared pages) and then crashed the app.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, session, false, SessionMode.Trial);
        var window = new Window { Width = 1400, Height = 1100, Content = new TestSessionEditorView { DataContext = editor } };
        window.Show();
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
        Assert.True(clock.ElapsedMilliseconds < 8000, $"The dialog took {clock.ElapsedMilliseconds} ms to draw its first frame");
        Dispatcher.UIThread.RunJobs();
        Assert.True(clock.ElapsedMilliseconds < 20000, $"The input pages took {clock.ElapsedMilliseconds} ms to fill in");

        Assert.True(editor.IsTrial);
        Assert.Equal(53, editor.Tests.Count);
        // One group tab per group; only the shown group's cards (and the pages they draw) are built.
        Assert.Equal(8, editor.TestGroups.Count);
        int DrawnPages() => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<InputPageEntryView>().Count();
        int Expected() => editor.VisibleTests.SelectMany(t => t.VisiblePages).Distinct().Count();
        Assert.Equal("X-Ray Tube Tests", editor.SelectedGroup!.Name);
        Assert.Equal(8, editor.VisibleTests.Count);
        Assert.Equal(Expected(), DrawnPages());
        Assert.True(DrawnPages() > 0);

        // The jump drop-down: picking a test in another group shows that group.
        editor.JumpTarget = editor.Tests.Single(t => t.Definition.Id == "leakage");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Shielding", editor.SelectedGroup!.Name);
        Assert.Null(editor.JumpTarget);
        Assert.Equal(Expected(), DrawnPages());
        window.Close();
    }
}
