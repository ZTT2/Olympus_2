using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The shielding verification editor's one load after it opens (the instrument inventory, re-read after a check source is saved), a failed save, and its result colours following the theme.</summary>
public class ShieldingVerificationLoadFailureTests
{
    private sealed class RestoreTheme : IDisposable
    {
        private readonly string _theme = UiScaleService.Settings.Theme;
        public void Dispose() => ThemeService.Apply(_theme);
    }

    private static (ShieldingDesign Design, TestInstrument Source, Sites Site, Units Unit) Seed(TestDatabase db)
    {
        var (site, unit) = db.AddSiteAndUnit();
        var floorplan = new FloorplanModel();
        var wall = new FloorplanWall { Id = "w1", X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North" };
        floorplan.Walls.Add(wall);
        var designId = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
            FloorplanData = floorplan.ToJson(),
            Barriers = { new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in", RequiredLeadEquivalent = 0.9 } }
        });
        var source = new TestInstrument
        {
            Name = "Cs-137 check source", Category = TestInstrument.CheckSourceCategory, SerialNumber = "CS-1", Nuclide = "Cs-137",
            Activity = 20000, ActivityUnit = ActivityUnits.MicroCurie, ActivityReferenceDate = new DateTime(2020, 1, 1),
            CalibrationDue = DateTime.Today.AddYears(1)
        };
        InstrumentManager.Save(source);
        return (ShieldingManager.GetDesign(designId)!, source, site, unit);
    }

