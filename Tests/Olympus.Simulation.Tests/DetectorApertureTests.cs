using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 3.1b (amended): the optional detector aperture <c>apertureMm</c> on <see cref="CtDetectorLayout"/> (at the isocentre). Left out it
/// equals the channel pitch and the unit's text, so its stage-key hash, is unchanged; set, it round-trips with schema version 1, changes the
/// unit hash (the pipeline's UnitHash is the SHA-256 of <see cref="SimulatedUnitJson.Write"/>, CtAcquisitionPipeline.cs:225) and sets the
/// projector's sub-ray aperture and the analytic blur.
/// </summary>
public class DetectorApertureTests
{
    private const double EditedApertureMm = 1.2;

    private static SimulatedUnitDefinition Generic => BuiltInDefinitions.Units.Get("generic-ct-64@1");

    private static SimulatedUnitDefinition WithAperture(double? apertureMm)
    {
        SimulatedUnitDefinition u = Generic;
        CtUnitParameters ct = u.Ct!;
        return u with { Ct = ct with { Detector = ct.Detector with { ApertureMm = apertureMm } } };
    }

    private static string UnitHash(SimulatedUnitDefinition u) => StageKey.Sha256(SimulatedUnitJson.Write(u));

    [Fact]
    public void Left_out_the_aperture_is_the_pitch_and_the_unit_text_is_unchanged()
    {
        SimulatedUnitDefinition u = Generic;
        Assert.Null(u.Ct!.Detector.ApertureMm);
        string text = SimulatedUnitJson.Write(u);
        Assert.DoesNotContain("apertureMm", text);
        Assert.Equal(text, SimulatedUnitJson.Write(WithAperture(null)));
        FanBeamGeometry g = FanBeamGeometry.FromUnit(u);
        Assert.Null(g.DetectorApertureMm);
        Assert.Equal(g.ChannelPitchRad, g.DetectorApertureRad);
        Assert.Equal(g.SourceToIsocentreMm * g.ChannelPitchRad, Blur.ApertureAtIsocentreMm(g)); // bit-identical to the pitch rule
        Assert.InRange(Blur.ApertureAtIsocentreMm(g), 0.57, 0.58); // 570 mm × 52°/896
    }

    [Fact]
    public void A_set_aperture_round_trips_with_schema_version_one_and_changes_the_unit_hash()
    {
        SimulatedUnitDefinition edited = WithAperture(EditedApertureMm);
        string text = SimulatedUnitJson.Write(edited);
        Assert.Contains("\"apertureMm\": 1.2", text);
        Assert.Contains("\"schemaVersion\": 1", text);
        SimulatedUnitDefinition read = SimulatedUnitJson.Read(text);
        Assert.Equal(EditedApertureMm, read.Ct!.Detector.ApertureMm);
        Assert.Equal(text, SimulatedUnitJson.Write(read));
        Assert.NotEqual(UnitHash(Generic), UnitHash(edited));
        Assert.Equal(UnitHash(Generic), UnitHash(WithAperture(null)));
    }

