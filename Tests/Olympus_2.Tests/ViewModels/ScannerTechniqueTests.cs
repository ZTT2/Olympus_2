using Olympus.Simulation.Geometry.Scanner;
using Olympus_2.Models;
using Olympus_2.ViewModels.Scanner;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The console's protocol and technique card, and the protocol's topogram (D279).</summary>
public class ScannerTechniqueTests
{
    private static ScannerConsoleViewModel Zeroed(int row = 1)
    {
        var exam = new ScannerTabViewModel().Worklist[row];
        var c = new ScannerConsoleViewModel(exam, phantom: _ => ScannerTopogramTestsBlock.Make())
        {
            Scan = (_, _) => Task.FromResult<string?>(@"C:\fake\scan"),
            Wait = (_, _) => Task.CompletedTask,
        };
        c.AutoCentreCommand.Execute(null);
        for (var i = 0; i < 400 && c.LaserOnText != "chest"; i++) c.NudgeCommand.Execute("In");
        c.ZeroCommand.Execute(null);
        return c;
    }

    [Fact]
    public void A_console_loads_Sim_Rads_protocol_for_the_exam_region()
    {
        var c = Zeroed();
        Assert.True(c.Protocol!.IsSimRad);
        Assert.Equal(CtTechnique.For(BodyRegion.Chest), c.Technique);
        Assert.False(c.TechniqueChanged);
    }

    [Fact]
    public async Task The_topogram_covers_only_the_protocols_length_and_its_dose_counts_in_the_exam()
    {
        var c = Zeroed();
        c.TopogramLengthMm = 300;
        await c.TakeTopogramCommand.ExecuteAsync(null);
        Assert.True(c.HasTopogram);
        Assert.InRange(c.TopogramFootMm - c.TopogramHeadMm, 280, 320);
        Assert.NotNull(c.TakenTopogram);
        Assert.Equal(c.Plan.DlpMGyCm + c.TakenTopogram!.DlpMGyCm, c.ExamDlpMGyCm, 6);
        Assert.InRange(c.RangeHeadMm, c.TopogramHeadMm, c.TopogramFootMm);
        Assert.InRange(c.RangeFootMm, c.TopogramHeadMm, c.TopogramFootMm);
    }

    [Fact]
    public async Task Both_views_give_a_lateral_topogram_beside_the_AP_one()
    {
        var c = Zeroed();
        c.TopogramLateral = true;
        await c.TakeTopogramCommand.ExecuteAsync(null);
        Assert.True(c.HasLateralTopogram);
        Assert.Equal(c.Topogram!.Height, c.LateralTopogram!.Height);
        Assert.Equal(2, c.TakenTopogram!.Views);
    }

    [Fact]
    public async Task A_topogram_needs_a_view()
    {
        var c = Zeroed();
        c.TopogramAp = false;
        await c.TakeTopogramCommand.ExecuteAsync(null);
        Assert.False(c.HasTopogram);
        Assert.Contains("view", c.Message);
    }

    [Fact]
    public async Task A_lower_kv_lowers_the_plans_dose_and_goes_to_the_image_engine()
    {
        var c = Zeroed();
        await c.TakeTopogramCommand.ExecuteAsync(null);
        var before = c.Plan.CtdiVolMGy;
        c.SelectedKv = c.KvOptions.Single(o => o.Value == 100);
        Assert.True(c.Plan.CtdiVolMGy < before);
        Assert.True(c.TechniqueChanged);
        Assert.Equal(100, c.EngineTechnique().Kv);

        c.ResetTechniqueCommand.Execute(null);
        Assert.Equal(before, c.Plan.CtdiVolMGy, 6);
    }

    [Fact]
    public async Task More_mAs_gives_the_engine_more_and_a_sharp_kernel_says_noisier()
    {
        var c = Zeroed();
        await c.TakeTopogramCommand.ExecuteAsync(null);
        c.RefMas = c.RefMas * 2;
        Assert.InRange(c.EngineTechnique().MasFactor, 1.9, 2.1);
        c.RefMas = c.RefMas / 2;
        c.SelectedKernel = c.KernelOptions.Single(o => o.Value == CtKernelChoice.Bone);
        Assert.True(c.IsNoisy);
        Assert.NotNull(c.TechniqueWarning);
    }

