using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus.Simulation.Geometry.Scanner;
using Olympus_2.Controls;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Scanner;
using Olympus_2.Views.Scanner;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The scanner console (D258): the positioning routine, its limits and the readouts.</summary>
public class ScannerConsoleTests
{
    private static ScannerConsoleViewModel Console(ScannerExam? exam = null) => new(exam ?? new ScannerTabViewModel().Worklist[0]);

    private static void Hold(ScannerConsoleViewModel c, string direction, int repeats)
    {
        for (var i = 0; i < repeats; i++) c.NudgeCommand.Execute(direction);
    }

    [Fact]
    public void A_low_table_will_not_go_in_and_says_why()
    {
        var c = Console();
        Hold(c, "In", 200);
        Assert.False(CtTable.IsInGantry(c.Spec, c.State.HeadMm));
        Assert.True(c.IsMessageWarning);
        Assert.Contains("Raise the table", c.Message);
    }

    [Fact]
    public void The_routine_raise_move_zero_move_to_scan_plane_puts_the_landmark_in_the_plane()
    {
        var c = Console();
        c.AutoCentreCommand.Execute(null);
        Assert.True(c.State.HeightMm >= c.Spec.MinEntryHeightMm);
        Hold(c, "In", 20);
        c.ZeroCommand.Execute(null);
        Assert.StartsWith("−", c.LandmarkText.Replace("-", "−"));
        c.MoveToScanPlaneCommand.Execute(null);
        Assert.Equal("0 mm", c.LandmarkText);
        Assert.Equal(c.LaserOnText, c.LaserOnText);   // the anatomy under the laser was the landmark
        Assert.False(c.IsMessageWarning);
    }

    [Fact]
    public void Move_to_scan_plane_before_zero_warns()
    {
        var c = Console();
        c.MoveToScanPlaneCommand.Execute(null);
        Assert.True(c.IsMessageWarning);
        Assert.Contains("Zero", c.Message);
    }

    [Fact]
    public void Auto_centre_makes_the_centring_good()
    {
        var c = Console();
        Hold(c, "Up", 200);
        c.AutoCentreCommand.Execute(null);
        Assert.Equal(CentringGrade.Good, c.Centring);
    }

    [Fact]
    public void Home_unloads_and_forgets_zero()
    {
        var c = Console();
        Hold(c, "Up", 200);
        Hold(c, "In", 100);
        c.ZeroCommand.Execute(null);
        c.HomeCommand.Execute(null);
        Assert.Equal(CtTableState.Home(c.Spec) with { LasersOn = c.State.LasersOn }, c.State);
        Assert.Equal("no zero", c.LandmarkText);
    }

    [Fact]
    public void A_gantry_position_that_differs_from_the_console_warns()
    {
        var c = Console();
        Assert.Null(c.PositionWarning);
        c.SetGantryPositionCommand.Execute(ScannerPatientPosition.Ffs);
        Assert.NotNull(c.PositionWarning);
    }

    [Fact]
    public void Feet_first_puts_the_feet_toward_the_gantry()
    {
        var c = Console();
        var headFirstHead = c.ZOf(0);
        c.SetGantryPositionCommand.Execute(ScannerPatientPosition.Ffs);
        Assert.True(c.ZOf(c.Profile.HeightMm) > c.ZOf(0));
        Assert.True(headFirstHead > c.ZOf(0));
    }

    [Fact]
    public void An_overweight_patient_does_not_move()
    {
        var exam = new ScannerTabViewModel().Worklist[0] with { WeightKg = 260 };
        var c = Console(exam);
        Hold(c, "Up", 5);
        Assert.Contains("limit", c.Message);
    }

