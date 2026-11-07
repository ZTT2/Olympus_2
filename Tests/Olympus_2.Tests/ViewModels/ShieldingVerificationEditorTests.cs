using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The shielding verification editor (phase 7): setup, planner, points on the floorplan, live results, Draft → Complete → Signed.</summary>
public class ShieldingVerificationEditorTests
{
    private sealed class Fixture : IDisposable
    {
        public required TestDatabase Db { get; init; }
        public required Sites Site { get; init; }
        public required Units Unit { get; init; }
        public required ShieldingDesign Design { get; init; }
        public required FloorplanWall Wall { get; init; }
        public required TestInstrument Source { get; init; }
        public required TestInstrument Meter { get; init; }
        public required TestInstrument ExpiredMeter { get; init; }

        public ShieldingVerificationEditorViewModel Editor(ShieldingVerification? existing = null) =>
            new(new DialogManager(), Site, Unit, Design, existing);

        public void Dispose()
        {
            GlobalConfig.currentUser = null;
            Db.Dispose();
        }
    }

    private static Fixture Create(bool signIn = true)
    {
        var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        if (signIn) GlobalConfig.currentUser = new UserManager().GetUsers().Single(u => u.Username == "Admin");
        var (site, unit) = db.AddSiteAndUnit();

        var floorplan = new FloorplanModel();
        var wall = new FloorplanWall { Id = "w1", X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North" };
        floorplan.Walls.Add(wall);
        var manager = new ShieldingManager();
        var id = manager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
            FloorplanData = floorplan.ToJson(),
            Barriers =
            {
                new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in", RequiredLeadEquivalent = 0.9 },
                new ShieldingBarrier { Name = "Floor", Material = "Concrete", Thickness = "6 in" }
            }
        });

        var source = new TestInstrument
        {
            Name = "Cs-137 check source", Category = TestInstrument.CheckSourceCategory, SerialNumber = "CS-1", Nuclide = "Cs-137",
            Activity = 10, ActivityUnit = ActivityUnits.MicroCurie, ActivityReferenceDate = new DateTime(2020, 1, 1),
            CalibrationDue = DateTime.Today.AddYears(1)
        };
        InstrumentManager.Save(source);
        var meter = new TestInstrument
        {
            Name = "Fluke 451P", Category = TestInstrument.SurveyMeterCategory, SerialNumber = "451-1", MaxReading = 50000,
            ReadingUnit = ReadingUnits.MicroSievertPerHour, CalibrationDate = DateTime.Today.AddMonths(-2), CalibrationDue = DateTime.Today.AddMonths(10)
        };
        InstrumentManager.Save(meter);
        var expired = new TestInstrument
        {
            Name = "Old meter", Category = TestInstrument.SurveyMeterCategory, SerialNumber = "OLD-1",
            CalibrationDate = DateTime.Today.AddYears(-2), CalibrationDue = DateTime.Today.AddDays(-5)
        };
        InstrumentManager.Save(expired);

