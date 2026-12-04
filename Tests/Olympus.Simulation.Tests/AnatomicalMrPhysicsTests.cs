using System.Text;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The stroke protocol on a BrainWeb head (Aubert-Broche et al., 20 normal anatomical models, 0.5 mm fuzzy tissue maps) with a
/// demo hyperacute left-MCA infarct. Explicit: it reads the models from the data folder (OLYMPUS_BRAINWEB_DIR, default
/// D:\Olympus\Olympus2_DataResources\RealAnatomy\brain) and takes about a minute. Writes every series as float32 slices to
/// OLYMPUS_MR_OUT (default %TEMP%\olympus-mr) for review.
/// </summary>
public class AnatomicalMrPhysicsTests(ITestOutputHelper output)
{
    [Fact(Explicit = true)]
    public void Stroke_protocol_on_brainweb_with_a_hyperacute_infarct()
    {
        string folder = Environment.GetEnvironmentVariable("OLYMPUS_BRAINWEB_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\brain";
        string outDir = Environment.GetEnvironmentVariable("OLYMPUS_MR_OUT") ?? Path.Combine(Path.GetTempPath(), "olympus-mr");
        Directory.CreateDirectory(outDir);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        MrHeadModel normal = BrainWebModel.Load(folder, "04", cancellationToken: TestContext.Current.CancellationToken);
        output.WriteLine($"loaded {clock.Elapsed.TotalSeconds:F1} s");

        // The library's left MCA infarct, hyperacute (MrLesions: rADC 0.59, Srivastava 2008; T2 and FLAIR normal, Petkova 2010), slices centred
        // on the brain as without it.
        var centre = MrStudyPipeline.BrainCentroid(normal);
        var (model, lesion) = MrLesions.WithLeftMcaInfarct(normal, centre);
        output.WriteLine($"brain centre {centre}, infarct centre {lesion}");
        var overrides = MrLesions.HyperacuteInfarct(MrProtocols.Stroke1p5T.FieldTesla);
        var series = MrProtocols.Stroke1p5T.Series.Append(MrProtocols.Swi3T).ToList();
        var steps = new StringBuilder();
        MrStudyResult study = MrStudyPipeline.Run(new MrStudyRequest(model, series) { Overrides = overrides, CentreMm = centre, StepDone = n => steps.AppendLine(n) },
            TestContext.Current.CancellationToken);
        output.WriteLine(steps.ToString());
        output.WriteLine($"study {study.Seconds:F1} s");

        var manifest = new StringBuilder();
        foreach (MrSeriesResult s in study.Series)
        {
            string name = new string(s.Description.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
            using (var file = File.Create(Path.Combine(outDir, name + ".f32")))
                foreach (MrImage image in s.Images)
                    file.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(image.Pixels.AsSpan()));
            MrImage first = s.Images[0];
            manifest.AppendLine($"{name}\t{s.Images.Count}\t{first.Rows}\t{first.Columns}\t{first.RowSpacingMm}\t{first.ColumnSpacingMm}\t{s.NoiseSigma}\t{string.Join(",", s.Images.Select(i => i.CentreMm.Z.ToString("F1")))}");
        }
        manifest.AppendLine($"infarct\t{lesion.X:F1}\t{lesion.Y:F1}\t{lesion.Z:F1}\tcentre\t{centre.X:F1}\t{centre.Y:F1}\t{centre.Z:F1}");
        File.WriteAllText(Path.Combine(outDir, "manifest.tsv"), manifest.ToString());

        Assert.True(study.Seconds < 180, $"MR study took {study.Seconds:F0} s (target 3 min)");

        // The infarct against the same place without it (same seed, so only the lesion differs), over brain-only pixels within 8 mm of its
        // centre (CSF partial volume would pull the ADC towards CSF's): ADC at the cited ratio (0.59; blur and noise allow 0.50-0.70),
        // bright on DWI b 1000, FLAIR and T2 unchanged within 3 %.
        MrStudyResult reference = MrStudyPipeline.Run(new MrStudyRequest(normal, MrProtocols.Stroke1p5T.Series) { CentreMm = centre },
            TestContext.Current.CancellationToken);
        int csf = normal.TissueKeys.ToList().IndexOf("csf");
        bool Parenchyma(double x, double y, double z) =>
            Enumerable.Range(-2, 5).All(dz => normal.FractionAt(csf, x, y, z + dz) < 0.05);
        double Ratio(Func<MrSeriesResult, bool> pick) =>
            Roi(study.Series.First(pick), lesion, Parenchyma) / Roi(reference.Series.First(pick), lesion, Parenchyma);
        double adc = Ratio(s => s.IsDerived && s.Series.Kind == MrSequenceKind.DiffusionEpi);
        double dwi = Ratio(s => s.BValue == 1000 && !s.IsDerived);
        double flair = Ratio(s => s.Series.Name == "FLAIR"), t2 = Ratio(s => s.Series.Name == "T2 TSE");
        output.WriteLine($"infarct / same place without it: ADC {adc:F2}, DWI b1000 {dwi:F2}, FLAIR {flair:F2}, T2 {t2:F2}");
        Assert.InRange(adc, 0.50, 0.70);
        Assert.True(dwi > 1.3, $"DWI b1000 ratio {dwi:F2}");
        Assert.InRange(flair, 0.97, 1.03);
        Assert.InRange(t2, 0.97, 1.03);
    }

    /// <summary>
    /// The brain bleed on BrainWeb (stand-in values, explicit, about a minute): CT's default 12 mm left subdural under the inner table, and a
    /// 30 mL left lobar intraparenchymal clot. Against the other hemisphere's grey matter, the clot's core (away from its rim) must look like a haematoma of a few hours: ADC near
    /// Silvera 2005's 695 × 10⁻⁶ mm²/s, bright on T2 TSE, FLAIR and DWI b 1000 (Silvera 2005), near isointense on T1 SE; its deoxygenated
    /// rim darker than the core on T2* GRE (Atlas and Thulborn 1998).
    /// </summary>
    [Theory(Explicit = true)]
    [InlineData(BleedKind.AcuteSubdural)]
    [InlineData(BleedKind.Intraparenchymal)]
    public void A_brain_bleed_on_brainweb_looks_like_a_hyperacute_haematoma(BleedKind kind)
    {
        string folder = Environment.GetEnvironmentVariable("OLYMPUS_BRAINWEB_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\brain";
        MrHeadModel normal = BrainWebModel.Load(folder, "04", cancellationToken: TestContext.Current.CancellationToken);
        var centre = MrStudyPipeline.BrainCentroid(normal);
        var (model, ml) = MrLesions.WithBleed(normal, centre, kind == BleedKind.Intraparenchymal
            ? IntracranialBleed.Intraparenchymal(BleedSide.Left, 30.0) // CT's lobar clot after lytics, 30 mL
            : new IntracranialBleed(BleedKind.AcuteSubdural, BleedSide.Left, 12.0, 85.0, 15.0));
        output.WriteLine($"bleed volume {ml:F1} mL");
        MrStudyResult study = MrStudyPipeline.Run(new MrStudyRequest(model, MrProtocols.Stroke1p5T.Series)
        {
            Overrides = MrLesions.HyperacuteClot(1.5), CentreMm = centre,
        }, TestContext.Current.CancellationToken);
        var keys = model.TissueKeys.ToList();
        int core = keys.IndexOf(MrLesions.ClotCore), rim = keys.IndexOf(MrLesions.ClotRim), grey = keys.IndexOf("brain-grey");
        bool Mostly(int t, double x, double y, double z) => Enumerable.Range(-2, 5).All(dz => model.FractionAt(t, x, y, z + dz) > 0.9);
        bool Core(double x, double y, double z) => Mostly(core, x, y, z);
        bool Rim(double x, double y, double z) => Enumerable.Range(-2, 5).All(dz => model.FractionAt(rim, x, y, z + dz) > 0.5);
        bool RightGrey(double x, double y, double z) => x < centre.X - 10 && Mostly(grey, x, y, z);
        double Mean(MrSeriesResult s, Func<double, double, double, bool> keep)
        {
            double sum = 0;
            long n = 0;
            foreach (MrImage image in s.Images)
                for (int r = 0; r < image.Rows; r++)
                    for (int c = 0; c < image.Columns; c++)
                    {
                        double x = image.CentreMm.X + (c - image.Columns / 2) * image.ColumnSpacingMm;
                        double y = image.CentreMm.Y + (r - image.Rows / 2) * image.RowSpacingMm;
                        if (!keep(x, y, image.CentreMm.Z)) continue;
                        sum += image.Pixels[r * image.Columns + c];
                        n++;
                    }
            Assert.True(n > 20, $"{s.Description}: only {n} pixels");
            return sum / n;
        }
        MrSeriesResult Pick(Func<MrSeriesResult, bool> pick) => study.Series.First(pick);
        double ToGrey(Func<MrSeriesResult, bool> pick) => Mean(Pick(pick), Core) / Mean(Pick(pick), RightGrey);
        double adc = Mean(Pick(s => s.IsDerived && s.Series.Kind == MrSequenceKind.DiffusionEpi), Core); // 10⁻⁶ mm²/s
        double t2 = ToGrey(s => s.Series.Name == "T2 TSE"), flair = ToGrey(s => s.Series.Name == "FLAIR");
        double dwi = ToGrey(s => s.BValue == 1000 && !s.IsDerived), t1 = ToGrey(s => s.Series.Name == "T1 SE");
        MrSeriesResult gre = Pick(s => s.Series.Name == "T2* GRE");
        double rimToCore = Mean(gre, Rim) / Mean(gre, Core);
        output.WriteLine($"core: ADC {adc:F0}; to grey matter T2 {t2:F2}, FLAIR {flair:F2}, DWI b1000 {dwi:F2}, T1 {t1:F2}; GRE rim/core {rimToCore:F2}");
        Assert.InRange(adc, 556, 834); // 695 ± 20 % (partial volume, noise)
        Assert.True(t2 > 1.2, $"T2 {t2:F2}");
        Assert.True(flair > 1.1, $"FLAIR {flair:F2}");
        Assert.True(dwi > 1.1, $"DWI {dwi:F2}");
        Assert.InRange(t1, 0.75, 1.25);
        Assert.True(rimToCore < 0.8, $"GRE rim/core {rimToCore:F2}");
    }

    /// <summary>
    /// Mass effect on BrainWeb (D204, explicit): a 12 mm left subdural pushes the lateral ventricles to the right as CT's own push does on
    /// the same head (its stand-in CT); CQ500's subdurals with a shift show about 0.7 × the thickness at the septum (D188).
    /// </summary>
    [Fact(Explicit = true)]
    public void A_subdural_on_brainweb_shifts_the_ventricles_as_on_ct()
    {
        string folder = Environment.GetEnvironmentVariable("OLYMPUS_BRAINWEB_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\brain";
        MrHeadModel head = BrainWebModel.Load(folder, "04", cancellationToken: TestContext.Current.CancellationToken);
        var c = MrStudyPipeline.BrainCentroid(head);
        var bleed = new IntracranialBleed(BleedKind.AcuteSubdural, BleedSide.Left, 12.0, 85.0, 15.0);
        var (shift, ctShift, seconds) = VentricleShift(head, c, bleed);
        output.WriteLine($"12 mm left subdural: ventricles shift MR {shift:F1} mm, CT {ctShift:F1} mm; push {seconds:F1} s");
        Assert.InRange(shift, -0.95 * 12, -0.35 * 12); // towards the patient's right, about 0.7 × thickness
        Assert.InRange(shift - ctShift, -1.0, 1.0);
    }

    /// <summary>
    /// Mass effect on BrainWeb (D204, explicit): a 30 mL right lobar intraparenchymal bleed (CT's post-lytic bleed) pushes the
    /// lateral ventricles to the left as CT's radial push does on the same head (CQ500's lobar 29.5 mL case: septum shift 4.3 mm, D197).
    /// </summary>
    [Fact(Explicit = true)]
    public void A_lobar_bleed_on_brainweb_shifts_the_ventricles_as_on_ct()
    {
        string folder = Environment.GetEnvironmentVariable("OLYMPUS_BRAINWEB_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\brain";
        MrHeadModel head = BrainWebModel.Load(folder, "04", cancellationToken: TestContext.Current.CancellationToken);
        var c = MrStudyPipeline.BrainCentroid(head);
        var bleed = IntracranialBleed.Intraparenchymal(BleedSide.Right, 30.0);
        var (shift, ctShift, seconds) = VentricleShift(head, c, bleed);
        output.WriteLine($"30 mL right lobar IPH: ventricles shift MR {shift:F1} mm, CT {ctShift:F1} mm; push {seconds:F1} s");
        Assert.InRange(shift, 1.0, 8.0); // towards the patient's left
        Assert.InRange(shift - ctShift, -1.0, 1.0);
    }

    /// <summary>
    /// Perihaematomal oedema on BrainWeb (D205, explicit, about a minute): a 30 mL left lobar clot 12 h old with CT's oedema rim. In the
    /// rim (mostly oedema) against the mirror place on the other side: ADC up by about Butcher's +29 % scaled to 12 h (+20 %), T2 and FLAIR
    /// a little brighter, as a few hours of vasogenic oedema are.
    /// </summary>
    [Fact(Explicit = true)]
    public void Perihaematomal_oedema_on_brainweb_raises_adc_and_t2()
    {
        string folder = Environment.GetEnvironmentVariable("OLYMPUS_BRAINWEB_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\brain";
        MrHeadModel normal = BrainWebModel.Load(folder, "04", cancellationToken: TestContext.Current.CancellationToken);
        var c = MrStudyPipeline.BrainCentroid(normal);
        var bleed = IntracranialBleed.Intraparenchymal(BleedSide.Left, 30.0, ParenchymalSite.Lobar, ageHours: 12.0);
        var (model, _) = MrLesions.WithBleed(normal, c, bleed);
        model = MrLesions.WithOedema(model, c, bleed);
        var overrides = MrLesions.HyperacuteClot(1.5).Concat(MrLesions.PerihaematomalOedema(1.5, 12.0)).ToDictionary(p => p.Key, p => p.Value);
        MrStudyResult study = MrStudyPipeline.Run(new MrStudyRequest(model, MrProtocols.Stroke1p5T.Series) { Overrides = overrides, CentreMm = c },
            TestContext.Current.CancellationToken);
        var keys = model.TissueKeys.ToList();
        int go = keys.IndexOf(MrLesions.GreyOedema), wo = keys.IndexOf(MrLesions.WhiteOedema);
        int g = keys.IndexOf("brain-grey"), w = keys.IndexOf("brain-white");
        bool Oedema(double x, double y, double z) => model.FractionAt(go, x, y, z) + model.FractionAt(wo, x, y, z) > 0.6;
        bool Mirror(double x, double y, double z) =>
            Oedema(2 * c.X - x, y, z) && model.FractionAt(g, x, y, z) + model.FractionAt(w, x, y, z) > 0.9;
        double Mean(MrSeriesResult s, Func<double, double, double, bool> keep)
        {
            double sum = 0;
            long n = 0;
            foreach (MrImage image in s.Images)
                for (int r = 0; r < image.Rows; r++)
                    for (int col = 0; col < image.Columns; col++)
                    {
                        double x = image.CentreMm.X + (col - image.Columns / 2) * image.ColumnSpacingMm;
                        double y = image.CentreMm.Y + (r - image.Rows / 2) * image.RowSpacingMm;
                        if (!keep(x, y, image.CentreMm.Z)) continue;
                        sum += image.Pixels[r * image.Columns + col];
                        n++;
                    }
            Assert.True(n > 20, $"{s.Description}: only {n} pixels");
            return sum / n;
        }
        double Ratio(Func<MrSeriesResult, bool> pick) { MrSeriesResult s = study.Series.First(pick); return Mean(s, Oedema) / Mean(s, Mirror); }
        double adc = Ratio(s => s.IsDerived && s.Series.Kind == MrSequenceKind.DiffusionEpi);
        double t2 = Ratio(s => s.Series.Name == "T2 TSE"), flair = Ratio(s => s.Series.Name == "FLAIR");
        output.WriteLine($"oedema rim vs mirror: ADC {adc:F2}, T2 {t2:F2}, FLAIR {flair:F2}");
        Assert.InRange(adc, 1.08, 1.35);
        Assert.True(t2 > 1.0, $"T2 {t2:F2}");
        Assert.True(flair > 1.0, $"FLAIR {flair:F2}");
    }

    /// <summary>
    /// Blood in the CSF on BrainWeb (D206, explicit, about a minute each): aneurysmal subarachnoid bleeds (a 0.5 mm layer, diluted to 35 %
    /// blood, and a 2 mm one, whole blood) and an intraventricular one (whole blood), placed by CT's painter on the stand-in CT. On FLAIR
    /// the bloody CSF must be brighter than CSF (Noguchi et al., Radiology 1995;196:773-777), and brighter than cortex exactly when it
    /// holds enough blood: blood–CSF mixtures at 37 °C on turbo-FLAIR passed cortex above a haematocrit of 22.4 % (half blood, whole blood
    /// at 45 %) at effective TE over 120 ms, a little more at shorter TE (ours is 108 ms) (Noguchi et al., AJNR 2000;21:923-927).
    /// </summary>
    [Theory(Explicit = true)]
    [InlineData(BleedKind.SubarachnoidBasal, 0.5, false)]
    [InlineData(BleedKind.SubarachnoidBasal, 2.0, true)]
    [InlineData(BleedKind.Intraventricular, 15.0, true)]
    public void Blood_in_the_csf_on_brainweb_is_bright_on_flair(BleedKind kind, double thicknessMm, bool brighterThanCortex)
    {
        string folder = Environment.GetEnvironmentVariable("OLYMPUS_BRAINWEB_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\brain";
        MrHeadModel normal = BrainWebModel.Load(folder, "04", cancellationToken: TestContext.Current.CancellationToken);
        var c = MrStudyPipeline.BrainCentroid(normal);
        var bleed = new IntracranialBleed(kind, BleedSide.Left, thicknessMm);
        var (model, ml) = MrLesions.WithCsfBleed(normal, c, bleed);
        MrStudyResult study = MrStudyPipeline.Run(new MrStudyRequest(model, MrProtocols.Stroke1p5T.Series)
        {
            Overrides = MrLesions.BloodyCsfOverride(1.5, bleed), CentreMm = c,
        }, TestContext.Current.CancellationToken);
        var keys = model.TissueKeys.ToList();
        int blood = keys.IndexOf(MrLesions.BloodyCsf), csf = keys.IndexOf("csf"), grey = keys.IndexOf("brain-grey");
        bool Mostly(int t, double x, double y, double z) => model.FractionAt(t, x, y, z) > 0.8;
        MrSeriesResult flair = study.Series.First(s => s.Series.Name == "FLAIR");
        double Mean(Func<double, double, double, bool> keep)
        {
            double sum = 0;
            long n = 0;
            foreach (MrImage image in flair.Images)
                for (int r = 0; r < image.Rows; r++)
                    for (int col = 0; col < image.Columns; col++)
                    {
                        double x = image.CentreMm.X + (col - image.Columns / 2) * image.ColumnSpacingMm;
                        double y = image.CentreMm.Y + (r - image.Rows / 2) * image.RowSpacingMm;
                        if (!keep(x, y, image.CentreMm.Z)) continue;
                        sum += image.Pixels[r * image.Columns + col];
                        n++;
                    }
            Assert.True(n > 20, $"only {n} pixels");
            return sum / n;
        }
        double inBlood = Mean((x, y, z) => model.FractionAt(blood, x, y, z) > 0.5);
        double inCsf = Mean((x, y, z) => Mostly(csf, x, y, z)), inGrey = Mean((x, y, z) => Mostly(grey, x, y, z));
        output.WriteLine($"{kind} {thicknessMm} mm: {ml:F1} mL; FLAIR bloody CSF / CSF {inBlood / inCsf:F2}, / grey matter {inBlood / inGrey:F2}");
        Assert.True(ml > 0.5, $"{ml:F2} mL");
        Assert.True(inBlood > 1.5 * inCsf, "not brighter than CSF on FLAIR");
        Assert.Equal(brighterThanCortex, inBlood > inGrey);
    }

    /// <summary>
    /// Contusions on BrainWeb (D210, explicit, about a minute): CT's 15 mL right inferior frontal cluster, pushed and painted as SimRadMr
    /// does. The painted blood is CT's volume, and in it (mostly clot) the hyperacute clot's look holds against grey matter: ADC near
    /// Silvera's 695 × 10⁻⁶ mm²/s, bright on DWI b1000 and T2.
    /// </summary>
    [Fact(Explicit = true)]
    public void Contusions_on_brainweb_are_cts_volume_with_a_hyperacute_look()
    {
        string folder = Environment.GetEnvironmentVariable("OLYMPUS_BRAINWEB_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\brain";
        MrHeadModel normal = BrainWebModel.Load(folder, "04", cancellationToken: TestContext.Current.CancellationToken);
        var c = MrStudyPipeline.BrainCentroid(normal);
        IntracranialBleed bleed = IntracranialBleed.Contusion(BleedSide.Right, 15.0);
        MrHeadModel pushed = MrLesions.WithMassEffect(normal, c, bleed);
        var (model, ml) = MrLesions.WithContusion(pushed, c, bleed);
        var overrides = MrLesions.HyperacuteClot(1.5).Concat(MrLesions.PerihaematomalOedema(1.5, bleed.AgeHours)).ToDictionary(p => p.Key, p => p.Value);
        MrStudyResult study = MrStudyPipeline.Run(new MrStudyRequest(model, MrProtocols.Stroke1p5T.Series) { Overrides = overrides, CentreMm = c },
            TestContext.Current.CancellationToken);
        var keys = model.TissueKeys.ToList();
        int core = keys.IndexOf(MrLesions.ClotCore), grey = keys.IndexOf("brain-grey");
        bool Clot(double x, double y, double z) => model.FractionAt(core, x, y, z) > 0.7;
        bool Grey(double x, double y, double z) => model.FractionAt(grey, x, y, z) > 0.9;
        double Mean(MrSeriesResult s, Func<double, double, double, bool> keep)
        {
            double sum = 0;
            long n = 0;
            foreach (MrImage image in s.Images)
                for (int r = 0; r < image.Rows; r++)
                    for (int col = 0; col < image.Columns; col++)
                    {
                        double x = image.CentreMm.X + (col - image.Columns / 2) * image.ColumnSpacingMm;
                        double y = image.CentreMm.Y + (r - image.Rows / 2) * image.RowSpacingMm;
                        if (!keep(x, y, image.CentreMm.Z)) continue;
                        sum += image.Pixels[r * image.Columns + col];
                        n++;
                    }
            Assert.True(n > 20, $"{s.Description}: only {n} pixels");
            return sum / n;
        }
        MrSeriesResult Pick(Func<MrSeriesResult, bool> pick) => study.Series.First(pick);
        double adc = Mean(Pick(s => s.IsDerived && s.Series.Kind == MrSequenceKind.DiffusionEpi), Clot);
        double Ratio(Func<MrSeriesResult, bool> pick) => Mean(Pick(pick), Clot) / Mean(Pick(pick), Grey);
        double dwi = Ratio(s => s.BValue == 1000 && !s.IsDerived), t2 = Ratio(s => s.Series.Name == "T2 TSE");
        output.WriteLine($"contusion 15 mL asked: {ml:F1} mL; clot ADC {adc:F0}, to grey matter DWI b1000 {dwi:F2}, T2 {t2:F2}");
        Assert.InRange(ml, 12.0, 18.0);
        Assert.InRange(adc, 556, 834);
        Assert.True(dwi > 1.1 && t2 > 1.1, $"DWI {dwi:F2}, T2 {t2:F2}");
    }

    /// <summary>
    /// How far the lateral ventricles (CSF within 25 mm of the midline, 30 mm front to back, 5-25 mm above the brain's centroid) move
    /// along x when <paramref name="bleed"/> pushes the MR head, and when CT's own push moves the same head's stand-in CT; and the MR push's time.
    /// </summary>
    private static (double Mr, double Ct, double Seconds) VentricleShift(MrHeadModel head, (double X, double Y, double Z) c, IntracranialBleed bleed)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        MrHeadModel pushed = MrLesions.WithMassEffect(head, c, bleed);
        double seconds = clock.Elapsed.TotalSeconds;
        int csf = head.TissueKeys.ToList().IndexOf("csf");
        double Centre(Func<int, int, int, double> weight)
        {
            double sum = 0, wx = 0;
            for (int k = 0; k < head.Nz; k++)
            {
                double z = head.OriginMm.Z + k * head.SpacingMm - c.Z;
                if (z < 5 || z > 25) continue;
                for (int j = 0; j < head.Ny; j++)
                {
                    double y = head.OriginMm.Y + j * head.SpacingMm - c.Y;
                    if (Math.Abs(y) > 30) continue;
                    for (int i = 0; i < head.Nx; i++)
                    {
                        double x = head.OriginMm.X + i * head.SpacingMm - c.X;
                        if (Math.Abs(x) > 25) continue;
                        double w = weight(i, j, k);
                        sum += w;
                        wx += w * x;
                    }
                }
            }
            return wx / sum;
        }
        double before = Centre((i, j, k) => head.Fractions(csf)[(int)head.Index(i, j, k)]);
        double after = Centre((i, j, k) => pushed.Fractions(csf)[(int)head.Index(i, j, k)]);
        CtVoxelVolume ct = MrLesions.StandInCt(head);
        var centre = new Olympus.Simulation.Geometry.Vec3(c.X, -c.Y, c.Z);
        float[] table = CtLesions.InnerTable(ct, centre);
        short[] hu;
        if (bleed.Kind == BleedKind.Intraparenchymal)
        {
            hu = (short[])ct.Hu.Clone();
            int nx = ct.Nx, ny = ct.Ny;
            CtLesions.ParenchymalPush(ct, ct.Hu, bleed, centre, table, (idx, sx, sy, sz, efface) =>
            {
                int i0 = (int)Math.Floor(sx), j0 = (int)Math.Floor(sy), k0 = (int)Math.Floor(sz);
                double fx = sx - i0, fy = sy - j0, fz = sz - k0, v = 0;
                for (int q = 0; q < 8; q++)
                {
                    int di = q & 1, dj = (q >> 1) & 1, dk = q >> 2;
                    short s = ct.Hu[((long)(k0 + dk) * ny + j0 + dj) * nx + i0 + di];
                    if (s >= CtLesions.BoneHu || s < -200) return;
                    v += (di == 0 ? 1 - fx : fx) * (dj == 0 ? 1 - fy : fy) * (dk == 0 ? 1 - fz : fz) * s;
                }
                if (v > -50 && v < 20) v += efface * (CtLesions.ParenchymaHu - v);
                hu[idx] = (short)Math.Round(v);
            });
        }
        else hu = CtLesions.Displace(ct, [bleed], centre, table, head.SpacingMm);
        double Csf(short v) => v > -50 && v < 20 ? 1 : 0;
        double ctAfter = Centre((i, j, k) => Csf(hu[(int)head.Index(i, head.Ny - 1 - j, k)]));
        double ctBefore = Centre((i, j, k) => Csf(ct.Hu[(int)head.Index(i, head.Ny - 1 - j, k)]));
        return (after - before, ctAfter - ctBefore, seconds);
    }

    /// <summary>Mean over the slice nearest <paramref name="p"/> (LPS mm) of the pixels within 8 mm of it, in-plane, that <paramref name="keep"/> accepts.</summary>
    private static double Roi(MrSeriesResult s, (double X, double Y, double Z) p, Func<double, double, double, bool> keep)
    {
        MrImage image = s.Images.MinBy(i => Math.Abs(i.CentreMm.Z - p.Z))!;
        double sum = 0;
        int n = 0;
        for (int r = 0; r < image.Rows; r++)
            for (int c = 0; c < image.Columns; c++)
            {
                double x = image.CentreMm.X + (c - image.Columns / 2) * image.ColumnSpacingMm;
                double y = image.CentreMm.Y + (r - image.Rows / 2) * image.RowSpacingMm;
                if ((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y) > 64 || !keep(x, y, image.CentreMm.Z)) continue;
                sum += image.Pixels[r * image.Columns + c];
                n++;
            }
        Assert.True(n > 20, $"only {n} brain pixels near the infarct centre");
        return sum / n;
    }
}