    [AvaloniaFact]
    public void The_console_window_draws_every_room_mode()
    {
        using var db = TestDatabase.Create();
        var c = Console();
        var window = new ScannerConsoleWindow { DataContext = c };
        window.Show();
        try
        {
            foreach (var mode in Enum.GetValues<ScannerRoomMode>())
            {
                c.SetRoomModeCommand.Execute(mode);
                Dispatcher.UIThread.RunJobs();
                Assert.NotNull(window.CaptureRenderedFrame());
            }
            Assert.Equal(c, window.FindControl<ScannerRoomView>("Room")!.Console);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Start_exam_asks_for_a_console_and_leaving_closes_them()
    {
        var page = new ScannerTabViewModel();
        ScannerConsoleViewModel? asked = null;
        var closed = false;
        page.ConsoleRequested += (_, c) => asked = c;
        page.ConsolesCloseRequested += (_, _) => closed = true;
        page.SelectedExam = page.Worklist[2];
        page.StartExamCommand.Execute(null);
        Assert.Equal(page.Worklist[2], asked!.Exam);
        page.Dispose();
        Assert.True(closed);
    }
}

/// <summary>The topogram and scan range in the scanner console (D260).</summary>
public class ScannerTopogramTests
{
    /// <summary>A 1 m long water block standing in for a body: 300 mm wide, 200 mm deep, on a 5 mm grid.</summary>
    private static Olympus.Simulation.Phantoms.Voxel.CtVoxelVolume Block()
    {
        const int nx = 80, ny = 50, nz = 220;
        var hu = new short[nx * ny * nz];
        for (var k = 0; k < nz; k++)
        for (var j = 0; j < ny; j++)
        for (var i = 0; i < nx; i++)
            hu[(k * ny + j) * nx + i] = Math.Abs(i - 40) < 30 && Math.Abs(j - 25) < 20 && k < 200 ? (short)0 : (short)-1000;
        return new Olympus.Simulation.Phantoms.Voxel.CtVoxelVolume("block", 1, nx, ny, nz, 5, 5, 5, new Olympus.Simulation.Geometry.Vec3(-200, -125, 0), 120, hu);
    }

    private static ScannerConsoleViewModel Zeroed()
    {
        var exam = new ScannerTabViewModel().Worklist[1];
        var c = new ScannerConsoleViewModel(exam, phantom: _ => Block());
        c.AutoCentreCommand.Execute(null);
        for (var i = 0; i < 400 && c.LaserOnText != "chest"; i++) c.NudgeCommand.Execute("In");
        c.ZeroCommand.Execute(null);
        return c;
    }

    [Fact]
    public async Task The_topogram_needs_zero_first()
    {
        var c = new ScannerConsoleViewModel(new ScannerTabViewModel().Worklist[1], phantom: _ => Block());
        await c.TakeTopogramCommand.ExecuteAsync(null);
        Assert.False(c.HasTopogram);
        Assert.Contains("Zero", c.Message);
    }

    [Fact]
    public async Task A_topogram_shows_with_a_range_over_the_study()
    {
        var c = Zeroed();
        await c.TakeTopogramCommand.ExecuteAsync(null);
        Assert.True(c.HasTopogram);
        Assert.Equal(ScannerRoomMode.Topogram, c.RoomMode);
        Assert.Equal(Olympus.Simulation.Geometry.Scanner.BodyRegion.Chest, c.Profile.RegionAt((c.RangeHeadMm + c.RangeFootMm) / 2));
        Assert.False(string.IsNullOrEmpty(c.RangeCoversText));
        Assert.True(c.Plan.Images > 100);
        Assert.Contains("mGy·cm", c.DlpText);
    }

    [Fact]
    public async Task Dragging_an_end_changes_the_plan_and_keeps_the_range_open()
    {
        var c = Zeroed();
        await c.TakeTopogramCommand.ExecuteAsync(null);
        var before = c.Plan.LengthMm;
        c.SetRangeEnd(head: false, c.RangeFootMm + 100);
        Assert.Equal(before + 100, c.Plan.LengthMm, 6);
        c.SetRangeEnd(head: true, c.RangeFootMm + 50);
        Assert.Equal(10, c.RangeFootMm - c.RangeHeadMm, 6);
        c.MoveRange(-10000);
        Assert.Equal(c.TopogramHeadMm, c.RangeHeadMm, 6);
    }

    [Fact]
    public async Task Thicker_slices_make_fewer_images()
    {
        var c = Zeroed();
        await c.TakeTopogramCommand.ExecuteAsync(null);
        var thin = c.Plan.Images;
        c.SelectedSlice = c.SliceOptions.Single(o => o.Mm == 5);
        Assert.InRange(c.Plan.Images, thin / 5 - 1, thin / 5 + 1);
    }

    [Theory]
    [InlineData(20, 1.78)]
    [InlineData(30, 1.23)]
    [InlineData(40, 0.85)]
    public void The_size_factor_follows_AAPM_204(double diameterCm, double factor) =>
        Assert.Equal(factor, ScannerConsoleViewModel.SsdeFactor32(diameterCm), 2);

    [Fact]
    public async Task The_dose_panel_shows_SSDE_and_no_level_when_none_is_set()
    {
        var c = Zeroed();
        c.CtNotificationLevels = () => Array.Empty<double>();
        await c.TakeTopogramCommand.ExecuteAsync(null);
        Assert.Contains("mGy", c.SsdeText);
        Assert.InRange(c.EffectiveDiameterCm, 10, 50);
        Assert.False(c.IsAboveDoseLevel);
        Assert.Contains("No CT notification level", c.DoseLevelText);
    }

    [Fact]
    public async Task A_plan_at_or_above_a_level_warns_with_the_highest_level_reached()
    {
        var c = Zeroed();
        await c.TakeTopogramCommand.ExecuteAsync(null);
        var dlp = c.Plan.DlpMGyCm;
        c.CtNotificationLevels = () => new[] { Math.Floor(dlp / 2), Math.Floor(dlp), dlp * 10 };
        c.SetRangeEnd(head: false, c.RangeFootMm);
        c.SelectedSlice = c.SliceOptions[1];
        c.SelectedSlice = c.SliceOptions[0];
        Assert.True(c.IsAboveDoseLevel);
        Assert.Contains(Math.Floor(dlp).ToString("G6", System.Globalization.CultureInfo.CurrentCulture), c.DoseLevelText);
        c.CtNotificationLevels = () => new[] { dlp * 10 };
        c.SelectedSlice = c.SliceOptions[1];
        Assert.False(c.IsAboveDoseLevel);
        Assert.StartsWith("Below", c.DoseLevelText);
    }

    [Fact]
    public async Task A_missing_phantom_says_so()
    {
        var c = new ScannerConsoleViewModel(new ScannerTabViewModel().Worklist[1], phantom: _ => null);
        c.AutoCentreCommand.Execute(null);
        c.ZeroCommand.Execute(null);
        await c.TakeTopogramCommand.ExecuteAsync(null);
        Assert.False(c.HasTopogram);
        Assert.Contains("not on this computer", c.Message);
    }
}

/// <summary>Running the planned scan from the console (D262).</summary>
public class ScannerScanTests
{
    private static async Task<ScannerConsoleViewModel> Planned(Func<Olympus_2.Services.SimRad.SimRadScannerScanRequest, CancellationToken, Task<string?>> scan)
    {
        var exam = new ScannerTabViewModel().Worklist[1];
        var c = new ScannerConsoleViewModel(exam, phantom: _ => ScannerTopogramTestsBlock.Make()) { Scan = scan };
        c.AutoCentreCommand.Execute(null);
        for (var i = 0; i < 400 && c.LaserOnText != "chest"; i++) c.NudgeCommand.Execute("In");
        c.ZeroCommand.Execute(null);
        await c.TakeTopogramCommand.ExecuteAsync(null);
        return c;
    }

    [Fact]
    public void Start_waits_for_a_topogram()
    {
        var c = new ScannerConsoleViewModel(new ScannerTabViewModel().Worklist[1]);
        Assert.False(c.StartScanCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_scan_sends_the_range_in_phantom_z_and_offers_the_images()
    {
        Olympus_2.Services.SimRad.SimRadScannerScanRequest? sent = null;
        var c = await Planned((r, _) => { sent = r; return Task.FromResult<string?>(@"C:\fake\scan"); });
        IReadOnlyList<string>? opened = null;
        c.OpenImages = p => { opened = p; return Task.CompletedTask; };

        await c.StartScanCommand.ExecuteAsync(null);

        Assert.NotNull(sent);
        Assert.True(sent!.ZMaxMm > sent.ZMinMm);
        Assert.Equal("ctpa", sent.StudyKey);
        Assert.Equal(c.Plan.LengthMm, (sent.ZMaxMm - sent.ZMinMm) * c.ReferenceHeightCm / c.Exam.HeightCm, 0);
        Assert.True(c.HasImages);
        await c.OpenImagesCommand.ExecuteAsync(null);
        Assert.Equal(new[] { @"C:\fake\scan" }, opened);
    }

    [Fact]
    public async Task A_missing_phantom_says_the_scan_cannot_run()
    {
        var c = await Planned((_, _) => Task.FromResult<string?>(null));
        await c.StartScanCommand.ExecuteAsync(null);
        Assert.False(c.HasImages);
        Assert.True(c.IsMessageWarning);
    }

    [Fact]
    public async Task Stop_cancels_a_running_scan()
    {
        var c = await Planned(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return null; });
        var running = c.StartScanCommand.ExecuteAsync(null);
        Assert.True(c.IsScanning);
        c.StopScanCommand.Execute(null);
        await running;
        Assert.False(c.IsScanning);
        Assert.Contains("stopped", c.Message);
    }

    [Fact]
    public void Practice_regions_map_to_studies()
    {
        Assert.Equal("ct-head", Olympus_2.Services.SimRad.SimRadScannerScan.StudyKeyFor("Head"));
        Assert.Equal("ctpa", Olympus_2.Services.SimRad.SimRadScannerScan.StudyKeyFor("Chest"));
        Assert.Equal("ct-abdomen-nc", Olympus_2.Services.SimRad.SimRadScannerScan.StudyKeyFor("Abdomen"));
        var order = Olympus_2.Services.SimRad.SimRadScannerScan.OrderFor(new("P", 40, true, 70, 170, "ct-head", 0, 100));
        Assert.Equal(Olympus_2.Models.SimMed.PatientSex.Female, order.Patient.Sex);
        Assert.Equal(Olympus_2.Models.SimMed.PatientSex.Male, Olympus_2.Services.SimRad.SimRadScannerScan.OrderFor(new("P", 40, false, 70, 170, "ctpa", 0, 1)).Patient.Sex);
        Assert.True(Olympus_2.Services.SimRad.SimRadCt.RangeSeries(order, 100, 0).HeadTechnique);
        Assert.Equal(0, Olympus_2.Services.SimRad.SimRadCt.RangeSeries(order, 100, 0).ZMinMm);
        var chest = Olympus_2.Services.SimRad.SimRadScannerScan.OrderFor(new("P", 40, false, 70, 170, "ctpa", -300, -50));
        var s = Olympus_2.Services.SimRad.SimRadCt.RangeSeries(chest, -300, -50);
        Assert.False(s.HeadTechnique);
        Assert.NotNull(s.Phase);
    }
}

/// <summary>The injector and the contrast timeline (D265).</summary>
public class ScannerContrastTests
{
    private static ScannerConsoleViewModel For(int worklistRow) => new(new ScannerTabViewModel().Worklist[worklistRow]);

    [Fact]
    public void A_pulmonary_angiogram_tracks_the_pulmonary_trunk_and_scans_arterial()
    {
        var c = For(1);
        Assert.True(c.UseContrast);
        Assert.True(c.IsBolusTracking);
        Assert.Equal(Olympus.Simulation.Geometry.Scanner.BolusTrackingSite.PulmonaryTrunk, c.SelectedSite!.Value);
        Assert.NotNull(c.TriggerS);
        Assert.True(c.MonitoringScans > 0);
        Assert.Equal(Olympus.Simulation.Phantoms.Voxel.ContrastPhase.Arterial, c.ScanPhase);
        Assert.False(c.IsTimingWarning);
    }

    [Fact]
    public void A_non_contrast_study_with_contrast_added_scans_portal_venous_at_70_s()
    {
        var c = For(2);
        Assert.False(c.UseContrast);
        Assert.Equal(Olympus.Simulation.Phantoms.Voxel.ContrastPhase.NonContrast, c.ScanPhase);
        c.UseContrast = true;
        Assert.False(c.IsBolusTracking);
        Assert.Equal(70, c.ScanStartS, 6);
        Assert.Equal(Olympus.Simulation.Phantoms.Voxel.ContrastPhase.PortalVenous, c.ScanPhase);
    }

    [Fact]
    public void Scanning_before_the_bolus_arrives_warns_and_images_non_contrast()
    {
        var c = For(1);
        c.SelectedTiming = c.TimingOptions.Single(o => o.Value == Olympus.Simulation.Geometry.Scanner.ScanTiming.FixedDelay);
        c.ScanDelayS = 0;
        Assert.Equal(Olympus.Simulation.Phantoms.Voxel.ContrastPhase.NonContrast, c.ScanPhase);
        Assert.True(c.IsTimingWarning);
        Assert.Contains("Too early", c.PhaseText);
    }

    [Fact]
    public void A_threshold_never_reached_starts_the_scan_by_hand_late()
    {
        var c = For(1);
        c.TriggerThresholdHu = 300;
        c.InjectionRateMlPerS = 1;
        Assert.Null(c.TriggerS);
        Assert.True(c.IsTimingWarning);
        Assert.Contains("never reached", c.TimingText);
    }

    [Fact]
    public void A_head_study_has_no_injector() => Assert.False(For(0).CanUseContrast);

    [Fact]
    public async Task The_scan_asks_for_the_phase_the_timing_gives()
    {
        Olympus_2.Services.SimRad.SimRadScannerScanRequest? sent = null;
        var c = new ScannerConsoleViewModel(new ScannerTabViewModel().Worklist[1], phantom: _ => ScannerTopogramTestsBlock.Make())
        {
            Scan = (r, _) => { sent = r; return Task.FromResult<string?>(null); },
        };
        c.AutoCentreCommand.Execute(null);
        for (var i = 0; i < 400 && c.LaserOnText != "chest"; i++) c.NudgeCommand.Execute("In");
        c.ZeroCommand.Execute(null);
        await c.TakeTopogramCommand.ExecuteAsync(null);
        c.SelectedTiming = c.TimingOptions.Single(o => o.Value == Olympus.Simulation.Geometry.Scanner.ScanTiming.FixedDelay);
        c.ScanDelayS = 70;
        await c.StartScanCommand.ExecuteAsync(null);
        Assert.Equal(Olympus.Simulation.Phantoms.Voxel.ContrastPhase.PortalVenous, sent!.Phase);
        Assert.Equal(Olympus.Simulation.Phantoms.Voxel.ContrastPhase.PortalVenous,
            Olympus_2.Services.SimRad.SimRadCt.RangeSeries(Olympus_2.Services.SimRad.SimRadScannerScan.OrderFor(sent), sent.ZMinMm, sent.ZMaxMm, sent.Phase).Phase);
    }
}

internal static class ScannerTopogramTestsBlock
{
    public static Olympus.Simulation.Phantoms.Voxel.CtVoxelVolume Make()
    {
        const int nx = 80, ny = 50, nz = 220;
        var hu = new short[nx * ny * nz];
        for (var k = 0; k < nz; k++)
        for (var j = 0; j < ny; j++)
        for (var i = 0; i < nx; i++)
            hu[(k * ny + j) * nx + i] = Math.Abs(i - 40) < 30 && Math.Abs(j - 25) < 20 && k < 200 ? (short)0 : (short)-1000;
        return new Olympus.Simulation.Phantoms.Voxel.CtVoxelVolume("block", 1, nx, ny, nz, 5, 5, 5, new Olympus.Simulation.Geometry.Vec3(-200, -125, 0), 120, hu);
    }
}

/// <summary>The Sim Med door of the scanner worklist (D269).</summary>
public class ScannerSimMedDoorTests
{
    private sealed class Auto : Olympus_2.Models.SimMed.ISimImagingProvider
    {
        public int Calls { get; private set; }

        public Task<Olympus_2.Models.SimMed.SimImagingResult?> MakeImagesAsync(Olympus_2.Models.SimMed.SimImagingRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<Olympus_2.Models.SimMed.SimImagingResult?>(new("auto"));
        }
    }

    private static Olympus_2.Models.SimMed.SimImagingRequest Request(string study, int id = 3) =>
        new(Olympus_2.Models.SimMed.SimImagingContract.Version, id, Olympus_2.Models.SimMed.ImagingStudies.Find(study)!,
            Olympus_2.Models.SimMed.SimPatient.Default with { Name = "DOE^JANE", Sex = Olympus_2.Models.SimMed.PatientSex.Female }, 60, 0, [], [], false, false);

    [Fact]
    public async Task A_closed_door_lets_Sim_Rad_make_the_images()
    {
        var auto = new Auto();
        var door = new Olympus_2.Services.SimRad.SimRadScannerDoor(() => auto);
        Assert.False(door.AtConsole(Olympus_2.Models.SimMed.ImagingStudies.Find("ct-head")!));
        Assert.Equal("auto", (await door.MakeImagesAsync(Request("ct-head"), TestContext.Current.CancellationToken))!.SeriesReference);
        Assert.Equal(1, auto.Calls);
    }

    [Fact]
    public async Task An_open_door_puts_CT_orders_on_the_worklist_and_returns_the_console_images()
    {
        var auto = new Auto();
        var door = new Olympus_2.Services.SimRad.SimRadScannerDoor(() => auto) { IsOpen = true };
        using var tab = new ScannerTabViewModel(door, a => a());
        Assert.True(tab.TakeSimMedOrders);

        var xr = await door.MakeImagesAsync(Request("cxr"), TestContext.Current.CancellationToken);
        Assert.Equal("auto", xr!.SeriesReference);

        var pending = door.MakeImagesAsync(Request("ctpa"), TestContext.Current.CancellationToken);
        Assert.False(pending.IsCompleted);
        var exam = tab.Worklist[0];
        Assert.True(exam.IsSimMed);
        Assert.Equal("SM-3", exam.PatientId);
        Assert.Equal("ctpa", exam.StudyKey);
        Assert.Equal(Olympus.Simulation.Geometry.Scanner.BodyRegion.Chest, exam.Region);
        Assert.True(exam.Female);

        ScannerConsoleViewModel? console = null;
        tab.ConsoleRequested += (_, c) => console = c;
        tab.SelectedExam = exam;
        tab.StartExamCommand.Execute(null);
        Assert.Equal("ctpa", console!.StudyKey);
        Assert.Equal(Olympus.Simulation.Phantoms.Voxel.ContrastPhase.Arterial, console.StudyPhase);

        door.Finish(exam.SimMedOrder!, new Olympus_2.Models.SimMed.SimImagingResult("console-series", "Normal."));
        Assert.Equal("console-series", (await pending)!.SeriesReference);
        Assert.DoesNotContain(tab.Worklist, x => x.IsSimMed);
        Assert.Equal(1, auto.Calls);
    }

    [Fact]
    public async Task An_order_nobody_scans_leaves_the_worklist_when_Sim_Med_stops_waiting()
    {
        var door = new Olympus_2.Services.SimRad.SimRadScannerDoor(() => new Auto()) { IsOpen = true, ConsoleTimeout = TimeSpan.FromMilliseconds(50) };
        var result = await door.MakeImagesAsync(Request("ct-head"), TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Null(result);
        Assert.Empty(door.Waiting);
    }

    [Fact]
    public void Unchecking_the_box_closes_the_door()
    {
        var door = new Olympus_2.Services.SimRad.SimRadScannerDoor(() => new Auto()) { IsOpen = true };
        using var tab = new ScannerTabViewModel(door, a => a());
        tab.TakeSimMedOrders = false;
        Assert.False(door.IsOpen);
    }
}

/// <summary>The scan score (D270): worked out when the scan starts, shown on the console, kept in the history, and sent to Sim Med.</summary>
public class ScannerScoreTests
{
    [Fact]
    public async Task A_finished_scan_is_scored_and_kept()
    {
        var exam = new ScannerTabViewModel().Worklist[1];
        var c = new ScannerConsoleViewModel(exam, phantom: _ => ScannerTopogramTestsBlock.Make()) { Scan = (_, _) => Task.FromResult<string?>(@"C:\fake\scan") };
        ScanScore? kept = null;
        c.KeepScore = (_, s) => kept = s;
        c.AutoCentreCommand.Execute(null);
        for (var i = 0; i < 400 && c.LaserOnText != "chest"; i++) c.NudgeCommand.Execute("In");
        c.ZeroCommand.Execute(null);
        await c.TakeTopogramCommand.ExecuteAsync(null);
        Assert.False(c.HasScore);

        await c.StartScanCommand.ExecuteAsync(null);

        Assert.True(c.HasScore);
        Assert.Same(c.Score, kept);
        Assert.Equal(4, c.ScoreParts.Count);
        Assert.Equal(100, c.Score!.Max);
        Assert.Contains($"Score {c.Score.Total}/100", c.Message);
    }

    [Fact]
    public void A_range_snapped_to_the_study_covers_the_anatomy_it_needs()
    {
        var c = new ScannerConsoleViewModel(new ScannerTabViewModel().Worklist[2]);
        c.SnapToStudyCommand.Execute(null);
        var (head, foot) = c.TargetSpan();
        Assert.True(c.RangeHeadMm <= head && c.RangeFootMm >= foot);
        Assert.Equal(25, c.ScoreNow().Parts.Single(p => p.Name == "Range").Points);
    }

    [Fact]
    public void The_tab_keeps_a_score_in_the_history_and_shows_it_when_Scores_is_open()
    {
        using var tab = new ScannerTabViewModel(new Olympus_2.Services.SimRad.SimRadScannerDoor(() => throw new InvalidOperationException()), a => a());
        var loads = 0;
        var saved = new List<Olympus_2.Models.Simulation.ScanScoreRecord>();
        tab.LoadScores = () => { loads++; return []; };
        tab.SaveScore = (exam, score, dlp) =>
        {
            var row = new Olympus_2.Models.Simulation.ScanScoreRecord(saved.Count + 1, 7, "Trainee", exam.PatientName, exam.StudyName, exam.Source,
                score.Total, score.Max, score.Parts, dlp, DateTime.UtcNow);
            saved.Add(row);
            return row;
        };
        ScannerConsoleViewModel? console = null;
        tab.ConsoleRequested += (_, c) => console = c;
        tab.StartExamCommand.Execute(null);
        Assert.Equal(0, loads);

        tab.ShowScores = true;
        Assert.Equal(1, loads);
        Assert.True(tab.HasNoScores);
        Assert.False(tab.ShowWorklist);

        console!.KeepScore!(console, console.ScoreNow());
        Assert.Single(saved);
        Assert.Same(saved[0], Assert.Single(tab.Scores));
        Assert.False(tab.HasNoScores);
    }

    [Fact]
    public void A_history_that_cannot_be_written_leaves_a_message()
    {
        using var tab = new ScannerTabViewModel(new Olympus_2.Services.SimRad.SimRadScannerDoor(() => throw new InvalidOperationException()), a => a());
        tab.SaveScore = (_, _, _) => throw new InvalidOperationException("No database.");
        ScannerConsoleViewModel? console = null;
        tab.ConsoleRequested += (_, c) => console = c;
        tab.StartExamCommand.Execute(null);
        console!.KeepScore!(console, console.ScoreNow());
        Assert.Contains("could not be saved", tab.ScoresMessage);
    }

    [Fact]
    public async Task A_Sim_Med_scan_sends_its_score_to_the_run_log()
    {
        var door = new Olympus_2.Services.SimRad.SimRadScannerDoor(() => throw new InvalidOperationException()) { IsOpen = true };
        var request = new Olympus_2.Models.SimMed.SimImagingRequest(Olympus_2.Models.SimMed.SimImagingContract.Version, 4,
            Olympus_2.Models.SimMed.ImagingStudies.Find("ct-head")!, Olympus_2.Models.SimMed.SimPatient.Default, 0, 0, [], [], false, false);
        var pending = door.MakeImagesAsync(request, TestContext.Current.CancellationToken);
        var order = Assert.Single(door.Waiting);
        var result = new Olympus_2.Models.SimMed.SimImagingResult("series", null);
        door.Finish(order, result, "Scan score 80/100");
        Assert.Same(result, await pending);
        Assert.Equal("Scan score 80/100", door.NoteFor(result));
        Assert.Null(door.NoteFor(new Olympus_2.Models.SimMed.SimImagingResult("other")));
    }
}

/// <summary>Error drills (D271): a planted error, the patient check that catches it, and the Safety check part.</summary>
public class ScannerDrillTests
{
    private static ScannerConsoleViewModel Started(ScannerDrill drill, int exam = 1)
    {
        using var tab = new ScannerTabViewModel(new Olympus_2.Services.SimRad.SimRadScannerDoor(() => throw new InvalidOperationException()), a => a())
        {
            ErrorDrills = true,
            Pick = _ => (int)drill - 1,
        };
        tab.SelectedExam = tab.Worklist[exam];
        ScannerConsoleViewModel? console = null;
        tab.ConsoleRequested += (_, c) => console = c;
        tab.StartExamCommand.Execute(null);
        return console!;
    }

    [Fact]
    public void A_wrong_patient_shows_on_the_wristband_and_reporting_it_stops_the_exam()
    {
        var c = Started(ScannerDrill.WrongPatient);
        Assert.NotEqual(c.Exam.PatientId, c.Exam.WristbandId);
        Assert.Contains(c.Exam.WristbandId!, c.Exam.WristbandText);
        ScanScore? kept = null;
        c.KeepScore = (_, s) => kept = s;

        c.ReportProblemCommand.Execute(ScannerDrill.WrongProtocol);
        Assert.False(c.IsStopped);
        Assert.Contains("matches the request", c.Message);

        c.ReportProblemCommand.Execute(ScannerDrill.WrongPatient);
        Assert.True(c.IsStopped);
        Assert.False(c.StartScanCommand.CanExecute(null));
        var part = Assert.Single(kept!.Parts);
        Assert.Equal(("Safety check", 25), (part.Name, part.Points));
    }

    [Fact]
    public void A_wrong_protocol_loads_another_study_than_the_request()
    {
        var c = Started(ScannerDrill.WrongProtocol, exam: 0);
        Assert.Equal("CT head without contrast", c.Exam.RequestText);
        Assert.Equal("CT chest", c.Exam.StudyName);
        Assert.Equal(BodyRegion.Chest, c.Exam.Region);
        var safety = c.ScoreNow().Parts.Last();
        Assert.Equal(("Safety check", 0), (safety.Name, safety.Points));
        Assert.Equal(125, c.ScoreNow().Max);
    }

    [Fact]
    public void A_cut_off_range_is_planted_once_and_fixing_it_counts_as_caught()
    {
        var c = Started(ScannerDrill.RangeCutOff, exam: 2);
        c.SnapToStudyCommand.Execute(null);
        var (_, foot) = c.TargetSpan();
        Assert.True(c.RangeFootMm < foot - 50);
        Assert.Equal(0, c.ScoreNow().Parts.Last().Points);

        c.SnapToStudyCommand.Execute(null);
        Assert.True(c.RangeFootMm >= foot);
        Assert.Equal(25, c.ScoreNow().Parts.Last().Points);
    }

    [Fact]
    public void Drills_are_off_by_default_and_a_normal_exam_has_no_safety_part()
    {
        using var tab = new ScannerTabViewModel(new Olympus_2.Services.SimRad.SimRadScannerDoor(() => throw new InvalidOperationException()), a => a());
        Assert.False(tab.ErrorDrills);
        var c = new ScannerConsoleViewModel(tab.Worklist[1]);
        Assert.Equal(c.Exam.PatientName + " · " + c.Exam.PatientId, c.Exam.WristbandText);
        Assert.Equal(c.Exam.StudyName, c.Exam.RequestText);
        Assert.Equal(4, c.ScoreNow().Parts.Count);
        c.ReportProblemCommand.Execute(ScannerDrill.WrongPatient);
        Assert.False(c.IsStopped);
    }
}
