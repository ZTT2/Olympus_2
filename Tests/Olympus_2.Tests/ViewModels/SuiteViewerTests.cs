using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The View Suite dialog: the resolved suite a unit gets for the signed-in user, read-only, and its button on the Testing tab.</summary>
public class SuiteViewerTests
{
    private static (TestDatabase Db, Sites Site) Setup()
    {
        var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestEnvironment.UseInvariantNumbers();
        var (site, _) = db.AddSiteAndUnit();
        return (db, site);
    }

    private static Units AddCt(Sites site, string make, string model, string serial)
    {
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.CT, Make = make, Model = model, SerialNumber = serial });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    private static UnitTestingViewModel Open(Sites site, Units unit, bool readOnly = false)
    {
        var testing = new UnitTestingViewModel(new DialogManager(), readOnly, (_, _, _) => { });
        testing.Load(unit, site);
        return testing;
    }

    /// <summary>The View Suite dialog's view model for the unit, with the texts the Testing tab shows.</summary>
    private static SuiteViewerViewModel Viewer(UnitTestingViewModel testing) =>
        new(new DialogManager(), testing.Assignment!.Assignment!, testing.AssignmentText, testing.NoticeText);

    /// <summary>Publishes a new CT suite version whose "Acme Medical" make layer patches the name of the first test, and pins the signed-in user to a release holding it.</summary>
    private static string PublishMakeLayerAndPin()
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        var latest = SuiteManager.GetLatestPublished(suite.Id)!;
        var draft = SuiteManager.CreateDraft(suite.Id, latest.Id);
        var definition = SuiteDefinition.FromJson(draft.Definition);
        definition.Overrides.Add(new OverrideLayer
        {
            Make = "Acme Medical",
            Ops = { new OverrideOp { Op = OverrideOp.Patch, Id = definition.Tests[0].Id, Set = new JsonObject { ["name"] = "Renamed by the make layer" } } }
        });
        SuiteManager.SaveDraft(draft.Id, definition);
        var published = SuiteManager.Publish(draft.Id, "Make layer", Array.Empty<string>());
        Assert.True(published.Published, string.Join("; ", published.Problems.Select(p => p.Message)));

        var versionId = SuiteManager.GetLatestPublished(suite.Id)!.Id;
        var release = ReleaseManager.CreateDraftRelease("Layer release", null, null);
        ReleaseManager.SaveDraftRelease(release.Id, release.Name, release.Notes, release.ReportTemplate,
            new[] { new ReleaseItem { Modality = "CT", SuiteVersionId = versionId } });
        Assert.True(ReleaseManager.PublishRelease(release.Id).Published);
        ReleaseManager.SetPin(GlobalConfig.currentUser!.UserId!.Value, release.Id);
        return definition.Tests[0].Id;
    }

    [AvaloniaFact]
    public void The_dialog_lists_the_seeded_suites_sections_and_tests_in_order_with_formulas_limits_and_walkthrough()
    {
        var (db, site) = Setup();
        using (db)
        {
            var unit = AddCt(site, "GE", "Revolution", "CT-1");
            var testing = Open(site, unit);
            var assignment = testing.Assignment!.Assignment!;
            var resolved = assignment.Resolved!.TestList;

            var viewer = Viewer(testing);

            Assert.Equal(assignment.SuiteName, viewer.Title);
            Assert.Equal($"Version {assignment.SuiteVersion.VersionNumber}", viewer.VersionText);
            Assert.Equal(assignment.Release!.Name, viewer.ReleaseName);
            Assert.Equal(testing.AssignmentText, viewer.AssignmentText);
            Assert.Equal(testing.NoticeText, viewer.NoticeText);

            // Sections in the order they first appear, tests in suite order.
            Assert.Equal(resolved.Select(t => t.Section).Distinct(StringComparer.OrdinalIgnoreCase), viewer.Sections.Select(s => s.Name));
            // Tests are grouped under their section, keeping suite order within each section (a suite may interleave sections).
            var expected = resolved.GroupBy(t => t.Section, StringComparer.OrdinalIgnoreCase).SelectMany(g => g).ToList();
            Assert.Equal(expected.Select(t => t.Id), viewer.Sections.SelectMany(s => s.Tests).Select(t => t.Id));
            Assert.Equal(resolved.Count, viewer.TestCount);
            Assert.Equal(expected.Select(t => t.Name), viewer.Sections.SelectMany(s => s.Tests).Select(t => t.Name));
            Assert.All(viewer.Sections, s => Assert.All(s.Tests, t => Assert.Equal(s.Name, t.Test.Section)));

            foreach (var shown in viewer.Sections.SelectMany(s => s.Tests))
            {
                var test = shown.Test;
                Assert.Equal(test.Formula ?? string.Empty, shown.Formula);
                Assert.Equal(!string.IsNullOrWhiteSpace(test.Formula), shown.HasFormula);
                Assert.Equal(test.Inputs.Count, shown.Inputs.Count);
                Assert.Equal(test.Walkthrough.Steps.Count, shown.Steps.Count);
                Assert.Equal(test.Walkthrough.Purpose ?? string.Empty, shown.Purpose);
            }

            Assert.Contains(viewer.Sections.SelectMany(s => s.Tests), t => t.HasFormula);
            Assert.Contains(viewer.Sections.SelectMany(s => s.Tests), t => t.HasLimits && t.LimitText.Length > 0);
            Assert.Contains(viewer.Sections.SelectMany(s => s.Tests), t => t.HasSteps);
            Assert.Contains(viewer.Sections.SelectMany(s => s.Tests), t => t.HasInputs && t.Inputs[0].Label.Length > 0);
        }
    }

    [AvaloniaFact]
    public void A_unit_with_a_matching_override_layer_sees_the_resolved_tests_and_the_layers_text()
    {
        var (db, site) = Setup();
        using (db)
        {
            var layeredUnit = AddCt(site, "Acme Medical", "Somatom", "CT-S");
            var otherUnit = AddCt(site, "Zeta Imaging", "Revolution", "CT-G");
            var firstId = PublishMakeLayerAndPin();

            var forLayered = Viewer(Open(site, layeredUnit));
            var forOther = Viewer(Open(site, otherUnit));

            var renamed = forLayered.Sections.SelectMany(s => s.Tests).Single(t => t.Id == firstId);
            Assert.Equal("Renamed by the make layer", renamed.Name);
            Assert.Contains("· overrides: Acme Medical", forLayered.AssignmentText);
            Assert.DoesNotContain("overrides:", forOther.AssignmentText);
            Assert.NotEqual("Renamed by the make layer", forOther.Sections.SelectMany(s => s.Tests).Single(t => t.Id == firstId).Name);
        }
    }

    [AvaloniaFact]
    public void A_unit_with_no_released_suite_cannot_open_View_Suite_and_the_tip_says_why()
    {
        var (db, site) = Setup();
        using (db)
        {
            var unit = AddCt(site, "GE", "Revolution", "CT-1");
            using (var c = db.Open()) AppSettings.Remove(c, AppSettings.DefaultReleaseId);

            var testing = Open(site, unit);

            Assert.False(testing.CanViewSuite);
            Assert.False(testing.ViewSuiteCommand.CanExecute(null));
            Assert.Equal(testing.Assignment!.DisabledReason, testing.ViewSuiteTip);
        }
    }

    [AvaloniaFact]
    public void View_Suite_command_still_works_for_a_read_only_view_model_though_the_button_is_hidden()
    {
        var (db, site) = Setup();
        using (db)
        {
            var unit = AddCt(site, "GE", "Revolution", "CT-1");

            var dialogs = new DialogManager();
            var testing = new UnitTestingViewModel(dialogs, true, (_, _, _) => { });
            testing.Load(unit, site);

            Assert.False(testing.CanEdit);
            Assert.True(testing.CanViewSuite);
            Assert.True(testing.ViewSuiteCommand.CanExecute(null));

            var (window, host) = DialogProbe.Show(dialogs);
            try
            {
                Assert.False(DialogProbe.IsOpen(host));
                testing.ViewSuiteCommand.Execute(null);
                Assert.True(DialogProbe.IsOpen(host));
                Assert.Contains(host.GetVisualDescendants().OfType<Avalonia.StyledElement>(), e => e.DataContext is SuiteViewerViewModel);
            }
            finally { window.Close(); }
        }
    }

    [Fact]
    public void An_informational_test_shows_Recorded_and_no_limits_and_a_test_without_a_formula_has_no_formula_block()
    {
        var informational = new SuiteTest
        {
            Id = "info", Name = "Informational", Kind = SuiteTest.Informational, Formula = "{x}", Limits = new SuiteLimits { Min = "0", Max = "5" },
            Inputs = { new SuiteInput { Id = "x", Label = "X", Unit = "mm", Nominal = 10 } }
        };
        var checklist = new SuiteTest { Id = "chk", Name = "Checklist", Kind = SuiteTest.Checklist };

        var shownInfo = new SuiteViewerTest(1, new ResolvedTest(informational, ResolvedOrigin.Base), Array.Empty<SuiteConstant>(), null, null);
        var shownChecklist = new SuiteViewerTest(2, new ResolvedTest(checklist, ResolvedOrigin.Make), Array.Empty<SuiteConstant>(), null, null);

        Assert.True(shownInfo.IsInformational);
        Assert.Contains("Recorded", shownInfo.KindText);
        Assert.False(shownInfo.HasLimits);
        Assert.Equal("X (mm) · target 10", shownInfo.Inputs.Single().Text);
        Assert.False(shownChecklist.HasFormula);
        Assert.Equal("All items pass", shownChecklist.LimitText);
        Assert.True(shownChecklist.HasLayerText);
    }

    [Fact]
    public void Limits_read_as_the_testing_dialog_shows_them_and_formula_limits_show_their_formulas()
    {
        var literal = new SuiteTest { Id = "a", Name = "A", ResultUnit = "%", Decimals = 2, Limits = new SuiteLimits { Min = "-5", Max = "5" } };
        var formula = new SuiteTest
        {
            Id = "b", Name = "B", Limits = new SuiteLimits { Min = "-0.05 times {x.target}", Max = "0.05 times {x.target}" }
        };
        var pass = new SuiteTest { Id = "c", Name = "C", Limits = new SuiteLimits { Pass = "{x} > 0" }, Criteria = "x is positive" };

        Assert.Equal(TestFormat.Limits(-5, 5, 2, "%"), SuiteViewerTest.LimitsOf(literal));
        Assert.Equal("minimum -0.05 times {x.target} · maximum 0.05 times {x.target}", SuiteViewerTest.LimitsOf(formula));
        Assert.Equal("x is positive", SuiteViewerTest.LimitsOf(pass));
    }

    [AvaloniaFact]
    public void The_dialog_draws_its_tests_and_typeset_formulas_when_shown()
    {
        var (db, site) = Setup();
        using (db)
        {
            var unit = AddCt(site, "GE", "Revolution", "CT-1");
            var viewer = Viewer(Open(site, unit));
            var window = new Window { Width = 1000, Height = 700, Content = viewer };
            window.DataTemplates.Add(new ViewLocator());
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var view = window.GetVisualDescendants().OfType<SuiteViewerView>().SingleOrDefault();
            Assert.NotNull(view);
            Assert.True(view!.Bounds.Width > 0 && view.Bounds.Height > 0, $"view bounds {view.Bounds}");

            var maths = view.GetVisualDescendants().OfType<MathBlock>().Where(m => m.IsEffectivelyVisible).ToList();
            Assert.NotEmpty(maths);
            Assert.All(maths, m => Assert.True(m.Bounds.Width > 0 && m.Bounds.Height > 0, $"formula bounds {m.Bounds} for {m.Formula}"));

            var firstName = viewer.Sections[0].Tests[0].Name;
            Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == firstName);
            Assert.Contains(view.GetVisualDescendants().OfType<Button>(), b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Close"));
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_Testing_tab_menu_has_a_View_suite_item_for_staff_and_hides_it_from_clients()
    {
        var (db, site) = Setup();
        using (db)
        {
            var unit = AddCt(site, "GE", "Revolution", "CT-1");
            foreach (var readOnly in new[] { false, true })
            {
                var testing = Open(site, unit, readOnly);
                var window = TestWindows.Show(new UnitTestingPanel { DataContext = testing }, 1000, 700);

                // View suite lives in the "..." menu of the toolbar (staff only).
                var more = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TestMoreButton");
                var menu = Assert.IsType<MenuFlyout>(more.Flyout);
                menu.ShowAt(more);
                Dispatcher.UIThread.RunJobs();
                var item = menu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "View suite"));
                // Read while the menu is open: its items are bound only while the flyout is attached.
                var (visible, enabled, command) = (item.IsVisible, item.IsEnabled, item.Command);
                menu.Hide();
                Assert.Equal(!readOnly, visible);
                if (!readOnly)
                {
                    Assert.True(enabled);
                    Assert.Same(testing.ViewSuiteCommand, command);
                }
                window.Close();
            }
        }
    }
}
