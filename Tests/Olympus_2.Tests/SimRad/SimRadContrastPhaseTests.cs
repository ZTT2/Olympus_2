using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// The contrast phase of each Sim Med CT order on Sim Rad's body CT (D219): the study-to-phase table, non-contrast abdomen orders on the
/// real body, and how painted injuries look at each phase (blood never enhances; a contrast blush follows the phase). The synthetic
/// abdomen of <see cref="SimRadCtInjuryTests"/> stands in for RATIC 12358.
/// </summary>
public sealed class SimRadContrastPhaseTests
{
    private static SimImagingRequest Order(string study, params SimImagingInjury[] injuries) =>
        SimRadImagingTests.Request(study, orderId: 7) with { Injuries = injuries };

    private static SimRadJob Job(SimImagingRequest order) => new(order, AnatomicalPhantom.AdultMale, Path.Combine(Path.GetTempPath(), "x"));

    private static double K => VoxelIodine.HuPerMgPerMl(120, SimRadCt.VoxelBodyAnchorWaterMm);

    [Theory]
    [InlineData("ct-head", ContrastPhase.NonContrast)]
    [InlineData("ct-abdomen-nc", ContrastPhase.NonContrast)]
    [InlineData("ct-abdomen", ContrastPhase.PortalVenous)]
    [InlineData("ct-trauma", ContrastPhase.PortalVenous)]
    [InlineData("ctpa", ContrastPhase.Arterial)]
    [InlineData("cta-head-neck", ContrastPhase.Arterial)]
    public void Each_ct_study_has_its_phase(string study, ContrastPhase phase)
    {
        Assert.Equal(phase, SimRadContrastPhases.For(ImagingStudies.Find(study)!));
        Assert.Equal(phase, SimRadCt.PhaseFor(SimRadImagingTests.Request(study)));
    }

    [Fact]
    public void The_table_covers_every_ct_study_once_and_agrees_with_its_contrast()
    {
        IReadOnlyList<ImagingStudy> ct = [.. ImagingStudies.All.Where(s => s.Modality == "CT")];

        Assert.Equal(ct.Select(s => s.Key).Order(), SimRadContrastPhases.Table.Select(r => r.StudyKey).Order());
        Assert.All(ct, s => Assert.Equal(s.WithContrast, SimRadContrastPhases.For(s) != ContrastPhase.NonContrast));
        Assert.All(SimRadContrastPhases.Table, r => Assert.False(string.IsNullOrWhiteSpace(r.Why)));
        // a study without a row images sensibly: portal venous with contrast, non-contrast without
        Assert.Equal(ContrastPhase.PortalVenous, SimRadContrastPhases.For(new ImagingStudy("ct-new", "New", "CT", "Abdomen", SimImagingRegion.AbdomenAndPelvis, true)));
        Assert.Equal(ContrastPhase.NonContrast, SimRadContrastPhases.For(new ImagingStudy("ct-new", "New", "CT", "Abdomen", SimImagingRegion.AbdomenAndPelvis)));
    }

