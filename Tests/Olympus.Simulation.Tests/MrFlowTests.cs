using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>Flow voids (D266): spin-echo washout of flowing blood.</summary>
public class MrFlowTests
{
    [Fact]
    public void Washout_follows_bradleys_slice_crossing_rule()
    {
        // Bradley 1984's worked numbers: a 10 mm slice and TE 50 ms lose all signal at 400 mm/s (10 mm in 25 ms)
        Assert.Equal(0, MrFlow.Remaining(true, 50, 10, 400, 1), 12);
        Assert.Equal(0.5, MrFlow.Remaining(true, 50, 10, 200, 1), 12);
        Assert.Equal(1, MrFlow.Remaining(true, 50, 10, 0, 1), 12);
        Assert.Equal(1, MrFlow.Remaining(false, 50, 10, 400, 1), 12);        // a gradient echo keeps its blood
        Assert.Equal(1, MrFlow.Remaining(true, 50, 10, 400, 0), 12);         // flow in the slice's plane stays in it
        Assert.Equal(0, MrFlow.Remaining(true, 50, 10, 4000, -1), 12);       // either direction, clamped
        Assert.Equal(MrFlow.ArterialVelocityMmPerS, MrFlow.VelocityOf("blood-arterial"));
        Assert.Null(MrFlow.VelocityOf(MrLesions.ClotCore));                  // a clot does not flow
        Assert.True(MrFlow.IsSpinEcho(MrSequenceKind.DiffusionEpi) && !MrFlow.IsSpinEcho(MrSequenceKind.GradientEcho));
    }

    [Fact]
    public void An_axial_t2_shows_the_aorta_dark_and_a_gradient_echo_keeps_it()
    {
        // a 20 mm "aorta" of arterial blood running head to foot through muscle
        string[] keys = ["muscle-skeletal", "blood-arterial"];
        const int n = 32;
        const double d = 4.0;
        var maps = keys.Select(_ => new byte[n * n * n]).ToArray();
        for (int z = 0; z < n; z++)
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    bool vessel = Math.Pow((x - n / 2.0) * d, 2) + Math.Pow((y - n / 2.0) * d, 2) < 100;
                    maps[vessel ? 1 : 0][(z * n + y) * n + x] = 255;
                }
        var model = new MrHeadModel(n, n, n, d, (-n * d / 2, -n * d / 2, -n * d / 2), keys, maps);
        var series = MrProtocols.Abdomen1p5T(1).Series.Where(s => s.Name is "T2 FS FSE" or "T1 in-phase")
            .Select(s => s with { ReadoutMatrix = 32, PhaseMatrix = 32, ReadoutFovMm = 128, PhaseFovMm = 128 }).ToList();
        double Centre(bool flow, string name)
        {
            MrStudyResult r = MrStudyPipeline.Run(new MrStudyRequest(model, series) { Noise = false, CentreMm = (0, 0, 0), FlowVoids = flow, FieldMapMm = 8 },
                TestContext.Current.CancellationToken);
            MrImage i = r.Series.Single(s => s.Description == name).Images[0];
            return i.Pixels[i.Rows / 2 * i.Columns + i.Columns / 2];
        }
        Assert.True(Centre(true, "T2 FS FSE") < 0.05 * Centre(false, "T2 FS FSE"));   // 465 mm/s crosses 7 mm in far less than 51 ms
        Assert.Equal(Centre(false, "T1 in-phase"), Centre(true, "T1 in-phase"), 6);
    }
}
