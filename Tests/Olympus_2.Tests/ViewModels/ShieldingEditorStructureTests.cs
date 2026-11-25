using System.ComponentModel;
using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Floorplan;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The shielding design editor's workload inputs (outside, nuclear medicine, CT) and its drawing import (Set Scale,
/// PDF): each input reaches the barrier calculation, the saved design and the report, and each command does what
/// it did before these members moved into their own view models.
/// </summary>
public class ShieldingEditorStructureTests
{
    private static readonly Sites Site = new() { SiteID = 1, Name = "Prov Test" };
    private static readonly Units CtUnit = new() { id = 2, SiteID = 1, Modality = Modalities.CT, Make = "GE", Model = "Revolution", Room = "CT 1" };
    private static readonly Units PetUnit = new() { id = 4, SiteID = 1, Modality = Modalities.NMPET, Make = "GE", Model = "Discovery" };
    private static readonly Units XrayUnit = new() { id = 1, SiteID = 1, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio" };

    private static ShieldingDesignEditorViewModel NewEditor(Units unit, ShieldingEditorMode mode = ShieldingEditorMode.Create,
        ShieldingDesign? design = null)
    {
        return ShieldingEditorTestHelper.NewEditor(Site, unit, mode, design);
    }

    /// <summary>A CT room: the isocentre 3 m from the north wall (2.7 m + 0.3 m), a corridor beyond it at T = 0.2.</summary>
    private static (FloorplanWall wall, BarrierRowViewModel row) CtRoom(ShieldingDesignEditorViewModel vm)
    {
        vm.Floorplan.Zones.Add(new FloorplanZone { X = 0, Y = -3, Width = 6, Height = 3, Name = "Corridor", Occupancy = 0.2 });
        vm.Floorplan.Sources.Add(new FloorplanSource { X = 3, Y = 2.7, Label = "Isocentre", Kind = FloorplanSourceKinds.CtIsocentre });
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North" };
        vm.Floorplan.Walls.Add(wall);
        return (wall, vm.Barriers.Single());
    }

    private static double Required(BarrierRowViewModel row) => row.ToModel().RequiredThickness!.Value;

    private static double CtExpected(double head, double body, double headDlp, double bodyDlp, double contrast, int kvp) =>
        CtShieldingCalculator.Calculate(new CtBarrierInputs(head, body, headDlp, bodyDlp, contrast, kvp, "Lead", 3, 0.2, 0.02))
            .RequiredThickness!.Value;

    /// <summary>How many times the editor recalculated its barriers while <paramref name="change"/> ran.</summary>
    private static int Recalculations(ShieldingDesignEditorViewModel vm, Action change)
    {
        // Recalculate() raises SelectedWallRequiredDisplay once per run, whatever the result.
        var count = 0;
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName == nameof(ShieldingDesignEditorViewModel.SelectedWallRequiredDisplay)) count++;
        };
        vm.PropertyChanged += handler;
        try { change(); }
        finally { vm.PropertyChanged -= handler; }
        return count;
    }

    private static ShieldingDesign Snapshot(ShieldingDesignEditorViewModel vm) => vm.CurrentDesignSnapshot();

    // ------------------------------------------------------------------ workload

    [AvaloniaFact]
    public void Workload_change_recalculates_barriers()
    {
        var vm = NewEditor(CtUnit);
        var (_, row) = CtRoom(vm);
        vm.MethodInputs.HeadProceduresText = "100";
        vm.MethodInputs.BodyProceduresText = "150";
        var at100 = Required(row);
        Assert.Equal(CtExpected(100, 150, 1200, 550, 40, 120), at100, 9);
        Assert.Equal(1.0042, Math.Round(at100, 4));

        vm.MethodInputs.HeadProceduresText = "400";
        var at400 = Required(row);
        Assert.NotEqual(at100, at400);
        Assert.Equal(CtExpected(400, 150, 1200, 550, 40, 120), at400, 9);
        Assert.Equal(1.2177, Math.Round(at400, 4));
    }

    [AvaloniaFact]
    public void Each_ct_input_reaches_the_barrier_calculation()
    {
        var vm = NewEditor(CtUnit);
        var (_, row) = CtRoom(vm);
        vm.MethodInputs.HeadProceduresText = "50";
        vm.MethodInputs.BodyProceduresText = "150";
        var last = Required(row);
        Assert.Equal(CtExpected(50, 150, 1200, 550, 40, 120), last, 9);

        void Next(Action change, double expected)
        {
            change();
            var now = Required(row);
            Assert.NotEqual(last, now);
            Assert.Equal(expected, now, 9);
            last = now;
        }

        Next(() => vm.MethodInputs.HeadProceduresText = "80", CtExpected(80, 150, 1200, 550, 40, 120));
        Next(() => vm.MethodInputs.BodyProceduresText = "200", CtExpected(80, 200, 1200, 550, 40, 120));
        Next(() => vm.MethodInputs.HeadDlpText = "1000", CtExpected(80, 200, 1000, 550, 40, 120));
        Next(() => vm.MethodInputs.BodyDlpText = "700", CtExpected(80, 200, 1000, 700, 40, 120));
        Next(() => vm.MethodInputs.CtContrastPercentText = "10", CtExpected(80, 200, 1000, 700, 10, 120));
        Next(() => vm.MethodInputs.CtKvpChoice = "140 kVp", CtExpected(80, 200, 1000, 700, 10, 140));
        Assert.Equal(140, vm.MethodInputs.CtKvp);
        Assert.Equal($"{CtShieldingCalculator.WeeklyKermaAt1m(80, 200, 1000, 700, 10)!.Value:0.###} mGy/wk at 1 m",
            vm.MethodInputs.CtWeeklyKermaDisplay);
    }

    [AvaloniaFact]
    public void The_hourly_check_reaches_the_nm_calculation()
    {
        var vm = NewEditor(PetUnit);
        vm.Floorplan.Zones.Add(new FloorplanZone { X = 0, Y = -3, Width = 6, Height = 3, Name = "Waiting", Occupancy = 1 });
        vm.Floorplan.Sources.Add(new FloorplanSource
        {
            X = 3, Y = 1.7, Label = "Uptake 1", Kind = FloorplanSourceKinds.NmSourceLocation,
            ActivityMBq = 3000, PatientsPerWeek = 1, HoursAtLocation = 1
        });
        vm.Floorplan.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North" });
        var row = vm.Barriers.Single();
        row.OccupancyText = "0.2";
        Assert.True(vm.MethodInputs.NmHourlyCheck);
        var withHour = Required(row);
        Assert.Equal(7.7658, Math.Round(withHour, 4));

        vm.MethodInputs.NmHourlyCheck = false;
        var without = Required(row);
        Assert.True(without < withHour);
        Assert.Equal(0, Math.Round(without, 4));                   // the weekly goal alone needs none
    }

    [AvaloniaFact]
    public void Each_workload_change_recalculates_once()
    {
        var vm = NewEditor(CtUnit);
        CtRoom(vm);
        Assert.Equal(1, Recalculations(vm, () => vm.MethodInputs.HeadProceduresText = "60"));
        Assert.Equal(1, Recalculations(vm, () => vm.MethodInputs.BodyProceduresText = "120"));
        Assert.Equal(1, Recalculations(vm, () => vm.MethodInputs.HeadDlpText = "1100"));
        Assert.Equal(1, Recalculations(vm, () => vm.MethodInputs.BodyDlpText = "500"));
        Assert.Equal(1, Recalculations(vm, () => vm.MethodInputs.CtContrastPercentText = "30"));
        Assert.Equal(1, Recalculations(vm, () => vm.MethodInputs.CtKvpChoice = "140 kVp"));
        Assert.Equal(1, Recalculations(vm, () => vm.MethodInputs.NmHourlyCheck = false));

        // The outside design's fields are records only: they never recalculated.
        Assert.Equal(0, Recalculations(vm, () => vm.MethodInputs.OutsideDesigner = "J. Smith"));
        Assert.Equal(0, Recalculations(vm, () => vm.MethodInputs.OutsideCompany = "Smith Physics"));
        Assert.Equal(0, Recalculations(vm, () => vm.MethodInputs.OutsideReportReference = "Report 1"));

        // Setting the same value again is not a change.
        Assert.Equal(0, Recalculations(vm, () => vm.MethodInputs.HeadProceduresText = "60"));
    }

    [AvaloniaFact]
    public void Bad_ct_procedure_and_body_dlp_numbers_are_refused_on_save()
    {
        var vm = NewEditor(CtUnit);
        vm.Name = "CT room";
        vm.MethodInputs.HeadProceduresText = "many";
        vm.SaveCommand.Execute(null);
        Assert.Equal("Head procedures per week must be a non-negative number.", vm.ValidationMessage);
        vm.MethodInputs.HeadProceduresText = "40";
        vm.MethodInputs.BodyProceduresText = "-1";
        vm.SaveCommand.Execute(null);
        Assert.Equal("Body procedures per week must be a non-negative number.", vm.ValidationMessage);
        vm.MethodInputs.BodyProceduresText = "100";
        vm.MethodInputs.BodyDlpText = "x";
        vm.SaveCommand.Execute(null);
        Assert.Equal("Body DLP must be a non-negative number.", vm.ValidationMessage);
    }

    [AvaloniaFact]
    public void Saved_design_round_trips_workload_values()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        unit.Modality = Modalities.CT;
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, site, unit, null, new DialogManager());
        vm.Name = "CT room";
        vm.MethodInputs.HeadProceduresText = "35";
        vm.MethodInputs.BodyProceduresText = "125";
        vm.MethodInputs.HeadDlpText = "1150";
        vm.MethodInputs.BodyDlpText = "620";
        vm.MethodInputs.CtContrastPercentText = "15";
        vm.MethodInputs.CtKvpChoice = "140 kVp";
        vm.MethodInputs.NmHourlyCheck = false;
        vm.MethodInputs.OutsideDesigner = " J. Smith, DABR ";
        vm.MethodInputs.OutsideCompany = "Smith Physics";
        vm.MethodInputs.OutsideReportReference = "Report 24-117";
        try { vm.SaveCommand.Execute(null); } catch (Exception) { /* closing a dialog that was never shown */ }

        var saved = ShieldingManager.GetDesign(Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id)).DesignID)!;
        Assert.Equal((35.0, 125.0, 1150.0, 620.0, 140, 15.0, false),
            (saved.HeadProceduresPerWeek!.Value, saved.BodyProceduresPerWeek!.Value, saved.HeadDlp!.Value, saved.BodyDlp!.Value,
                saved.CtKvp!.Value, saved.CtContrastRepeatPercent!.Value, saved.NmHourlyCheck!.Value));
        Assert.Equal(("J. Smith, DABR", "Smith Physics", "Report 24-117"),
            (saved.OutsideDesigner, saved.OutsideCompany, saved.OutsideReportReference));

        var reopened = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Edit, site, unit, saved, new DialogManager());
        Assert.Equal(("35", "125", "1150", "620", "15", "140 kVp", 140),
            (reopened.MethodInputs.HeadProceduresText, reopened.MethodInputs.BodyProceduresText, reopened.MethodInputs.HeadDlpText, reopened.MethodInputs.BodyDlpText,
                reopened.MethodInputs.CtContrastPercentText, reopened.MethodInputs.CtKvpChoice, reopened.MethodInputs.CtKvp));
        Assert.Equal(vm.MethodInputs.CtWeeklyKermaDisplay, reopened.MethodInputs.CtWeeklyKermaDisplay);
        Assert.False(reopened.MethodInputs.NmHourlyCheck);
        Assert.Equal(("J. Smith, DABR", "Smith Physics", "Report 24-117"),
            (reopened.MethodInputs.OutsideDesigner, reopened.MethodInputs.OutsideCompany, reopened.MethodInputs.OutsideReportReference));
        Assert.Equal(NcrpCtData.KvpValues.Select(k => $"{k} kVp"), reopened.MethodInputs.CtKvpOptions);
    }

    [AvaloniaFact]
    public void The_report_uses_the_workload_shown()
    {
        var vm = NewEditor(CtUnit);
        var (_, row) = CtRoom(vm);
        vm.Name = "CT room";
        vm.MethodInputs.HeadProceduresText = "45";
        vm.MethodInputs.BodyProceduresText = "170";
        vm.MethodInputs.HeadDlpText = "1100";
        vm.MethodInputs.BodyDlpText = "600";
        vm.MethodInputs.CtContrastPercentText = "20";
        vm.MethodInputs.CtKvpChoice = "140 kVp";
        vm.MethodInputs.NmHourlyCheck = false;
        vm.MethodInputs.OutsideDesigner = " A. Designer ";
        vm.MethodInputs.OutsideCompany = " Designer Physics ";
        vm.MethodInputs.OutsideReportReference = " Report 9 ";

        var design = Snapshot(vm);
        Assert.Equal((45.0, 170.0, 1100.0, 600.0, 140, 20.0, false, "A. Designer", "Designer Physics", "Report 9"),
            (design.HeadProceduresPerWeek!.Value, design.BodyProceduresPerWeek!.Value, design.HeadDlp!.Value, design.BodyDlp!.Value,
                design.CtKvp!.Value, design.CtContrastRepeatPercent!.Value, design.NmHourlyCheck!.Value, design.OutsideDesigner,
                design.OutsideCompany, design.OutsideReportReference));

        var report = ShieldingReportService.CalculateBarrier(design, design.Barriers.Single(), vm.Floorplan);
        Assert.Equal(Required(row), report.RequiredThickness!.Value, 9);
        Assert.Equal(CtExpected(45, 170, 1100, 600, 20, 140), report.RequiredThickness!.Value, 9);
    }

    [AvaloniaFact]
    public void Switching_to_ct_fills_the_typical_values_only_where_blank()
    {
        var vm = NewEditor(XrayUnit);
        Assert.Null(vm.MethodInputs.HeadDlpText);
        vm.MethodInputs.BodyDlpText = "700";
        vm.CalculationMethod = ShieldingOptions.MethodCt;
        Assert.Equal(("1200", "700", "40", "120 kVp"), (vm.MethodInputs.HeadDlpText, vm.MethodInputs.BodyDlpText, vm.MethodInputs.CtContrastPercentText, vm.MethodInputs.CtKvpChoice));
    }

    // ------------------------------------------------------------------ drawing import: Set Scale

    [AvaloniaFact]
    public void Set_scale_through_DrawingImport_rescales_the_floorplan()
    {
        var vm = NewEditor(XrayUnit);
        vm.Floorplan.UnderlayWidth = 20;
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0 };
        vm.Floorplan.Walls.Add(wall);
        vm.SetToolCommand.Execute("SetScale");
        Assert.Equal("Click two points a known distance apart on the drawing (a dimensioned wall or door). Esc to cancel.", vm.ToolHint);

        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        vm.DrawingImport.MeasuredScaleLength = 4;
        Assert.Contains(nameof(ShieldingDesignEditorViewModel.ToolHint), raised);
        Assert.Equal("Type the real distance between the two points, then Apply. Click again to measure another line.", vm.ToolHint);

        vm.DrawingImport.ScaleRealDistanceText = "20 ft";
        Assert.Equal("× 1.524  ·  imported drawing becomes 30.48 m wide", vm.DrawingImport.ScalePreviewDisplay);
        var previewBefore = vm.FloorplanPreview;
        vm.DrawingImport.ApplyScaleCommand.Execute(null);

        Assert.Equal(6.096, wall.X2, 9);
        Assert.Equal(30.48, vm.Floorplan.UnderlayWidth, 9);
        Assert.Equal(6.096, wall.Length, 9);
        Assert.Equal(FloorplanTool.Select, vm.Tool);
        Assert.Null(vm.DrawingImport.MeasuredScaleLength);
        Assert.Null(vm.DrawingImport.ScaleRealDistanceText);
        Assert.Null(vm.DrawingImport.ScaleMessage);
        Assert.NotSame(previewBefore, vm.FloorplanPreview);   // the Design tab's preview is redrawn
    }

    [AvaloniaFact]
    public void A_bad_real_distance_shows_the_scale_message_and_changes_nothing()
    {
        var vm = NewEditor(XrayUnit);
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0 };
        vm.Floorplan.Walls.Add(wall);
        vm.SetToolCommand.Execute("SetScale");
        vm.DrawingImport.MeasuredScaleLength = 4;
        vm.DrawingImport.ScaleRealDistanceText = "a lot";
        vm.DrawingImport.ApplyScaleCommand.Execute(null);
        Assert.Equal("Enter the real distance, e.g. 3.5 m, 350 cm or 12' 6\".", vm.DrawingImport.ScaleMessage);
        Assert.True(vm.DrawingImport.HasScaleMessage);
        Assert.Equal(4, wall.X2);
        Assert.Equal(FloorplanTool.SetScale, vm.Tool);
        Assert.Equal("a lot", vm.DrawingImport.ScaleRealDistanceText);

        vm.SetToolCommand.Execute("Wall");                   // leaving the tool forgets the measurement and the message
        Assert.Null(vm.DrawingImport.MeasuredScaleLength);
        Assert.Null(vm.DrawingImport.ScaleMessage);
    }

    [AvaloniaFact]
    public void Escape_in_set_scale_cancels_the_scale()
    {
        var vm = NewEditor(XrayUnit);
        vm.SetToolCommand.Execute("SetScale");
        vm.DrawingImport.MeasuredScaleLength = 2;
        vm.DrawingImport.ScaleRealDistanceText = "3 m";
        Assert.True(vm.CancelTool());
        Assert.Equal(FloorplanTool.Select, vm.Tool);
        Assert.Null(vm.DrawingImport.MeasuredScaleLength);
        Assert.Null(vm.DrawingImport.ScaleRealDistanceText);
        Assert.False(vm.CancelTool());

        vm.SetToolCommand.Execute("SetScale");
        vm.DrawingImport.MeasuredScaleLength = 2;
        vm.DrawingImport.ScaleRealDistanceText = "3 m";
        vm.DrawingImport.CancelScaleCommand.Execute(null);
        Assert.Equal(FloorplanTool.Select, vm.Tool);
        Assert.Null(vm.DrawingImport.ScaleRealDistanceText);
        Assert.Equal("—", vm.DrawingImport.MeasuredScaleDisplay);
    }

    [AvaloniaFact]
    public void A_read_only_design_does_not_rescale_or_import()
    {
        var design = new ShieldingDesign { UnitID = XrayUnit.id, Name = "Viewed", Status = "Draft" };
        var vm = NewEditor(XrayUnit, ShieldingEditorMode.View, design);
        vm.Floorplan.UnderlayWidth = 10;
        vm.DrawingImport.MeasuredScaleLength = 2;
        vm.DrawingImport.ScaleRealDistanceText = "4 m";
        vm.DrawingImport.ApplyScaleCommand.Execute(null);
        Assert.Equal(10, vm.Floorplan.UnderlayWidth);
        Assert.Equal(2, vm.DrawingImport.MeasuredScaleLength);
    }

    [AvaloniaFact]
    public async Task A_read_only_design_refuses_a_pdf()
    {
        var design = new ShieldingDesign { UnitID = XrayUnit.id, Name = "Viewed", Status = "Draft" };
        var vm = NewEditor(XrayUnit, ShieldingEditorMode.View, design);
        Assert.False(await vm.DrawingImport.LoadPdfDrawingAsync(PdfImportAndScaleTests.MakePdf((612, 792))));
        Assert.False(vm.HasUnderlay);
        Assert.False(vm.DrawingImport.HasPdfPages);
        Assert.Equal(0, vm.DrawingImport.PdfPageCount);
    }

    // ------------------------------------------------------------------ drawing import: PDF

    [AvaloniaFact]
    public async Task Import_pdf_without_a_window_does_nothing()
    {
        var vm = NewEditor(XrayUnit);
        await vm.DrawingImport.ImportFloorplanPdfCommand.ExecuteAsync(null);
        Assert.False(vm.HasUnderlay);
        Assert.Equal(FloorplanTool.Select, vm.Tool);
        Assert.Null(vm.ValidationMessage);
    }

    [AvaloniaFact]
    public async Task A_broken_pdf_shows_the_fixed_sentence()
    {
        var vm = NewEditor(XrayUnit);
        Assert.False(await vm.DrawingImport.LoadPdfDrawingAsync(new byte[] { 1, 2, 3, 4 }));
        Assert.Equal("That PDF could not be opened. Check it isn't password-protected or damaged.", vm.ValidationMessage);
        Assert.Equal(FloorplanTool.Select, vm.Tool);
        Assert.Equal(0, vm.DrawingImport.PdfPageCount);
    }

    [AvaloniaFact]
    public async Task A_pdf_page_becomes_the_preview_and_page_numbers_follow_the_stepper()
    {
        var vm = NewEditor(XrayUnit);
        Assert.False(vm.HasFloorplanPreview);
        Assert.True(await vm.DrawingImport.LoadPdfDrawingAsync(PdfImportAndScaleTests.MakePdf((612, 792), (792, 612), (612, 792))));
        Assert.Equal((3, 1), (vm.DrawingImport.PdfPageCount, vm.DrawingImport.PdfPageNumber));
        Assert.Same(vm.UnderlayImage, vm.FloorplanPreview);   // an empty drawing previews the imported page
        Assert.True(vm.CanRemoveFloorplanImage);

        await vm.DrawingImport.NextPdfPageCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.DrawingImport.PdfPageNumber);
        Assert.Same(vm.UnderlayImage, vm.FloorplanPreview);
        await vm.DrawingImport.PreviousPdfPageCommand.ExecuteAsync(null);
        await vm.DrawingImport.PreviousPdfPageCommand.ExecuteAsync(null); // no page 0
        Assert.Equal("Page 1 of 3", vm.DrawingImport.PdfPageDisplay);

        vm.RemoveFloorplanImageCommand.Execute(null);
        Assert.Equal((0, 0), (vm.DrawingImport.PdfPageCount, vm.DrawingImport.PdfPageNumber));
        Assert.False(vm.DrawingImport.HasPdfPages);
        await vm.DrawingImport.NextPdfPageCommand.ExecuteAsync(null);     // nothing to step through
        Assert.False(vm.HasUnderlay);
    }

    [AvaloniaFact]
    public async Task A_pdf_page_is_saved_as_the_underlay()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, site, unit, null, new DialogManager());
        vm.Name = "Traced";
        Assert.True(await vm.DrawingImport.LoadPdfDrawingAsync(PdfImportAndScaleTests.MakePdf((612, 792))));
        try { vm.SaveCommand.Execute(null); } catch (Exception) { /* closing a dialog that was never shown */ }

        var saved = ShieldingManager.GetDesign(Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id)).DesignID)!;
        var plan = FloorplanModel.FromJson(saved.FloorplanData);
        Assert.NotNull(plan.UnderlayPath);
        Assert.NotNull(saved.FloorplanImagePath);
        using var underlay = ImageService.TryLoad(plan.UnderlayPath);
        Assert.Equal(vm.UnderlayImage!.PixelSize, underlay!.PixelSize);
    }

    [AvaloniaFact]
    public async Task A_failed_underlay_save_keeps_the_old_path_and_the_changed_flag()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, site, unit, null, new DialogManager());
        vm.Name = "Blocked";
        Assert.True(await vm.DrawingImport.LoadPdfDrawingAsync(PdfImportAndScaleTests.MakePdf((612, 792))));
        var name = $"blocked_{Guid.NewGuid():N}";
        var oldPath = $"Shielding/{name}.png";
        vm.Floorplan.UnderlayPath = oldPath;
        var blocker = Path.Combine(GlobalConfig.assetPath_Shielding, name + ".png");
        Directory.CreateDirectory(blocker);   // a folder where the underlay file should go: the save fails
        try
        {
            vm.SaveCommand.Execute(null);

            Assert.Equal(oldPath, vm.Floorplan.UnderlayPath);
            Assert.True(vm.UnderlayChanged);
            Assert.False(string.IsNullOrWhiteSpace(vm.ValidationMessage));
            Assert.Empty(ShieldingManager.GetDesignsForUnit(unit.id));
            Assert.Empty(Directory.GetFiles(GlobalConfig.assetPath_Shielding, name + "*.tmp"));
        }
        finally { Directory.Delete(blocker, true); }
    }
}
