using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Tools.IrStrengthCal;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9c (default tier): the built-in iterative strength table <c>ir-strength.json</c>: its identity and targets, its calibration
/// settings and unit key against the code that generates it, the fit stage regenerated from its own grid points, the lookup (groups,
/// clamping, monotone in strength, κ bound) and the settings' use of it.
/// </summary>
public class IrStrengthTableTests
{
    private static IrStrengthTable Table => IrStrengthTable.BuiltIn;

    private static IrStrengthProfileTable Safire => Table.Profile(IrProfile.SafireStyle);

    private static readonly SystemMtf RealisticSystem = IrWaterPhantom.SystemFor(Unit, IrCalibrationSettings.Default);

    private static KernelCalibration Analytic(string name) => KernelCalibrator.Analytic(SiemensStyleKernel.Parse(name), RealisticSystem);

    [Fact]
    public void The_built_in_table_is_versioned_and_holds_the_safire_style_targets()
    {
        Assert.Equal("ir-strength@1", Table.KeyAtVersion);
        Assert.Equal([0.89, 0.78, 0.67, 0.56, 0.46], Safire.Targets);
        Assert.Equal(IrStrengthFit.QuadraticInXAndPixel, Safire.FitForm);
        Assert.Equal(["fine-noise", "lung", "quantitative", "regular", "vascular"], Safire.Groups.SelectMany(g => g.Shapes).Order(StringComparer.Ordinal));
        Assert.Equal(SimulationJson.Write(IrCalibrationSettings.Default), SimulationJson.Write(Safire.Calibration));
    }

    [Fact]
    public void The_table_was_calibrated_on_the_generic_units_realistic_blur_and_an_edited_unit_needs_the_water_check()
    {
        Assert.Equal(RealisticSystem.KeyText(), Safire.UnitKey);
        Assert.True(IrStrengthCalibration.IsCalibratedFor(Table, IrProfile.SafireStyle, RealisticSystem));
        CtUnitParameters ct = Unit.Ct!;
        SimulatedUnitDefinition edited = Unit with { Ct = ct with { Detector = ct.Detector with { ApertureMm = 1.2 } } };
        Assert.False(IrStrengthCalibration.IsCalibratedFor(Table, IrProfile.SafireStyle, IrWaterPhantom.SystemFor(edited, IrCalibrationSettings.Default)));
    }

    [Fact]
    public void Refitting_the_stored_grid_points_regenerates_the_stored_fit_and_its_check()
    {
        IrStrengthTable refitted = StrengthTableGenerator.Refit(Table);
        Assert.Equal(SimulationJson.Write(Table), SimulationJson.Write(refitted));
    }

    [Fact]
    public void The_grid_has_128_points_and_every_stored_point_is_one_of_them()
    {
        List<PlannedPoint> plan = StrengthTableGenerator.Plan(StrengthTableGenerator.AllGroups, IrCalibrationSettings.Default);
        Assert.Equal(4 * 8 * 4, plan.Count);
        var planned = plan.Select(p => (p.Group.Group, p.Kernel, p.PixelMm)).ToHashSet();
        foreach (IrStrengthGroup g in Safire.Groups)
            foreach (IrStrengthPoint p in g.Points)
                Assert.Contains((g.Group, p.Kernel, p.PixelMm), planned);
    }

    [Theory]
    [InlineData("Br32")]
    [InlineData("Br40")]
    [InlineData("Br64")]
    [InlineData("Hr56")]
    [InlineData("Bf40")]
    [InlineData("Hf38")]
    [InlineData("Bv40")]
    [InlineData("Hv56")]
    [InlineData("Bl60")]
    [InlineData("Qr40")]
    [InlineData("Qr69")]
    public void Kappa_rises_with_strength_and_stays_below_80_percent_of_the_bound(string kernel)
    {
        KernelCalibration k = Analytic(kernel);
        foreach (double px in new[] { 0.3, 0.45, 0.7, 1.0, 1.2 })
        {
            double[] kappa = Enumerable.Range(1, 5).Select(s => Table.Kappa(IrProfile.SafireStyle, k, px, s)).ToArray();
            Assert.All(kappa, v => Assert.InRange(v, 1e-3, 0.8 * SiemensStyleIrSettings.MaxKappa));
            Assert.True(kappa.Zip(kappa.Skip(1)).All(p => p.Second > p.First), $"{kernel} at {px} mm: κ {string.Join(" ", kappa)}");
        }
    }

