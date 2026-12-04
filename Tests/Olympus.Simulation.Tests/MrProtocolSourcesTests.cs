using Olympus.Simulation.Physics.Mr;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The stroke protocol's parameters that had no source (D6: each parameter cited). Echo trains, echo spacings and phase-encode
/// directions follow the Siemens MAGNETOM Avanto 1.5 T (syngo MR B17) printouts of the UCSF QUEST protocol v1.0; the T1 SE matrix is
/// Srivastava 2008's; the readout runs along the larger field of view, as every Siemens printout states the phase FoV as a percentage
/// (at most 100 %) of the read FoV; the 3 T SWI partitions follow from Nandigam 2009 Table 1's acquisition time.
/// </summary>
public class MrProtocolSourcesTests(ITestOutputHelper output)
{
    private static MrSeries Series(string name) => MrProtocols.Stroke1p5T.Series.Single(s => s.Name == name);

    [Fact]
    public void Every_series_reads_along_its_larger_field_of_view()
    {
        foreach (MrSeries s in MrProtocols.Stroke1p5T.Series.Append(MrProtocols.Swi3T))
            Assert.True(s.PhaseFovMm <= s.ReadoutFovMm, $"{s.Name}: phase FOV {s.PhaseFovMm} mm exceeds the read FOV {s.ReadoutFovMm} mm");
    }

    [Fact]
    public void Turbo_spin_echo_trains_and_phase_directions_follow_the_Avanto_printouts()
    {
        MrSeries flair = Series("FLAIR"), t2 = Series("T2 TSE");
        Assert.Equal((16, 13.0, PhaseEncodeAxis.AnteriorPosterior), (flair.EchoTrainLength, flair.EchoSpacingMs, flair.PhaseAxis));
        Assert.Equal((16, 10.2, PhaseEncodeAxis.LeftRight), (t2.EchoTrainLength, t2.EchoSpacingMs, t2.PhaseAxis));
        Assert.Equal(PhaseEncodeAxis.LeftRight, Series("T2* GRE").PhaseAxis);
        Assert.Equal(PhaseEncodeAxis.AnteriorPosterior, Series("DWI").PhaseAxis);
    }

    [Fact]
    public void The_T1_spin_echo_matrix_is_Srivastavas()
    {
        MrSeries t1 = Series("T1 SE");
        Assert.Equal((256, 198), (t1.ReadoutMatrix, t1.PhaseMatrix));
    }

    [Fact]
    public void The_SWI_partitions_follow_from_its_acquisition_time()
    {
        // Nandigam 2009 Table 1 (3 T SWI): 9 min, TR 27 ms, 299 phase lines, 1 average; no parallel imaging or partial Fourier stated
        int partitions = (int)Math.Round(9 * 60_000 / (27.0 * 299));
        Assert.Equal(partitions, MrProtocols.Swi3T.Slices);
        Assert.Equal((27.0, 299, 1), (MrProtocols.Swi3T.TrMs, MrProtocols.Swi3T.PhaseMatrix, MrProtocols.Swi3T.Averages));
    }

    [Fact]
    public void No_parameter_is_left_unsourced()
    {
        foreach (MrSeries s in MrProtocols.Stroke1p5T.Series.Append(MrProtocols.Swi3T))
            Assert.Empty(s.UnsourcedParameters);
    }

    [Fact]
    public void The_T1_spin_echo_is_phase_encoded_front_to_back_and_the_SWI_side_to_side()
    {
        // T1 SE: the scanner sets it; anterior-posterior is the usual choice for an axial (the practice's physicist, 2026-12-04).
        // SWI: Nandigam's 150 mm phase FOV cannot hold a head front to back without wrap, so its phase runs left-right.
        Assert.Equal(PhaseEncodeAxis.AnteriorPosterior, Series("T1 SE").PhaseAxis);
        Assert.Equal(PhaseEncodeAxis.LeftRight, MrProtocols.Swi3T.PhaseAxis);
    }

    /// <summary>
    /// The phase FOVs against BrainWeb subject 04's head, scalp included, over the slices with brain in them (explicit: reads the
    /// models from the data folder, OLYMPUS_BRAINWEB_DIR). The 1.5 T series hold the head along their phase axis, so nothing folds
    /// over. The SWI's 150 mm holds it along neither axis; left-right is the shorter one, so it folds over least there.
    /// </summary>
    [Fact(Explicit = true)]
    public void The_phase_fovs_hold_the_brainweb_head_and_the_swi_folds_least_left_right()
    {
        string folder = Environment.GetEnvironmentVariable("OLYMPUS_BRAINWEB_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\brain";
        MrHeadModel head = BrainWebModel.Load(folder, "04", cancellationToken: TestContext.Current.CancellationToken);
        (double lr, double ap) = BrainSliceExtentMm(head);
        output.WriteLine($"BrainWeb 04, brain slices: head up to {lr:F0} mm left-right, {ap:F0} mm front to back");

        foreach (MrSeries s in MrProtocols.Stroke1p5T.Series)
        {
            double along = s.PhaseAxis == PhaseEncodeAxis.LeftRight ? lr : ap;
            Assert.True(s.PhaseFovMm >= along, $"{s.Name}: phase FOV {s.PhaseFovMm} mm < head {along:F0} mm");
        }
        Assert.True(lr < ap);
    }

    /// <summary>The head's widest extents (any tissue at least half the voxel) over the slices with at least 1000 mm² of grey matter.</summary>
    private static (double LeftRight, double FrontToBack) BrainSliceExtentMm(MrHeadModel head)
    {
        int grey = head.TissueKeys.ToList().IndexOf("brain-grey");
        double voxelMm2 = head.SpacingMm * head.SpacingMm;
        int lr = 0, ap = 0;
        for (int z = 0; z < head.Nz; z++)
        {
            int greyCount = 0;
            ReadOnlySpan<byte> g = head.Fractions(grey);
            for (int y = 0; y < head.Ny; y++)
                for (int x = 0; x < head.Nx; x++)
                    if (g[(int)head.Index(x, y, z)] >= 128) greyCount++;
            if (greyCount * voxelMm2 < 1000) continue;

            int x0 = int.MaxValue, x1 = -1, y0 = int.MaxValue, y1 = -1;
            for (int t = 0; t < head.TissueKeys.Count; t++)
            {
                ReadOnlySpan<byte> f = head.Fractions(t);
                for (int y = 0; y < head.Ny; y++)
                    for (int x = 0; x < head.Nx; x++)
                    {
                        if (f[(int)head.Index(x, y, z)] < 128) continue;
                        x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                    }
            }
            lr = Math.Max(lr, x1 - x0 + 1);
            ap = Math.Max(ap, y1 - y0 + 1);
        }
        return (lr * head.SpacingMm, ap * head.SpacingMm);
    }
}