        return new Fixture
        {
            Db = db, Site = site, Unit = unit, Design = manager.GetDesign(id)!, Wall = wall, Source = source, Meter = meter, ExpiredMeter = expired
        };
    }

    /// <summary>Check source, meter and one North-wall point placed on the floorplan with failing readings (98 % through 1/16 in Pb).</summary>
    private static (ShieldingVerificationEditorViewModel Vm, VerificationPointViewModel Point) Measured(Fixture f)
    {
        var vm = f.Editor();
        vm.SelectedCheckSource = vm.CheckSources.Single();
        vm.SelectedMeter = vm.Meters.Single(m => m.Id == f.Meter.Id);
        vm.BackgroundText = "0.1";
        vm.IsPlacingPoints = true;
        vm.PickCommand.Execute(new FloorplanPick(new Point(2, 0), f.Wall));
        var point = vm.SelectedPoint!;
        point.OpenReadingText = "100";
        point.ShieldedReadingText = "98";
        return (vm, point);
    }

    [AvaloniaFact]
    public void A_new_verification_starts_from_the_design()
    {
        using var f = Create();
        var vm = f.Editor();

        Assert.True(vm.IsNew);
        Assert.True(vm.IsEditable);
        Assert.Equal(DateTime.Today, vm.Date);
        Assert.Equal(GlobalConfig.currentUser!.DisplayName, vm.Surveyor);
        Assert.Equal(new[] { "North", "Floor" }, vm.Barriers.Select(b => b.Label));
        Assert.True(vm.Barriers[0].IsOnFloorplan);
        Assert.False(vm.Barriers[1].IsOnFloorplan);
        Assert.True(vm.HasFloorplan);
        Assert.Equal(VerificationResults.Incomplete, vm.OverallResult);
        Assert.False(vm.CanSign);
        Assert.False(vm.IsDirty);
        Assert.Single(vm.CheckSources);
        Assert.Equal(2, vm.Meters.Count);
        Assert.True(vm.HasPlannerMessage); // no check source yet
    }

    [AvaloniaFact]
    public void Inventory_choices_take_snapshots_and_an_expired_meter_is_refused()
    {
        using var f = Create();
        var vm = f.Editor();

        vm.SelectedCheckSource = vm.CheckSources.Single();
        Assert.Equal("Cs-137", vm.Verification.SourceNuclide);
        Assert.Equal(f.Source.Id, vm.Verification.SourceInstrumentId);
        Assert.Contains("Cs-137", vm.CheckSourceText);
        Assert.Contains("→", vm.CheckSourceText); // decay-corrected to the survey date

        vm.SelectedMeter = vm.Meters.Single(m => m.Id == f.ExpiredMeter.Id);
        Assert.Null(vm.SelectedMeter);
        Assert.True(vm.HasValidationMessage);
        Assert.Contains("expired", vm.ValidationMessage);
        Assert.Null(vm.Verification.MeterInstrumentId);

        vm.SelectedMeter = vm.Meters.Single(m => m.Id == f.Meter.Id);
        Assert.False(vm.HasValidationMessage);
        Assert.Equal("451-1", vm.Verification.MeterSerialNumber);
        Assert.Equal(50000, vm.Verification.MeterMaxReading);
        Assert.True(vm.IsDirty);
    }

    [AvaloniaFact]
    public void The_planner_follows_the_check_source_and_is_hidden_for_x_ray()
    {
        using var f = Create();
        var vm = f.Editor();
        vm.SelectedCheckSource = vm.CheckSources.Single();

        Assert.True(vm.ShowPlanner);
        Assert.Equal(2, vm.PlannerRows.Count);
        Assert.Equal("North", vm.PlannerRows[0].Barrier);
        Assert.NotEqual("—", vm.PlannerRows[0].ExpectedOpen);
        Assert.StartsWith("Planner", vm.Barriers[0].PlanText);

        var before = vm.PlannerRows[0].ExpectedOpen;
        vm.PlannerSourceDistanceText = "1";
        Assert.NotEqual(before, vm.PlannerRows[0].ExpectedOpen);

        vm.Method = VerificationMethods.XRayBeam;
        Assert.False(vm.ShowPlanner);
        Assert.Empty(vm.PlannerRows);
        Assert.Equal(ReadingUnits.MicroGray, vm.ReadingUnit);
        Assert.Equal(DetectionModes.Integrate, vm.DetectionMode);
        Assert.Contains(ReadingUnits.MicroGray, vm.ReadingUnitOptions);
    }

    [AvaloniaFact]
    public void Clicking_a_wall_places_a_point_whose_results_and_marker_follow_the_readings()
    {
        using var f = Create();
        var vm = f.Editor();
        vm.SelectedCheckSource = vm.CheckSources.Single();

        vm.PickCommand.Execute(new FloorplanPick(new Point(2, 0), f.Wall)); // not placing: selects the barrier only
        Assert.Same(vm.Barriers[0], vm.SelectedBarrier);
        Assert.Empty(vm.Markers);

        vm.IsPlacingPoints = true;
        vm.PickCommand.Execute(new FloorplanPick(new Point(2, 0), f.Wall));
        var point = Assert.Single(vm.Barriers[0].Points);
        Assert.Same(point, vm.SelectedPoint);
        Assert.Same(point, vm.SelectedMarkerTag);
        var marker = Assert.Single(vm.Markers);
        Assert.Equal(2, marker.X);
        Assert.Equal(FloorplanMarkerState.Pending, marker.State);
        Assert.NotEqual("—", point.ExpectedOpenText);

        point.OpenReadingText = "100";
        point.ShieldedReadingText = "98";
        Assert.Equal(VerificationResults.Fail, point.Result);
        Assert.Equal(VerificationResults.Fail, vm.Barriers[0].Result);
        Assert.Equal(FloorplanMarkerState.Fail, Assert.Single(vm.Markers).State);
        Assert.NotEqual("—", point.InferredText);
        Assert.Equal(VerificationResults.Fail, vm.OverallResult);

        point.ShieldedReadingText = "80";   // ≈ 1/16 in of lead at Cs-137
        Assert.Equal(VerificationResults.Pass, point.Result);

        // A click off the walls adds nothing; floors get points from Add Point, without a position.
        vm.PickCommand.Execute(new FloorplanPick(new Point(3, 3), null));
        Assert.Single(vm.Barriers[0].Points);
        vm.SelectedBarrier = vm.Barriers[1];
        vm.AddPointCommand.Execute(null);
        var floorPoint = Assert.Single(vm.Barriers[1].Points);
        Assert.False(floorPoint.IsOnFloorplan);
        Assert.Single(vm.Markers);

        vm.RemovePointCommand.Execute(null);
        Assert.Empty(vm.Barriers[1].Points);
    }

    [AvaloniaFact]
    public void Selecting_a_marker_selects_its_barrier_and_point()
    {
        using var f = Create();
        var (vm, point) = Measured(f);
        vm.SelectedBarrier = vm.Barriers[1];
        Assert.Null(vm.SelectedPoint);

        vm.SelectedMarkerTag = vm.Markers.Single().Tag;
        Assert.Same(vm.Barriers[0], vm.SelectedBarrier);
        Assert.Same(point, vm.SelectedPoint);
    }

    [AvaloniaFact]
    public void Text_that_is_not_a_number_blocks_saving()
    {
        using var f = Create();
        var (vm, point) = Measured(f);
        point.ShieldedReadingText = "9 8";
        Assert.False(vm.Save(VerificationStatuses.Draft));
        Assert.Contains("isn't a number", vm.ValidationMessage);
        Assert.Null(vm.Verification.Id);

        point.ShieldedReadingText = "98";
        vm.PassPercentText = "150";
        Assert.False(vm.Save(VerificationStatuses.Draft));
        Assert.Contains("between 0 and 100", vm.ValidationMessage);
    }

    [AvaloniaFact]
    public void Draft_complete_sign_and_amend()
    {
        using var f = Create();
        var (vm, _) = Measured(f);

        Assert.True(vm.Save(VerificationStatuses.Draft));
        Assert.True(vm.HasSaved);
        Assert.False(vm.IsDirty);
        Assert.False(vm.CanSign);
        Assert.Empty(TestIssues.Get());
        var id = vm.Verification.Id!.Value;
        var stored = ShieldingVerificationManager.Get(id)!;
        Assert.Equal(VerificationStatuses.Draft, stored.Status);
        var storedPoint = Assert.Single(stored.Points);
        Assert.Equal(2, storedPoint.X);
        Assert.Equal(98, storedPoint.ShieldedReading);
        Assert.Equal(VerificationResults.Fail, storedPoint.Result);

        Assert.True(vm.Save(VerificationStatuses.Complete));
        Assert.Contains("Follow-ups", vm.InfoMessage);
        Assert.Single(TestIssues.Get());
        Assert.True(vm.CanSign);

        vm.Surveyor = "Someone else";
        Assert.True(vm.IsDirty);
        Assert.False(vm.CanSign);
        Assert.True(vm.Save(VerificationStatuses.Complete));

        ShieldingVerificationManager.Sign(id, "T. Physicist", "MS", DateTime.UtcNow);
        vm.Signed();
        Assert.True(vm.IsSigned);
        Assert.True(vm.IsReadOnly);
        Assert.False(vm.CanSaveDraft);
        Assert.True(vm.CanAmend);
        Assert.All(vm.Barriers.SelectMany(b => b.Points), p => Assert.True(p.IsReadOnly));
        Assert.Contains("Signed by T. Physicist", vm.StatusText);

        vm.AmendCommand.Execute(null);
        Assert.True(vm.IsAmending);
        Assert.True(vm.IsEditable);
        Assert.All(vm.Barriers.SelectMany(b => b.Points), p => Assert.False(p.IsReadOnly));
        vm.SaveAmendmentCommand.Execute(null);
        Assert.Contains("reason", vm.ValidationMessage);

        vm.Notes = "Seam re-measured";
        vm.AmendmentReason = "Added a note";
        vm.SaveAmendmentCommand.Execute(null);
        Assert.False(vm.HasValidationMessage);
        Assert.False(vm.IsAmending);
        Assert.Equal(2, vm.Verification.Version);
        Assert.Equal(VerificationStatuses.Signed, ShieldingVerificationManager.Get(id)!.Status);
        Assert.Equal("Seam re-measured", ShieldingVerificationManager.Get(id)!.Notes);
        Assert.Single(TestIssues.Get());
    }

    [AvaloniaFact]
    public void Completing_with_an_expired_check_source_is_refused_but_a_draft_saves()
    {
        using var f = Create();
        var (vm, _) = Measured(f);
        vm.Date = DateTime.Today.AddYears(2); // the source's certificate and the meter are out of date by then
        Assert.True(vm.HasInstrumentWarning);
        Assert.False(vm.Save(VerificationStatuses.Complete));
        Assert.True(vm.HasValidationMessage);
        Assert.Equal(VerificationStatuses.Draft, vm.Verification.Status);
        Assert.True(vm.Save(VerificationStatuses.Draft));
    }

    [AvaloniaFact]
    public void An_added_check_source_is_chosen_at_once()
    {
        using var f = Create();
        var vm = f.Editor();
        var added = new TestInstrument
        {
            Name = "Co-57 flood", Category = TestInstrument.CheckSourceCategory, Nuclide = "Co-57", Activity = 1, ActivityUnit = ActivityUnits.MilliCurie,
            ActivityReferenceDate = DateTime.Today, CalibrationDue = DateTime.Today.AddYears(1)
        };
        InstrumentManager.Save(added);
        vm.CheckSourceSaved(added);
        Assert.Equal(2, vm.CheckSources.Count);
        Assert.Equal(added.Id, vm.SelectedCheckSource?.Id);
        Assert.Equal("Co-57", vm.Verification.SourceNuclide);
    }

    [AvaloniaFact]
    public void Users_who_cannot_edit_see_it_read_only()
    {
        using var f = Create();
        var (vm, _) = Measured(f);
        Assert.True(vm.Save(VerificationStatuses.Draft));

        GlobalConfig.currentUser = new User { Username = "client", AccessLevel = AccessLevels.Client };
        var readOnly = f.Editor(ShieldingVerificationManager.Get(vm.Verification.Id!.Value));
        Assert.True(readOnly.IsReadOnly);
        Assert.False(readOnly.CanSaveDraft);
        Assert.False(readOnly.CanAddPoint);
        Assert.False(readOnly.Save(VerificationStatuses.Draft));
    }

    [AvaloniaFact]
    public void A_draft_picks_up_barriers_added_to_the_design()
    {
        using var f = Create();
        var (vm, _) = Measured(f);
        Assert.True(vm.Save(VerificationStatuses.Draft));

        f.Design.Barriers.Add(new ShieldingBarrier { Name = "Door", Material = "Lead", SpecifiedThickness = "1/32 in" });
        var reopened = f.Editor(ShieldingVerificationManager.Get(vm.Verification.Id!.Value));
        Assert.Equal(new[] { "North", "Floor", "Door" }, reopened.Barriers.Select(b => b.Label));
        Assert.Single(reopened.Barriers[0].Points);
        Assert.Equal(VerificationResults.Fail, reopened.Barriers[0].Result);
    }

    [AvaloniaFact]
    public void The_editor_view_and_the_shielding_page_list_open()
    {
        using var f = Create();
        var (vm, _) = Measured(f);
        Assert.True(vm.Save(VerificationStatuses.Complete));

        var view = new ShieldingVerificationEditorView { DataContext = vm };
        var window = new Window { Width = 1800, Height = 1200, Content = view };
        window.Show();
        foreach (var tab in new[] { 0, 1, 2 })
        {
            vm.SelectedTabIndex = tab;
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(window.CaptureRenderedFrame());
        }

        vm.SelectedTabIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var canvas = view.GetVisualDescendants().OfType<FloorplanCanvas>().Single();
        Assert.Single(canvas.Markers!);
        window.Close();

        var row = new VerificationListRow(ShieldingVerificationManager.GetForDesign(f.Design.DesignID!.Value).Single());
        Assert.Equal(VerificationResults.Fail, row.ResultText);
        Assert.Equal(VerificationStatuses.Complete, row.StatusText);
        Assert.Equal("Check source · Cs-137", row.MethodText);
        Assert.Equal(FloorplanMarkerState.Fail, row.State);

        var page = new ShieldingViewModel();
        Assert.False(page.HasVerifications);
        Assert.False(page.VerificationSelected);
    }
}