    [Fact]
    public void The_lookup_is_clamped_to_the_fitted_span_and_scales_with_the_image_loops()
    {
        IrStrengthGroup g = Safire.Groups.Single(x => x.Group == "regular");
        string form = Safire.FitForm;
        const int nr = SiemensStyleIrSettings.DefaultRawLoops;
        const double px = 0.5;
        double Kappa(double x) => g.Kappa(x, px, 0, SiemensStyleIr.ImageLoopsFor(x / px * FbpKernel.MmPerCm, px, nr), 3, form, nr);
        Assert.Equal(Kappa(g.MinRho50TimesPixel), Kappa(g.MinRho50TimesPixel / 2), 12); // κ, not κ·Ni, is held outside the span
        Assert.Equal(Kappa(g.MaxRho50TimesPixel), Kappa(g.MaxRho50TimesPixel * 2), 12);
        Assert.Equal(g.Kappa(0.3, px, 0, 8, 3, form, nr) / 2, g.Kappa(0.3, px, 0, 16, 3, form, nr), 12);
        Assert.Throws<ArgumentOutOfRangeException>(() => g.Kappa(0.3, px, 0, 8, 0, form, nr));
        Assert.Throws<ArgumentOutOfRangeException>(() => g.Kappa(0.3, px, 1, 8, 3, form, nr));
        Assert.All(Safire.Groups.SelectMany(x => x.Points).Where(p => p.Excluded is not null), p => Assert.True(
            p.Limited || p.Rho50TimesPixel > StrengthTableGenerator.MaxFittedRho50TimesPixel || Math.Abs(p.RatioAtZero - 1) > StrengthTableGenerator.MaxIdentityError));
    }

    [Theory]
    [InlineData("Br40", 0.25, 0.4)]
    [InlineData("Br64", 0.25, 0.4)]
    [InlineData("Br32", 1.02, 1.0)] // above 1.03 mm every kernel is pixel-limited (its own fit, already held at its span)
    public void Outside_the_calibrated_pixels_the_fits_pixel_term_is_held_at_the_span(string kernel, double px, double held)
    {
        KernelCalibration k = Analytic(kernel);
        (IrStrengthGroup g, int shape) = Safire.Group(k);
        double x = IrStrengthFit.Rho50TimesPixel(k.AimRho50LpPerCm, px);
        int ni = SiemensStyleIr.ImageLoopsFor(k.AimRho50LpPerCm, px, SiemensStyleIrSettings.DefaultRawLoops);
        Assert.Equal((0.4, 1.0), (Safire.MinPixelMm, Safire.MaxPixelMm));
        Assert.Equal(g.Kappa(x, held, shape, ni, 3, Safire.FitForm, Safire.Calibration.RawLoops), Table.Kappa(IrProfile.SafireStyle, k, px, 3), 12);
        Assert.NotEqual(g.Kappa(x, px, shape, ni, 3, Safire.FitForm, Safire.Calibration.RawLoops), Table.Kappa(IrProfile.SafireStyle, k, px, 3));
        Assert.Null(SiemensStyleIr.LimitedNote(k, px));
        Assert.True(Table.CheckNeeded(IrProfile.SafireStyle, k, px).HasFlag(IrStrengthCheck.PixelSize)); // and the pipeline adds the water check
    }

    [Fact]
    public void The_water_check_is_needed_outside_the_pixels_for_documented_kernel_deviations_and_other_admire_slices()
    {
        KernelCalibration br40 = Analytic("Br40"), br59 = Analytic("Br59"), br64 = Analytic("Br64"), br69 = Analytic("Br69"), bf59 = Analytic("Bf59"), bl64 = Analytic("Bl64");
        Assert.Equal(IrStrengthCheck.None, Table.CheckNeeded(IrProfile.SafireStyle, br40, 0.7));
        Assert.Equal(IrStrengthCheck.None, Table.CheckNeeded(IrProfile.SafireStyle, br40, 0.4));
        Assert.Equal(IrStrengthCheck.None, Table.CheckNeeded(IrProfile.SafireStyle, br40, 1.0));
        // SAFIRE-style's table leaves out Br64, Br69, Bf59 and up and Qr59 and up at 0.4 mm (β = 0 identity off by more than 0.01)
        Assert.Equal(IrStrengthCheck.KernelAndPixel, Table.CheckNeeded(IrProfile.SafireStyle, br64, 0.4));
        Assert.Equal(IrStrengthCheck.KernelAndPixel, Table.CheckNeeded(IrProfile.SafireStyle, br69, 0.4));
        Assert.Equal(IrStrengthCheck.KernelAndPixel, Table.CheckNeeded(IrProfile.SafireStyle, bf59, 0.4));
        Assert.Equal(IrStrengthCheck.None, Table.CheckNeeded(IrProfile.SafireStyle, br59, 0.4)); // fitted (identity 0.994)
        Assert.Equal(IrStrengthCheck.None, Table.CheckNeeded(IrProfile.SafireStyle, bl64, 0.4)); // fitted (identity 0.991)
        Assert.Equal(IrStrengthCheck.None, Table.CheckNeeded(IrProfile.SafireStyle, br64, 0.6)); // limited: the limited fit holds
        Assert.Equal(IrStrengthCheck.KernelAndPixel | IrStrengthCheck.PixelSize, Table.CheckNeeded(IrProfile.SafireStyle, br64, 0.39));
        Assert.Equal(IrStrengthCheck.None, Table.CheckNeeded(IrProfile.AdmireStyle, br64, 0.4, 4)); // ADMIRE-style fitted these points
        Assert.Equal(IrStrengthCheck.SubSlices, Table.CheckNeeded(IrProfile.AdmireStyle, br40, 0.7, 2));
        Assert.Equal(IrStrengthCheck.SubSlices, Table.CheckNeeded(IrProfile.AdmireStyle, br40, 0.7, 8));
        Assert.Equal(IrStrengthCheck.None, Table.CheckNeeded(IrProfile.SafireStyle, br40, 0.7, 2)); // SAFIRE-style runs on the final slice
    }