    [Fact]
    public void A_non_contrast_abdomen_images_the_real_body_with_its_contrast_taken_out()
    {
        (CtVoxelVolume body, BodyLabels labels) = SimRadCtInjuryTests.Synthetic.Value;
        SimRadJob job = Job(Order("ct-abdomen-nc"));

        SimRadCtSeries series = Assert.Single(SimRadCt.Series(job, null, body, labels));

        CtVoxelVolume nc = series.Request.VoxelBase!;
        Assert.Equal(body.KeyAtVersion, nc.KeyAtVersion);
        Assert.All(series.Request.VoxelIodine!.Steps, s => Assert.Equal(0, s));    // no iodine anywhere
        Assert.Contains("non-contrast", series.Request.Phantom.Name, StringComparison.Ordinal);
        Assert.Equal(SimRadCt.VoxelBodyMas, series.Request.MAs);
        // the synthetic liver (100 HU, all of it iodine above 60.8) and aorta (200 HU) read their unenhanced values
        Assert.Equal(60.8, MedianOf(nc, labels, "liver"), 1.0);
        Assert.Equal(41.6, MedianOf(nc, labels, "aorta"), 1.0);
        string findings = SimRadCt.Findings(job.Request, null, body, labels);
        Assert.StartsWith("Simulated non-contrast CT of a real adult abdomen and pelvis", findings, StringComparison.Ordinal);
        Assert.Contains("contrast was taken out", findings, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_the_labels_a_non_contrast_abdomen_waits_on_the_mesh()
    {
        (CtVoxelVolume body, _) = SimRadCtInjuryTests.Synthetic.Value;
        SimImagingRequest order = Order("ct-abdomen-nc", SimRadCtInjuryTests.Liver(3, 400, true));

        SimRadCtSeries series = Assert.Single(SimRadCt.Series(Job(order), null, body, null));

        Assert.Null(series.Request.VoxelBase);
        string findings = SimRadCt.Findings(order, null, body, null);
        Assert.StartsWith(SimRadCt.BaselineNote + SimRadCt.BodyWaitsForLabelsNote, findings, StringComparison.Ordinal);
        Assert.Contains("organ labels are still being downloaded", findings, StringComparison.Ordinal);
    }

    [Fact]
    public void With_its_labels_the_body_scans_with_monte_carlo_scatter_and_its_correction()
    {
        (CtVoxelVolume body, BodyLabels labels) = SimRadCtInjuryTests.Synthetic.Value;

        // D221: the labelled body carries the scatter recipe, its labels and its phase's iodine (the scatter's tissue map reads both)
        foreach (string study in new[] { "ct-abdomen", "ct-abdomen-nc", "ct-trauma" })
        {
            SimRadCtSeries series = SimRadCt.Series(Job(Order(study)), null, body, labels)[^1];
            Assert.Same(SimRadCt.VoxelBodyScatterRecipe, series.Request.Recipe);
            Assert.Same(labels, series.Request.VoxelLabels);
            Assert.NotNull(series.Request.VoxelIodine);
        }
        SimulationRecipe r = SimRadCt.VoxelBodyScatterRecipe;
        Assert.Equal(Olympus.Simulation.Compute.ScatterModel.MonteCarlo, r.Scatter);
        Assert.True(r.ScatterCorrection.Enabled);
        Assert.True(r.ScatterOptions.RatioSmoothing);
        Assert.Equal(SimRadCt.VoxelBodyRecipe with { Name = r.Name, Scatter = r.Scatter, ScatterOptions = r.ScatterOptions, ScatterCorrection = r.ScatterCorrection }, r);

        // without the labels (a portal-venous order before they download) the body keeps the scatter-free recipe
        SimRadCtSeries unlabelled = Assert.Single(SimRadCt.Series(Job(Order("ct-abdomen")), null, body, null));
        Assert.Same(SimRadCt.VoxelBodyRecipe, unlabelled.Request.Recipe);
        Assert.Null(unlabelled.Request.VoxelLabels);
    }

    [Fact]
    public void Painted_blood_reads_the_same_at_every_phase_and_carries_no_iodine()
    {
        (CtVoxelVolume body, BodyLabels labels) = SimRadCtInjuryTests.Synthetic.Value;
        PaintedBody painted = SimRadCt.PaintedBodyFor(body, labels, Order("ct-abdomen", SimRadCtInjuryTests.Liver(3, 400, false)));
        ContrastPhantom nc = ContrastPhases.At(painted, labels, ContrastPhase.NonContrast, SimRadCt.VoxelBodyAnchorWaterMm);
        ContrastPhantom pv = ContrastPhases.At(painted, labels, ContrastPhase.PortalVenous, SimRadCt.VoxelBodyAnchorWaterMm);

        // free blood: painted outside the organs, at the blood's CT number
        long blood = 0;
        for (long n = 0; n < body.Hu.Length; n++)
        {
            if (painted.Volume.Hu[n] == body.Hu[n] || painted.Volume.Hu[n] is < 20 or > 45) continue;
            int k = (int)(n / ((long)body.Nx * body.Ny)), j = (int)(n % ((long)body.Nx * body.Ny) / body.Nx), i = (int)(n % body.Nx);
            if (labels.AtBodyVoxel(body, i, j, k) != 0) continue;
            blood++;
            Assert.Equal(painted.Volume.Hu[n], nc.Volume.Hu[n]);
            Assert.Equal(painted.Volume.Hu[n], pv.Volume.Hu[n]);
            Assert.Equal(0, pv.Iodine.Steps[n]);
        }
        Assert.True(blood > 100, $"{blood} free blood voxels");
    }

    [Fact]
    public void A_contrast_blush_follows_the_phase_absent_without_contrast_pooled_when_delayed()
    {
        (CtVoxelVolume body, BodyLabels labels) = SimRadCtInjuryTests.Synthetic.Value;
        PaintedBody painted = SimRadCt.PaintedBodyFor(body, labels, Order("ct-abdomen", SimRadCtInjuryTests.Liver(4, 400, true)));
        Assert.NotEmpty(painted.Blush);
        BlushVoxel[] core = [.. painted.Blush.Where(b => b.Core == 1f)];
        Assert.NotEmpty(core);
        double reading = ContrastPhases.Rows.Single(r => r.Name == "liver").IodineReading;
        var at = Enum.GetValues<ContrastPhase>().ToDictionary(p => p,
            p => ContrastPhases.At(painted, labels, p, SimRadCt.VoxelBodyAnchorWaterMm));

        foreach (BlushVoxel b in core)
        {
            // non-contrast: the bleeding point is blood, no iodine
            Assert.Equal(BodyLesions.HaematomaHu, at[ContrastPhase.NonContrast].Volume.Hu[b.Index], 1.0);
            Assert.Equal(0, at[ContrastPhase.NonContrast].Iodine.Steps[b.Index]);
            foreach (ContrastPhase p in new[] { ContrastPhase.Arterial, ContrastPhase.PortalVenous, ContrastPhase.Delayed })
            {
                // blood + the blush's own iodine, read by the simulator as the painted blush (not scaled as the liver is)
                double c = at[p].Iodine.Steps[b.Index] * IodineMap.StepMgPerMl;
                Assert.Equal(b.BlushHu - BodyLesions.HaematomaHu, c * K * reading, 1.0);
                Assert.Equal(BodyLesions.HaematomaHu, at[p].Volume.Hu[b.Index] - K * c, 1.0);
            }
        }
        // delayed: the contrast has pooled into the blood round the blush (more voxels read bright, more iodine in all)
        int Bright(ContrastPhase p) => painted.Blush.Count(b => at[p].Iodine.Steps[b.Index] * IodineMap.StepMgPerMl * K * reading > 60);
        double Total(ContrastPhase p) => painted.Blush.Sum(b => (double)at[p].Iodine.Steps[b.Index]);
        Assert.True(Bright(ContrastPhase.Delayed) > Bright(ContrastPhase.PortalVenous) + 10,
            $"bright voxels: delayed {Bright(ContrastPhase.Delayed)}, portal venous {Bright(ContrastPhase.PortalVenous)}");
        Assert.True(Total(ContrastPhase.Delayed) > 1.2 * Total(ContrastPhase.PortalVenous));
        Assert.Equal(Total(ContrastPhase.Arterial), Total(ContrastPhase.PortalVenous), 0.3 * Total(ContrastPhase.PortalVenous));
        // the findings say what each phase shows
        SimImagingRequest order = Order("ct-abdomen", SimRadCtInjuryTests.Liver(4, 400, true));
        Assert.Contains("shows no blush without contrast", SimRadCt.VoxelBodyInjuryNote(order, SimRadVoxelPhantoms.Body, ContrastPhase.NonContrast), StringComparison.Ordinal);
        Assert.Contains("pooled into the haematoma", SimRadCt.VoxelBodyInjuryNote(order, SimRadVoxelPhantoms.Body, ContrastPhase.Delayed), StringComparison.Ordinal);
        Assert.Contains("(arterial phase)", SimRadCt.VoxelBodyInjuryNote(order, SimRadVoxelPhantoms.Body, ContrastPhase.Arterial), StringComparison.Ordinal);
        Assert.Equal(SimRadCt.VoxelBodyInjuryNote(order, SimRadVoxelPhantoms.Body), SimRadCt.VoxelBodyInjuryNote(order, SimRadVoxelPhantoms.Body, ContrastPhase.PortalVenous));
    }

    [Fact]
    public void A_non_contrast_abdomen_with_a_liver_injury_paints_it_and_says_so()
    {
        (CtVoxelVolume body, BodyLabels labels) = SimRadCtInjuryTests.Synthetic.Value;
        SimImagingRequest order = Order("ct-abdomen-nc", SimRadCtInjuryTests.Liver(3, 400, true));

        SimRadCtSeries series = Assert.Single(SimRadCt.Series(Job(order), null, body, labels));
        ContrastPhantom expected = SimRadCt.PhasedBody(body, labels, order);

        Assert.Equal(ContrastPhase.NonContrast, expected.Phase);
        Assert.Equal(expected.Volume.ContentHash, series.Request.VoxelBase!.ContentHash);
        Assert.NotEqual(ContrastPhases.At(body, labels, ContrastPhase.NonContrast, SimRadCt.VoxelBodyAnchorWaterMm).Volume.ContentHash,
            series.Request.VoxelBase!.ContentHash);                                 // the injury is in it
        string findings = SimRadCt.Findings(order, null, body, labels);
        Assert.StartsWith("Simulated non-contrast CT of a real adult abdomen and pelvis", findings, StringComparison.Ordinal);
        Assert.Contains("AAST grade III", findings, StringComparison.Ordinal);
        Assert.Contains("shows no blush without contrast", findings, StringComparison.Ordinal);
    }

    /// <summary>The median CT number of the body voxels labelled <paramref name="name"/>.</summary>
    private static double MedianOf(CtVoxelVolume v, BodyLabels labels, string name)
    {
        int id = labels.IdOf(name);
        var values = new List<short>();
        for (int k = 0; k < v.Nz; k++)
            for (int j = 0; j < v.Ny; j++)
                for (int i = 0; i < v.Nx; i++)
                    if (labels.AtBodyVoxel(v, i, j, k) == id) values.Add(v.Hu[((long)k * v.Ny + j) * v.Nx + i]);
        values.Sort();
        return values[values.Count / 2];
    }
}
