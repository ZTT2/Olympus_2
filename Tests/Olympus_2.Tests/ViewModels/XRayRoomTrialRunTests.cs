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
    public void A_shared_page_is_on_the_data_entry_tab_once_and_names_every_test_that_reads_it()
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

        // The collimation page is shared by the 9 collimation tests: one page on the Data Entry tab, naming all of them.
        var page = Assert.Single(editor.InputPages, p => p.Definition.Id == "collimation");
        var readers = editor.Tests.Where(t => t.Pages.Contains(page)).ToList();
        Assert.Equal(9, readers.Count);
        var usedBy = string.Join("\n", page.Tables.Select(t => t.UsedByTip).Append(page.CellsUsedByTip));
        Assert.All(readers, r => Assert.Contains(r.Name, usedBy));

        // Marking a reader Not performed keeps the shared page on the Data Entry tab, editable.
        readers[0].NotPerformed = true;
        Assert.Contains(page, editor.InputPages);
        Assert.False(page.IsReadOnly);

        // An owned page is listed too, used by its own test.
        var leakage = Assert.Single(editor.InputPages, p => p.Definition.Id == "leakage");
        Assert.Contains(leakage.Tables.Select(t => t.UsedByTip).Append(leakage.CellsUsedByTip),
            t => t.Contains(editor.Tests.Single(x => x.Definition.Id == "leakage").Name));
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

        // Before the fix this took over 36 s (every reader's card drew the shared pages) and then crashed the app;
        // the guard is structural (the drawn-page count below), not a wall-clock budget.
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, session, false, SessionMode.Trial);
        var window = new Window { Width = 1400, Height = 1100, Content = new TestSessionEditorView { DataContext = editor } };
        window.Show();
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
        Dispatcher.UIThread.RunJobs();

        Assert.True(editor.IsTrial);
        Assert.Equal(53, editor.Tests.Count);
        // The Data Entry tab first (it opens there): every input page drawn once. Then one section tab per section; only the
        // shown section's cards are built, and no card draws a page.
        Assert.Equal(8, editor.TestGroups.Count);
        Assert.True(editor.IsDataEntrySelected);
        int DrawnPages() => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<InputPageEntryView>().Count();
        Assert.Equal(editor.InputPages.Count, DrawnPages());
        Assert.Equal("X-Ray Tube Tests", editor.SelectedGroup!.Name);
        Assert.Equal(8, editor.VisibleTests.Count);
        int CardPages() => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<TestEntryCard>()
            .Sum(c => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(c).OfType<InputPageEntryView>().Count());

        // The jump drop-down: picking a test in another group shows that group.
        editor.JumpTarget = editor.Tests.Single(t => t.Definition.Id == "leakage");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Shielding", editor.SelectedGroup!.Name);
        Assert.False(editor.IsDataEntrySelected);
        Assert.Null(editor.JumpTarget);
        Assert.Equal(0, CardPages());
        Assert.Equal(editor.InputPages.Count, DrawnPages());
        window.Close();
    }
}