    [Fact]
    public async Task A_technique_outside_the_limits_stops_the_scan()
    {
        var c = Zeroed();
        await c.TakeTopogramCommand.ExecuteAsync(null);
        Assert.True(c.StartScanCommand.CanExecute(null));
        c.SelectedCollimation = c.CollimationOptions.Single(o => o.Value.Rows == 16);
        c.SelectedSlice = c.SliceOptions.Single(o => o.Mm == 0.6);
        Assert.False(c.StartScanCommand.CanExecute(null));
        Assert.Contains("thinner", c.TechniqueWarning);
    }

    [Fact]
    public async Task The_scan_request_carries_the_technique()
    {
        Olympus_2.Services.SimRad.SimRadScannerScanRequest? sent = null;
        var c = Zeroed();
        c.Scan = (r, _) => { sent = r; return Task.FromResult<string?>(@"C:\fake\scan"); };
        await c.TakeTopogramCommand.ExecuteAsync(null);
        c.SelectedKv = c.KvOptions.Single(o => o.Value == 140);
        await c.StartScanCommand.ExecuteAsync(null);
        Assert.Equal(140, sent!.Technique!.Kv);
    }

    [Fact]
    public void A_clinical_protocol_becomes_the_consoles_technique()
    {
        var values = new Dictionary<string, string?>
        {
            ["kvp"] = "100", ["refMas"] = "150", ["rotation"] = "0.33", ["pitch"] = "0.9", ["collimation"] = "128 × 0.6",
            ["sliceThickness"] = "3", ["kernel"] = "Br64 bone", ["tcm"] = "CARE Dose4D",
        };
        var p = new ClinicalProtocol(7, 1, null, null, ClinicalProtocolKind.Ct, "Chest routine", "Chest", "Adult", ClinicalProtocolStatus.Active,
            null, values, [], null, null, null, DateTime.Today);

        var s = ScannerProtocol.From(p, "Site library")!;

        Assert.Equal(BodyRegion.Chest, s.Region);
        Assert.Equal(100, s.Technique.Kv);
        Assert.Equal(150, s.Technique.RefMas);
        Assert.Equal(0.33, s.Technique.RotationS);
        Assert.Equal(0.9, s.Technique.Pitch);
        Assert.Equal(128, s.Technique.Rows);
        Assert.Equal(3, s.Technique.SliceMm);
        Assert.Equal(CtKernelChoice.Bone, s.Technique.Kernel);
        Assert.True(s.Technique.Modulation);
        Assert.Null(ScannerProtocol.From(p with { BodyRegion = "Spine" }, "Site library"));
    }

    [Fact]
    public void A_protocol_picked_on_the_figure_loads_in_the_next_console_of_its_region()
    {
        var page = new ScannerTabViewModel();
        var mine = CtTechnique.For(BodyRegion.Chest) with { Kv = 100 };
        page.ClinicalProtocolSource = () => [new ScannerProtocol("Low-dose chest", "CT 1", BodyRegion.Chest, mine, TopogramPlanSetting.For(BodyRegion.Chest))];
        page.LoadProtocols();
        Assert.Equal(2, page.ProtocolCounts["Chest"]);
        var item = page.ProtocolMapItems.Single(i => i.Title == "Low-dose chest");
        page.PickProtocolCommand.Execute(item.Tag);

        ScannerConsoleViewModel? asked = null;
        page.ConsoleRequested += (_, c) => asked = c;
        page.SelectedExam = page.Worklist.First(e => e.Region == BodyRegion.Chest);
        page.StartExamCommand.Execute(null);

        Assert.Equal("Low-dose chest", asked!.Protocol!.Name);
        Assert.Equal(100, asked.Technique.Kv);
        Assert.Equal(2, asked.Protocols.Count);
        page.Dispose();
    }
}
