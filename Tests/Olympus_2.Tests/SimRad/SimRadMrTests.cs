using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>Sim Rad MR (D183): a head order is the 1.5 T stroke protocol on the brain model, written as one DICOM folder per series.</summary>
public sealed class SimRadMrTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-simrad-mr-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private SimRadJob Job(string key = "mri-stroke", int orderId = 5) =>
        new(SimRadImagingTests.Request(key, orderId: orderId), AnatomicalPhantom.AdultMale, Path.Combine(_root, "job" + orderId));

    /// <summary>A small ball head: brain inside CSF, skull and scalp fat (4 mm voxels, so the full protocol stays quick).</summary>
    private static MrHeadModel BallHead()
    {
        string[] keys = ["adipose", "bone-cortical", "csf", "brain-grey", "brain-white"];
        const int n = 48;
        const double spacing = 4.0;
        var maps = keys.Select(_ => new byte[n * n * n]).ToArray();
        for (int z = 0; z < n; z++)
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    double r = spacing * Math.Sqrt(Math.Pow(x - n / 2.0, 2) + Math.Pow(y - n / 2.0, 2) + Math.Pow(z - n / 2.0, 2));
                    int key = r switch { < 50 => 4, < 70 => 3, < 76 => 2, < 84 => 1, < 90 => 0, _ => -1 };
                    if (key >= 0) maps[key][(z * n + y) * n + x] = 255;
                }
        double o = -(n - 1) * spacing / 2;
        return new MrHeadModel(n, n, n, spacing, (o, o, o), keys, maps);
    }

    [Fact]
    public async Task A_body_study_never_asks_for_the_brain_and_waits_for_the_body()
    {
        int brain = 0, body = 0;
        int hisBody = 0;
        var mr = new SimRadMr(_ => { brain++; return BallHead(); }, () => { body++; return null; }, () => null, () => { hisBody++; return null; }, () => null);
        SimImagingRequest abdomen = SimRadImagingTests.Request("mri-abdomen");
        var man = Job() with { Request = abdomen with { Patient = SimPatient.Default with { Sex = PatientSex.Male } } };
        var woman = Job() with { Request = abdomen with { Patient = SimPatient.Default with { Sex = PatientSex.Female } } };

        Assert.Null(await mr.MakeAsync(man, TestContext.Current.CancellationToken));   // his (D261) is still downloading
        Assert.Equal(1, hisBody);
        var chest = Job() with { Request = woman.Request with { Study = new ImagingStudy("mri-whole", "MRI whole body", "MR", "Whole body", SimImagingRegion.WholeBody) } };
        Assert.Null(await mr.MakeAsync(chest, TestContext.Current.CancellationToken)); // no whole-body protocol
        Assert.Equal(0, body);
        Assert.Null(await mr.MakeAsync(woman, TestContext.Current.CancellationToken)); // hers is still downloading
        Assert.Equal(1, body);
        Assert.Equal(0, brain);
        Assert.False(Directory.Exists(woman.OutputFolder));
    }

    [Fact]
    public async Task No_images_until_the_brain_is_here()
    {
        SimRadJob job = Job();

        Assert.Null(await new SimRadMr(_ => null).MakeAsync(job, TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(job.OutputFolder));
    }

    private static SimImagingRequest Order(int orderId, params ComplicationKind[] complications) =>
        SimRadImagingTests.Request("mri-stroke", orderId: orderId) with { Complications = complications };

    [Fact]
    public void The_study_is_the_stroke_protocol_seeded_by_the_order()
    {
        MrHeadModel head = BallHead();
        MrStudyRequest request = SimRadMr.Request(head, Order(12));

        Assert.Same(head, request.Model);
        Assert.Equal(MrProtocols.Stroke1p5T.Series, request.Series);
        Assert.Equal(12, request.Seed);
        Assert.True(request.Noise);
        Assert.Empty(request.Overrides);
        Assert.NotEqual(request.Seed, SimRadMr.Request(head, Order(13)).Seed);
    }

    [Fact]
    public void A_patient_with_an_ischaemic_stroke_gets_the_hyperacute_left_mca_infarct()
    {
        MrHeadModel head = BallHead();
        MrStudyRequest request = SimRadMr.Request(head, Order(12, ComplicationKind.Hypothermia, ComplicationKind.IschaemicStroke));

        Assert.NotSame(head, request.Model);
        Assert.Contains(MrLesions.GreyInfarct, request.Model.TissueKeys);
        Assert.Contains(MrLesions.WhiteInfarct, request.Model.TissueKeys);
        Assert.Equal(MrStudyPipeline.BrainCentroid(head), request.CentreMm); // slices where they would be without the infarct
        Assert.Equal(MrLesions.HyperacuteInfarct(1.5).Keys.Order(), request.Overrides.Keys.Order());
        Assert.DoesNotContain(MrLesions.GreyInfarct, head.TissueKeys); // the brain model itself is not changed
    }

    [Theory]
    [InlineData(null, true)]                // no side known: Sim Med's stroke is the left MCA
    [InlineData(SimBodySide.Right, true)]   // right weakness: left hemisphere
    [InlineData(SimBodySide.Left, false)]   // left weakness: right hemisphere
    public void The_infarct_is_opposite_the_weak_side(SimBodySide? weak, bool left)
    {
        SimImagingRequest order = Order(4, ComplicationKind.IschaemicStroke) with { Neuro = new SimImagingNeuro(13, null, weak, null) };
        MrHeadModel head = BallHead();

        MrStudyRequest request = SimRadMr.Request(head, order);

        Assert.Equal(left, SimRadMr.InfarctOnLeft(order));
        int greyInfarct = request.Model.TissueKeys.ToList().IndexOf(MrLesions.GreyInfarct);
        double sumX = 0, total = 0;
        ReadOnlySpan<byte> f = request.Model.Fractions(greyInfarct);
        for (int z = 0; z < head.Nz; z++)
            for (int y = 0; y < head.Ny; y++)
                for (int x = 0; x < head.Nx; x++)
                {
                    byte v = f[(int)head.Index(x, y, z)];
                    sumX += v * (head.OriginMm.X + x * head.SpacingMm);
                    total += v;
                }
        Assert.True(total > 0);
        Assert.Equal(left, sumX / total > 0); // LPS: +x is the patient's left
        Assert.Contains(left ? "left MCA" : "right MCA", SimRadMr.Findings(order), StringComparison.Ordinal);
    }

    [Fact]
    public void The_findings_say_what_of_the_patient_is_shown()
    {
        string normal = SimRadMr.Findings(Order(1));
        string stroke = SimRadMr.Findings(Order(1, ComplicationKind.IschaemicStroke));
        string bleed = SimRadMr.Findings(Order(1, ComplicationKind.IschaemicStroke, ComplicationKind.IntracranialHaemorrhage));

        Assert.StartsWith(SimRadMr.BaseNote, normal, StringComparison.Ordinal);
        Assert.DoesNotContain("stroke", normal, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(SimRadMr.StrokeNote(patientLeft: true), stroke, StringComparison.Ordinal);
        Assert.Contains("brain bleed", bleed, StringComparison.Ordinal);
        Assert.Contains("not shown yet", bleed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stroke_order_writes_every_series_and_says_whose_brain_it_is()
    {
        SimRadJob job = Job();

        SimImagingResult? result = await new SimRadMr(_ => BallHead()).MakeAsync(job, TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(job.OutputFolder, result.SeriesReference);
        Assert.Contains("BrainWeb", result.Findings, StringComparison.Ordinal);
        Assert.Contains("not shown yet", result.Findings, StringComparison.Ordinal);
        string[] series = Directory.GetDirectories(job.OutputFolder);
        Assert.True(series.Length >= MrProtocols.Stroke1p5T.Series.Count, $"{series.Length} series folders"); // DWI adds its ADC map
        Assert.All(series, s => Assert.NotEmpty(Directory.GetFiles(s, "*.dcm")));
    }

    [Fact]
    public void A_brain_bleed_is_the_ct_heads_bleed_with_the_clot_overrides()
    {
        SimImagingRequest order = Order(6, ComplicationKind.IntracranialHaemorrhage); // no neuro picture: CT's default left 12 mm subdural
        MrHeadModel head = BallHead();

        IntracranialBleed? bleed = SimRadMr.BleedFor(order);
        MrStudyRequest request = SimRadMr.Request(head, order);

        Assert.Equal(SimRadCt.HeadBleedFor(order), bleed);
        Assert.Contains(MrLesions.ClotCore, request.Model.TissueKeys);
        Assert.Contains(MrLesions.ClotRim, request.Model.TissueKeys);
        Assert.Equal(MrLesions.HyperacuteClot(1.5).Keys.Order(), request.Overrides.Keys.Order());
        Assert.Equal(MrStudyPipeline.BrainCentroid(head), request.CentreMm);
        string findings = SimRadMr.Findings(order);
        Assert.Contains("acute left subdural haematoma, up to 12 mm", findings, StringComparison.Ordinal);
        Assert.Contains("stand-in", findings, StringComparison.Ordinal);
        Assert.Contains("pushed aside as on CT (midline shift to the other side)", findings, StringComparison.Ordinal);
        Assert.DoesNotContain("brain bleed, injuries", findings, StringComparison.Ordinal);
        // the brain was pushed before the blood went in: the request's grey matter differs from the bleed painted on the unpushed head
        var (unpushed, _) = MrLesions.WithBleed(head, MrStudyPipeline.BrainCentroid(head), bleed!);
        int grey = request.Model.TissueKeys.ToList().IndexOf("brain-grey");
        Assert.False(request.Model.Fractions(grey).SequenceEqual(unpushed.Fractions(grey)), "the brain was not pushed");
    }

    [Fact]
    public void A_bleed_into_the_brain_after_lytics_is_cts_lobar_clot_on_mr()
    {
        SimImagingRequest order = Order(8, ComplicationKind.IschaemicStroke, ComplicationKind.IntracranialHaemorrhage) with
        {
            LyticGiven = true,
            Neuro = new SimImagingNeuro(9, null, SimBodySide.Left, 3600) { BleedType = SimBrainBleedType.Intraparenchymal, BleedSide = SimBodySide.Right },
        };

        IntracranialBleed? bleed = SimRadMr.BleedFor(order);
        MrStudyRequest request = SimRadMr.Request(BallHead(), order);

        Assert.NotNull(bleed);
        Assert.Equal(SimRadCt.HeadBleedFor(order), bleed);
        Assert.Equal(BleedKind.Intraparenchymal, bleed.Kind);
        Assert.Contains(MrLesions.ClotCore, request.Model.TissueKeys);
        Assert.Contains(MrLesions.GreyOedema, request.Model.TissueKeys); // the oedema round the clot (D205)
        Assert.Equal(MrLesions.PerihaematomalOedema(1.5, bleed.AgeHours)[MrLesions.GreyOedema], request.Overrides[MrLesions.GreyOedema]);
        int oedema = request.Model.TissueKeys.ToList().IndexOf(MrLesions.GreyOedema);
        Assert.Contains(request.Model.Fractions(oedema).ToArray(), b => b > 0);
        string findings = SimRadMr.Findings(order);
        Assert.Contains("acute right intracerebral (intraparenchymal) haematoma, about "
            + bleed.VolumeMl.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " mL", findings, StringComparison.Ordinal);
        Assert.DoesNotContain("brain bleed, injuries", findings, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SimBrainBleedType.Subarachnoid, "subarachnoid haemorrhage in the basal cisterns")] // no head injury: the aneurysmal pattern
    [InlineData(SimBrainBleedType.Intraventricular, "intraventricular haemorrhage layering in the occipital horns")]
    public void Blood_in_the_csf_is_cts_with_the_bloody_csf_override(SimBrainBleedType type, string shown)
    {
        SimImagingRequest order = Order(10, ComplicationKind.IntracranialHaemorrhage) with
        {
            Neuro = new SimImagingNeuro(9, null, null, 3600) { BleedType = type },
        };

        IntracranialBleed? bleed = SimRadMr.BleedFor(order);
        MrStudyRequest request = SimRadMr.Request(BallHead(), order);

        Assert.NotNull(bleed);
        Assert.Equal(SimRadCt.HeadBleedFor(order), bleed);
        Assert.Equal(MrLesions.BloodyCsfOverride(1.5, bleed)[MrLesions.BloodyCsf], request.Overrides[MrLesions.BloodyCsf]);
        string findings = SimRadMr.Findings(order);
        Assert.Contains(shown, findings, StringComparison.Ordinal);
        Assert.Contains("bright on FLAIR, where CSF is dark. No mass effect.", findings, StringComparison.Ordinal);
        Assert.DoesNotContain("brain bleed, injuries", findings, StringComparison.Ordinal);
    }

    [Fact]
    public void Contusions_are_cts_with_clot_and_oedema_values_and_every_ct_kind_is_drawn()
    {
        SimImagingRequest order = Order(11, ComplicationKind.IntracranialHaemorrhage) with
        {
            Neuro = new SimImagingNeuro(9, null, null, 3600) { BleedType = SimBrainBleedType.Contusion, BleedSide = SimBodySide.Right },
        };

        IntracranialBleed? bleed = SimRadMr.BleedFor(order);
        MrStudyRequest request = SimRadMr.Request(BallHead(), order);

        Assert.NotNull(bleed);
        Assert.Equal(BleedKind.Contusion, bleed.Kind);
        Assert.Equal(MrLesions.HyperacuteClot(1.5)[MrLesions.ClotCore], request.Overrides[MrLesions.ClotCore]);
        Assert.Equal(MrLesions.PerihaematomalOedema(1.5, bleed.AgeHours)[MrLesions.GreyOedema], request.Overrides[MrLesions.GreyOedema]);
        string findings = SimRadMr.Findings(order);
        Assert.Contains("right frontal contusions, about", findings, StringComparison.Ordinal);
        Assert.DoesNotContain("dark rim", findings, StringComparison.Ordinal);
        Assert.DoesNotContain("brain bleed, injuries", findings, StringComparison.Ordinal);
        Assert.All(Enum.GetValues<BleedKind>(), k => Assert.True(MrLesions.Draws(k), $"{k} not drawn on MR"));
    }

    [Fact]
    public void A_stroke_and_a_bleed_together_keep_both_lesions()
    {
        SimImagingRequest order = Order(7, ComplicationKind.IschaemicStroke, ComplicationKind.IntracranialHaemorrhage);

        MrStudyRequest request = SimRadMr.Request(BallHead(), order);

        foreach (string key in new[] { MrLesions.GreyInfarct, MrLesions.ClotCore })
            Assert.Contains(key, request.Model.TissueKeys);
        Assert.Equal(4, request.Overrides.Count);
    }
}