    [Fact]
    public void A_pixel_limited_kernel_takes_kappa_from_its_groups_limited_fit()
    {
        KernelCalibration br64 = Analytic("Br64");
        IrStrengthGroup g = Safire.Groups.Single(x => x.Group == "regular");
        Assert.NotNull(g.Limited);
        Assert.Contains(g.Points, p => p.Limited && p.Kernel == "Br64" && p.PixelMm == 1.0);
        int ni = SiemensStyleIr.ImageLoopsFor(SiemensStyleIr.EngineRho50LpPerCm(br64, 0.9), 0.9, SiemensStyleIrSettings.DefaultRawLoops);
        double x = IrStrengthFit.Rho50TimesPixel(SiemensStyleIr.EngineRho50LpPerCm(br64, 0.9), 0.9), aim = IrStrengthFit.Rho50TimesPixel(br64.AimRho50LpPerCm, 0.9);
        Assert.Equal(g.Limited!.Kappa(0.9, x, aim, 0, 1, ni, 3), Table.Kappa(IrProfile.SafireStyle, br64, 0.9, 3), 12);
        Assert.Equal(g.Limited.Kappa(g.Limited.MaxPixelMm, x, aim, 0, 1, ni, 3), g.Limited.Kappa(2.0, x, aim, 0, 1, ni, 3), 12); // clamped to its pixel span
        Assert.Equal(g.Limited.Kappa(0.9, x, g.Limited.MaxAimRho50TimesPixel, 0, 1, ni, 3), g.Limited.Kappa(0.9, x, 5.0, 0, 1, ni, 3), 12); // and its aim span
    }

    [Fact]
    public void The_fit_recovers_a_function_in_its_basis()
    {
        string form = IrStrengthFit.CubicInXQuadraticInPixel;
        double[] truth = [-1.5, 0.2, -0.3, 0.05, 0.1, -0.2, 0.03, 0.07, 0.15];
        var rows = new List<(double[] Phi, double Y)>();
        foreach (double x in new[] { 0.1, 0.15, 0.2, 0.3, 0.45 })
            foreach (double px in new[] { 0.4, 0.6, 1.0 })
                foreach (int shape in new[] { 0, 1 })
                {
                    double[] phi = IrStrengthFit.Basis(form, x, px, shape, 2);
                    rows.Add((phi, IrStrengthFit.Dot(truth, phi)));
                }
        double[] fitted = IrStrengthFit.Fit(rows);
        for (int j = 0; j < truth.Length; j++) Assert.Equal(truth[j], fitted[j], 9);
        Assert.Throws<ArgumentException>(() => IrStrengthFit.Fit(rows.Take(5).ToList()));
        Assert.Throws<InvalidDataException>(() => IrStrengthFit.BasisSize("cubic@9", 1));
        Assert.Equal(8, IrStrengthFit.BasisSize(form, 1));
    }

    [Fact]
    public void A_table_with_rising_targets_or_missing_coefficients_is_refused()
    {
        IrStrengthTable rising = Table with { Profiles = [Safire with { Targets = [0.46, 0.56, 0.67, 0.78, 0.89] }] };
        Assert.Throws<InvalidDataException>(() => IrStrengthTable.Read(SimulationJson.Write(rising)));
        IrStrengthGroup g = Safire.Groups[0];
        IrStrengthTable shortFit = Table with { Profiles = [Safire with { Groups = [g with { Coefficients = g.Coefficients.Take(4).ToArray() }, .. Safire.Groups.Skip(1)] }] };
        Assert.Throws<InvalidDataException>(() => IrStrengthTable.Read(SimulationJson.Write(shortFit)));
    }

    [Fact]
    public void The_settings_take_kappa_from_the_table_times_the_water_check_scale()
    {
        KernelCalibration br40 = Analytic("Br40");
        double table = Table.Kappa(IrProfile.SafireStyle, br40, 0.7, 3);
        Assert.Equal(table, new SiemensStyleIrSettings().EffectiveKappa(br40, 0.7));
        Assert.Equal(1.2 * table, new SiemensStyleIrSettings(KappaScale: 1.2).EffectiveKappa(br40, 0.7), 12);
        Assert.Equal(0.25, new SiemensStyleIrSettings(Kappa: 0.25, KappaScale: 1.2).EffectiveKappa(br40, 0.7));
        Assert.Equal(SiemensStyleIrSettings.MaxKappa, new SiemensStyleIrSettings(5, KappaScale: 100).EffectiveKappa(br40, 0.7));
        IrLoopPlan plan = SiemensStyleIr.Plan(br40, new ReconstructionGrid(64, 0.7), new SiemensStyleIrSettings());
        Assert.Equal(table / (SiemensStyleIr.StepSize * 4.0 * new EdgePreservingPrior(PriorNeighbourhood.InPlane8).WeightSum), plan.PriorWeight, 12);
    }
}
