using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Physics.Mr;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Lesions painted into an MR head model (D23): the left MCA infarct moves grey and white matter inside its ellipsoid into the infarct
/// maps and nothing else; the hyperacute overrides lower the ADC by Srivastava 2008's ratio and leave T2 alone.
/// </summary>
public class MrLesionsTests
{
    private const int N = 64;
    private const double Spacing = 2.0;
    private static readonly string[] Keys = ["csf", "brain-grey", "brain-white"];

    /// <summary>Every voxel: csf 10, grey 100, white 145.</summary>
    private static MrHeadModel Uniform()
    {
        byte[][] maps = [new byte[N * N * N], new byte[N * N * N], new byte[N * N * N]];
        Array.Fill(maps[0], (byte)10);
        Array.Fill(maps[1], (byte)100);
        Array.Fill(maps[2], (byte)145);
        double o = -(N - 1) * Spacing / 2;
        return new MrHeadModel(N, N, N, Spacing, (o, o, o), Keys, maps);
    }

    private static int Key(MrHeadModel m, string key) => m.TissueKeys.ToList().IndexOf(key);

    private static byte At(MrHeadModel m, string key, double x, double y, double z)
    {
        int i(double v, double o) => (int)Math.Round((v - o) / m.SpacingMm);
        return m.Fractions(Key(m, key))[(int)m.Index(i(x, m.OriginMm.X), i(y, m.OriginMm.Y), i(z, m.OriginMm.Z))];
    }

    [Fact]
    public void The_infarct_takes_grey_and_white_matter_inside_its_ellipsoid_only()
    {
        MrHeadModel head = Uniform();
        var brain = (X: 0.0, Y: 0.0, Z: 0.0);

        var (lesioned, centre) = MrLesions.WithLeftMcaInfarct(head, brain);

        Assert.Equal((42.0, -5.0, 12.0), centre); // on the patient's left (+x in LPS)
        Assert.Equal(0, At(lesioned, "brain-grey", centre.X, centre.Y, centre.Z));
        Assert.Equal(100, At(lesioned, MrLesions.GreyInfarct, centre.X, centre.Y, centre.Z));
        Assert.Equal(145, At(lesioned, MrLesions.WhiteInfarct, centre.X, centre.Y, centre.Z));
        Assert.Equal(10, At(lesioned, "csf", centre.X, centre.Y, centre.Z));
        Assert.Equal(100, At(lesioned, "brain-grey", -centre.X, centre.Y, centre.Z)); // the right side is untouched
        Assert.Equal(0, At(lesioned, MrLesions.GreyInfarct, -centre.X, centre.Y, centre.Z));
        Assert.Equal(100, At(lesioned, "brain-grey", centre.X + 20, centre.Y, centre.Z)); // just outside the 18 mm semi-axis
    }

    [Fact]
    public void The_original_model_is_not_changed_and_untouched_maps_are_shared()
    {
        MrHeadModel head = Uniform();

        var (lesioned, centre) = MrLesions.WithLeftMcaInfarct(head, (0, 0, 0));

        Assert.Equal(Keys, head.TissueKeys);
        Assert.Equal(100, At(head, "brain-grey", centre.X, centre.Y, centre.Z));
        Assert.True(head.Fractions(Key(head, "csf")) == lesioned.Fractions(Key(lesioned, "csf"))); // same memory
        long grey = 0, greyAfter = 0;
        foreach (byte b in head.Fractions(Key(head, "brain-grey"))) grey += b;
        foreach (byte b in lesioned.Fractions(Key(lesioned, "brain-grey"))) greyAfter += b;
        foreach (byte b in lesioned.Fractions(Key(lesioned, MrLesions.GreyInfarct))) greyAfter += b;
        Assert.Equal(grey, greyAfter); // grey matter is moved, not lost
    }

    [Fact]
    public void A_model_that_already_has_infarct_maps_keeps_one_of_each()
    {
        MrHeadModel head = Uniform();
        var (once, _) = MrLesions.WithLeftMcaInfarct(head, (0, 0, 0));
        var (twice, centre) = MrLesions.WithLeftMcaInfarct(once, (0, 0, 0));

        Assert.Equal(once.TissueKeys, twice.TissueKeys);
        Assert.Equal(100, At(twice, MrLesions.GreyInfarct, centre.X, centre.Y, centre.Z));
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(3.0)]
    public void The_hyperacute_infarct_lowers_the_adc_by_the_cited_ratio_and_keeps_t2(double field)
    {
        IReadOnlyDictionary<string, TissueOverride> o = MrLesions.HyperacuteInfarct(field);

        foreach (var (key, library) in new[] { (MrLesions.GreyInfarct, "brain-grey"), (MrLesions.WhiteInfarct, "brain-white") })
        {
            double normal = MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get(library), field).AdcMm2PerS;
            Assert.Equal(library, o[key].TissueKey);
            Assert.Equal(0.59 * normal, o[key].AdcMm2PerS!.Value, 12);
            Assert.Null(o[key].T2Ms);
            Assert.Null(o[key].T1Ms);
        }
    }
}
