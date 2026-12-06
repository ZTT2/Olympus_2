using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>Free breathing (D267): the abdominal wall's motion puts ghosts along the phase-encode axis.</summary>
public class MrBreathingTests
{
    [Fact]
    public void Lines_come_one_per_tr_or_one_shot_per_tr_and_epi_is_frozen()
    {
        MrProtocol p = MrProtocols.Abdomen1p5T(1);
        double[] gre = MrBreathing.LineSeconds(p.Series.Single(s => s.Name == "T1 in-phase"), 128)!;
        Assert.Equal(0.210, gre[1], 9);                                    // TR 210 ms
        Assert.Equal(127 * 0.210, gre[127], 9);
        double[] tse = MrBreathing.LineSeconds(p.Series.Single(s => s.Name == "T2 FS FSE"), 192)!;
        Assert.Equal(tse[0], tse[192 / 13], 9);                            // the next segment's first line is in the first shot
        Assert.Null(MrBreathing.LineSeconds(p.Series.Single(s => s.Kind == MrSequenceKind.DiffusionEpi), 128));
        Assert.Equal(60.0 / 16, MrBreathing.QuietFreeBreathing.PeriodS, 9);
    }

    [Fact]
    public void The_front_moves_most_and_air_not_at_all()
    {
        // a 4 × 4 slice: rows are anterior (−y) to posterior; body in the middle two columns
        float[][] f = [new float[16]];
        for (int r = 0; r < 4; r++) { f[0][r * 4 + 1] = 1; f[0][r * 4 + 2] = 1; }
        float[] w = MrBreathing.QuietFreeBreathing.Weights(f, 4, 4, false, 4, (1, 0, 0), (0, 1, 0), 2.0);
        Assert.Equal(1.0, w[1], 6);                                        // front row
        Assert.Equal(0, w[13], 6);                                         // back row: on the table
        Assert.Equal(0, w[0]);                                             // air
    }

    [Fact]
    public void Breathing_puts_ghosts_outside_the_body_and_a_held_breath_none()
    {
        // a block of fat (bright on T1) in air
        string[] keys = ["adipose"];
        const int n = 32;
        const double d = 4.0;
        var maps = new[] { new byte[n * n * n] };
        for (int z = 0; z < n; z++)
            for (int y = 10; y < 22; y++)
                for (int x = 8; x < 24; x++) maps[0][(z * n + y) * n + x] = 255;
        var model = new MrHeadModel(n, n, n, d, (-n * d / 2, -n * d / 2, -n * d / 2), keys, maps);
        var series = MrProtocols.Abdomen1p5T(1).Series.Where(s => s.Name == "T1 in-phase")
            .Select(s => s with { ReadoutMatrix = 32, PhaseMatrix = 32, ReadoutFovMm = 128, PhaseFovMm = 128 }).ToList();
        double Outside(MrBreathing? b)
        {
            MrStudyResult r = MrStudyPipeline.Run(new MrStudyRequest(model, series) { Noise = false, CentreMm = (0, 0, 0), Breathing = b, FieldMapMm = 8 },
                TestContext.Current.CancellationToken);
            MrImage i = r.Series[0].Images[0];
            double sum = 0;
            for (int row = 0; row < 4; row++)                              // the top rows: air in front of the block
                for (int c = 0; c < i.Columns; c++) sum += i.Pixels[row * i.Columns + c];
            return sum;
        }
        double held = Outside(null), free = Outside(MrBreathing.QuietFreeBreathing);
        Assert.True(free > 20 * Math.Max(held, 1e-6), $"held {held}, free {free}");
    }
}