    private static void SignIn(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    [AvaloniaFact]
    public void Result_brushes_follow_a_theme_change()
    {
        using var restore = new RestoreTheme();
        using var db = TestDatabase.Create();
        var window = new Window { Width = 200, Height = 200, Content = new Border() };
        window.Show();
        try
        {
            SignIn(db);
            ThemeService.Apply("Dark");
            Dispatcher.UIThread.RunJobs();
            var (design, _, site, unit) = Seed(db);
            var editor = new ShieldingVerificationEditorViewModel(new DialogManager(), site, unit, design, null);
            editor.SelectedCheckSource = editor.CheckSources.Single();
            editor.IsPlacingPoints = true;
            var wall = editor.Floorplan.Walls.Single();
            editor.PickCommand.Execute(new FloorplanPick(new Point(1, 0), wall));
            var failed = editor.SelectedPoint!;
            failed.OpenReadingText = "100";
            failed.ShieldedReadingText = "98";
            editor.PickCommand.Execute(new FloorplanPick(new Point(2, 0), wall));
            var passed = editor.SelectedPoint!;
            passed.OpenReadingText = "100";
            passed.ShieldedReadingText = "80";
            Assert.Equal(VerificationResults.Fail, failed.Result);
            Assert.Equal(VerificationResults.Pass, passed.Result);
            var barrier = editor.Barriers[0];
            var item = barrier.Inspection.Items[0];

            var raised = new List<string>();
            void Track(string owner, INotifyPropertyChanged o) => o.PropertyChanged += (_, e) => raised.Add($"{owner}.{e.PropertyName}");
            Track("editor", editor);
            Track("barrier", barrier);
            Track("failed", failed);
            Track("passed", passed);
            Track("item", item);
            var darkPass = ((ISolidColorBrush)passed.ResultBrush).Color;
            var darkOverall = ((ISolidColorBrush)editor.OverallBrush).Color;

            ThemeService.Apply("Light");
            Dispatcher.UIThread.RunJobs();

            foreach (var name in new[]
                     {
                         "editor.OverallBrush", "editor.OverallForegroundBrush", "barrier.ResultBrush", "failed.ResultBrush",
                         "failed.ResultForegroundBrush", "passed.ResultBrush", "passed.ResultForegroundBrush", "item.ResultBrush"
                     })
                Assert.Contains(name, raised);
            var lightPass = ((ISolidColorBrush)passed.ResultBrush).Color;
            Assert.NotEqual(darkPass, lightPass);
            Assert.Equal(((ISolidColorBrush)FloorplanMarkerRenderer.PassBrush).Color, lightPass);
            Assert.NotEqual(darkOverall, ((ISolidColorBrush)editor.OverallBrush).Color);
            GC.KeepAlive(editor);
        }
        finally
        {
            GlobalConfig.currentUser = null;
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Verification_editor_shows_the_planner_for_the_inventory_after_a_retry_delivers_it()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(db);
            var (design, source, site, unit) = Seed(db);
            ShieldingVerification Existing()
            {
                var v = new ShieldingVerification
                {
                    DesignId = design.DesignID ?? 0, UnitId = unit.id ?? 0, Date = DateTime.Today, Background = 0.1,
                    Barriers = ShieldingVerificationManager.BarriersFromDesign(design, false)
                };
                v.UseCheckSource(source);
                return v;
            }

            var working = new ShieldingVerificationEditorViewModel(new DialogManager(), site, unit, design, Existing());
            Assert.False(working.Loading.HasError);
            var expected = Assert.Single(working.PlannerRows).StrongEnough;
            Assert.Contains(source.Name!, expected);

            db.RenameTable("TestInstruments", "TestInstruments_x");
            var editor = new ShieldingVerificationEditorViewModel(new DialogManager(), site, unit, design, Existing());
            Assert.True(editor.Loading.HasError);
            Assert.Equal("None in the inventory", Assert.Single(editor.PlannerRows).StrongEnough);

            db.RenameTable("TestInstruments_x", "TestInstruments");
            editor.Loading.RetryCommand.Execute(null);

            Assert.False(editor.Loading.HasError);
            Assert.Equal(expected, Assert.Single(editor.PlannerRows).StrongEnough);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_failed_save_leaves_the_status_as_it_was_and_shows_the_message()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(db);
            var (design, _, site, unit) = Seed(db);
            var existing = new ShieldingVerification
            {
                DesignId = design.DesignID ?? 0, UnitId = unit.id ?? 0, Date = DateTime.Today, Status = VerificationStatuses.Complete,
                Barriers = ShieldingVerificationManager.BarriersFromDesign(design, false)
            };
            var editor = new ShieldingVerificationEditorViewModel(new DialogManager(), site, unit, design, existing);

            db.RenameTable("ShieldingVerifications", "ShieldingVerifications_x");
            Assert.False(editor.Save(VerificationStatuses.Draft));

            Assert.Equal(VerificationStatuses.Complete, editor.Verification.Status);
            Assert.Equal("Could not save the verification.", editor.ValidationMessage);
            Assert.False(editor.HasSaved);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Verification_editor_keeps_its_instruments_and_shows_an_error_when_the_inventory_reload_fails()
    {
        using var db = TestDatabase.Create();
        try
        {
            db.SkipAdminPasswordChange();
            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
            var (site, unit) = db.AddSiteAndUnit();
            var designId = ShieldingManager.AddDesign(new ShieldingDesign
            {
                UnitID = unit.id, Name = "Rad Room", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
                FloorplanData = new FloorplanModel().ToJson(),
                Barriers = { new ShieldingBarrier { Name = "Floor", Material = "Concrete", Thickness = "6 in" } }
            });
            var source = new TestInstrument
            {
                Name = "Cs-137 check source", Category = TestInstrument.CheckSourceCategory, SerialNumber = "CS-1", Nuclide = "Cs-137",
                Activity = 10, ActivityUnit = ActivityUnits.MicroCurie, ActivityReferenceDate = new DateTime(2020, 1, 1),
                CalibrationDue = DateTime.Today.AddYears(1)
            };
            InstrumentManager.Save(source);

            var editor = new ShieldingVerificationEditorViewModel(new DialogManager(), site, unit, ShieldingManager.GetDesign(designId)!, null);
            Assert.Single(editor.CheckSources);
            Assert.False(editor.Loading.HasError);

            db.RenameTable("TestInstruments", "TestInstruments_x");
            editor.CheckSourceSaved(null);

            Assert.Single(editor.CheckSources);
            Assert.True(editor.Loading.HasError);

            db.RenameTable("TestInstruments_x", "TestInstruments");
            editor.Loading.RetryCommand.Execute(null);

            Assert.Single(editor.CheckSources);
            Assert.False(editor.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
