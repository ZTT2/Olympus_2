using Olympus.Simulation.Physics.Mr;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The stroke protocol's parameters that had no source (D6: each parameter cited). Echo trains, echo spacings and phase-encode
/// directions follow the Siemens MAGNETOM Avanto 1.5 T (syngo MR B17) printouts of the UCSF QUEST protocol v1.0; the T1 SE matrix is
/// Srivastava 2008's; the readout runs along the larger field of view, as every Siemens printout states the phase FoV as a percentage
/// (at most 100 %) of the read FoV; the 3 T SWI partitions follow from Nandigam 2009 Table 1's acquisition time.
/// </summary>
public class MrProtocolSourcesTests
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
    public void Only_the_phase_encode_directions_of_T1_SE_and_SWI_remain_unsourced()
    {
        foreach (MrSeries s in MrProtocols.Stroke1p5T.Series.Where(s => s.Name != "T1 SE"))
            Assert.Empty(s.UnsourcedParameters);
        Assert.Equal(["phase-encode direction (left-right)"], Series("T1 SE").UnsourcedParameters);
        Assert.Equal(["phase-encode direction (left-right)"], MrProtocols.Swi3T.UnsourcedParameters);
    }
}
