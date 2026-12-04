using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>Which Sim Med CT orders image the real body (D208) and how their series are made.</summary>
public sealed class SimRadCtBodyTests
{
    private static CtVoxelVolume TinyBody() =>
        new("ratic-test-body", 1, 4, 4, 3, 1, 1, 1, new Vec3(-1.5, -1.5, -1), 120, new short[4 * 4 * 3]);

    private static SimRadJob Job(string study) => new(SimRadImagingTests.Request(study), AnatomicalPhantom.AdultMale, Path.Combine(Path.GetTempPath(), "x"));

    [Theory]
    [InlineData("ct-abdomen", true)]
    [InlineData("ct-trauma", true)]
    [InlineData("ct-abdomen-nc", true)]   // D219: non-contrast too, its contrast taken out
    [InlineData("ctpa", false)]           // chest: the real body stops below the lung apices
    [InlineData("cta-head-neck", false)]  // not covered
    [InlineData("ct-head", false)]
    public void Abdomen_and_trauma_orders_use_the_real_body(string study, bool real)
    {
        Assert.Equal(real, SimRadCt.UsesVoxelBody(SimRadImagingTests.Request(study)));
    }

    [Fact]
    public void A_contrast_abdomen_is_one_series_on_the_real_body_with_the_body_technique()
    {
        CtVoxelVolume body = TinyBody();

        SimRadCtSeries series = Assert.Single(SimRadCt.Series(Job("ct-abdomen"), null, body));

        Assert.Same(body, series.Request.VoxelBase);
        Assert.Equal(SimRadCt.VoxelBodyMas, series.Request.MAs);
        Assert.Equal(SimRadCt.VoxelBodyAnchorWaterMm, series.Request.VoxelAnchorHardeningWaterMm);
        Assert.Equal(SimRadCt.VoxelBodyFovMm, series.Request.FieldOfViewMm);
        Assert.Equal(FbpKernel.Standard, series.Request.Kernel);
        Assert.Equal(SimRadCt.VoxelBodyViews, series.Request.Recipe.Views);
        Assert.True(series.Request.Recipe.SliceProfileInBasis);
        Assert.Equal("CT abdomen and pelvis with contrast", series.Description);
    }

    [Fact]
    public void A_trauma_ct_on_the_real_body_adds_the_mesh_head_neck_and_chest_as_a_first_series()
    {
        IReadOnlyList<SimRadCtSeries> series = SimRadCt.Series(Job("ct-trauma"), null, TinyBody());

        Assert.Equal(2, series.Count);
        Assert.Null(series[0].Request.VoxelBase);
        Assert.Null(series[0].Request.VoxelAnchorHardeningWaterMm);
        Assert.NotNull(series[1].Request.VoxelBase);
        Assert.NotEqual(series[0].Folder, series[1].Folder);
        Assert.True(series[0].Request.SliceZMm.Count > 60, "vertex to below the lung bases");
    }

    [Fact]
    public void Without_the_real_body_every_order_keeps_its_mesh_acquisition()
    {
        foreach (string study in new[] { "ct-abdomen", "ct-trauma", "ctpa" })
        {
            SimRadCtSeries series = Assert.Single(SimRadCt.Series(Job(study), null, null));
            CtAcquisitionRequestAssert(series, SimRadCt.Acquisition(Job(study)));
        }
        SimRadCtSeries chest = Assert.Single(SimRadCt.Series(Job("ctpa"), null, TinyBody()));
        Assert.Null(chest.Request.VoxelBase);
    }

    private static void CtAcquisitionRequestAssert(SimRadCtSeries series, Olympus.Simulation.Pipeline.CtAcquisitionRequest expected)
    {
        Assert.Null(series.Request.VoxelBase);
        Assert.Null(series.Request.VoxelAnchorHardeningWaterMm);
        Assert.Equal(expected.MAs, series.Request.MAs);
        Assert.Equal(expected.FieldOfViewMm, series.Request.FieldOfViewMm);
        Assert.Equal(expected.SliceZMm, series.Request.SliceZMm);
        Assert.Equal(expected.Recipe, series.Request.Recipe);
    }
}