    [Fact]
    public void A_set_aperture_feeds_the_blur_and_the_projector_sub_rays()
    {
        FanBeamGeometry g = FanBeamGeometry.FromUnit(WithAperture(EditedApertureMm));
        Assert.Equal(EditedApertureMm, g.DetectorApertureMm);
        Assert.Equal(EditedApertureMm, Blur.ApertureAtIsocentreMm(g), 12);
        Assert.True(Blur.PresamplingMtf(g, 1.0 / EditedApertureMm) < 1e-12, "the box aperture's sinc zero at 1/a");
        var projector = new AnalyticProjector(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("water-200@1"), PhantomPlacement.Default),
            PhantomMaterialLibrary.BuiltIn, g, ProjectorSpectrum.Monoenergetic(60.0, g.Channels));
        IReadOnlyList<double> offsets = projector.Pattern.DetectorOffsetsRad;
        double span = (offsets[^1] - offsets[0]) * offsets.Count / (offsets.Count - 1); // sub-rays at the midpoints of equal parts
        Assert.Equal(EditedApertureMm / g.SourceToIsocentreMm, span, 12);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-0.5)]
    public void A_non_positive_aperture_is_refused_naming_the_field(double apertureMm)
    {
        string text = SimulatedUnitJson.Write(WithAperture(EditedApertureMm)).Replace("\"apertureMm\": 1.2", FormattableString.Invariant($"\"apertureMm\": {apertureMm:R}"));
        var e = Assert.Throws<InvalidDataException>(() => SimulatedUnitJson.Read(text));
        Assert.Contains("apertureMm", e.Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => new FanBeamGeometry(570, 1040, 896, 0.001, true, 1000, 0.7, apertureMm));
    }

    [Theory]
    [InlineData(0.05)]
    [InlineData(0.099)]
    [InlineData(1.5)]
    public void An_aperture_outside_0_1_mm_to_2_5_pitches_is_refused_with_the_range(double apertureMm)
    {
        string text = SimulatedUnitJson.Write(WithAperture(EditedApertureMm)).Replace("\"apertureMm\": 1.2", FormattableString.Invariant($"\"apertureMm\": {apertureMm:R}"));
        var e = Assert.Throws<InvalidDataException>(() => SimulatedUnitJson.Read(text));
        Assert.Contains("apertureMm", e.Message);
        Assert.Contains("between 0.1 mm and 2.5 × the channel pitch at the isocentre (1.443 mm)", e.Message);
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.25)]
    [InlineData(1.44)]
    public void An_aperture_inside_the_range_is_read(double apertureMm)
    {
        string text = SimulatedUnitJson.Write(WithAperture(EditedApertureMm)).Replace("\"apertureMm\": 1.2", FormattableString.Invariant($"\"apertureMm\": {apertureMm:R}"));
        Assert.Equal(apertureMm, SimulatedUnitJson.Read(text).Ct!.Detector.ApertureMm);
    }

    /// <summary>
    /// Kernels review finding 8d: the Monte Carlo's sparse-view geometry (<see cref="CtScatterSimulation"/>, Monte Carlo and Kernel model)
    /// and the kernel generator's wide pencil geometry (<see cref="KernelScatter"/>) are copies of the unit's geometry and keep its
    /// aperture, so the scatter detector's cell width is the unit's 1.2 mm; left out, the copies keep a null aperture (the pitch), so the
    /// generic unit's scatter geometry, and its output, are unchanged.
    /// </summary>
    [Fact]
    public void The_scatter_detectors_take_the_units_aperture_as_their_cell_width()
    {
        const int sparseViews = 36, rows = 4;
        FanBeamGeometry edited = FanBeamGeometry.FromUnit(WithAperture(EditedApertureMm)), generic = FanBeamGeometry.FromUnit(Generic);
        foreach ((FanBeamGeometry copy, int channels, int views) in new[]
        {
            (CtScatterSimulation.SparseGeometry(edited, sparseViews), edited.Channels, sparseViews),
            (KernelScatter.PencilGeometry(edited), 2 * edited.Channels, edited.ViewsPerRotation),
        })
        {
            var det = new ArcScatterDetector(copy, 0, rows, 0.625, 8, 4);
            Assert.Equal(EditedApertureMm, det.Geometry.DetectorApertureMm);
            Assert.Equal(EditedApertureMm, Blur.ApertureAtIsocentreMm(det.Geometry), 12);
            Assert.Equal((channels, views), (copy.Channels, copy.ViewsPerRotation));
            Assert.Equal((edited.SourceToIsocentreMm, edited.SourceToDetectorMm, edited.ChannelPitchRad, edited.QuarterDetectorOffset, edited.FocalSpotFwhmMm),
                (copy.SourceToIsocentreMm, copy.SourceToDetectorMm, copy.ChannelPitchRad, copy.QuarterDetectorOffset, copy.FocalSpotFwhmMm));
        }
        foreach (FanBeamGeometry copy in new[] { CtScatterSimulation.SparseGeometry(generic, sparseViews), KernelScatter.PencilGeometry(generic) })
        {
            var det = new ArcScatterDetector(copy, 0, rows, 0.625, 8, 4);
            Assert.Null(det.Geometry.DetectorApertureMm);
            Assert.Equal(generic.ChannelPitchRad, det.Geometry.DetectorApertureRad); // the pitch, bit for bit
            Assert.InRange(Blur.ApertureAtIsocentreMm(det.Geometry), 0.57, 0.58);
        }
    }
}
