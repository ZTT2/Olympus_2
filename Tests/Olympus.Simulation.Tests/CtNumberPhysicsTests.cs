using System.Globalization;
using System.Text;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 2.8b remainder (explicit, informational): the fit itself and a table of reference-spectrum CT numbers of every ACR insert at
/// 80/100/120/140 kV beside the user's go.Top sweep (digest F-real-scans.md §2, "CT numbers vs kV"); written to
/// %TEMP%/olympus-ct-number-report.txt. Phase 5 turns the measured values into targets.
/// </summary>
public class CtNumberPhysicsTests
{
    [Fact(Explicit = true)]
    public void Report_fit_and_ct_numbers_against_the_users_kv_sweep()
    {
        var sb = new StringBuilder();
        CultureInfo c = CultureInfo.InvariantCulture;
        XrayReport(sb, c);
        BoneMimicFit? bone = CtNumberFit.FitBoneMimic(955, 1268.5 / 867.3, 0.30, 0.50, 0.001, 1.5, 1.6);
        sb.AppendLine(bone is null ? "bone: no fit" : string.Create(c,
            $"bone fit: HA {bone.HydroxyapatiteFraction:F3}, rho {bone.DensityGPerCm3:F4}, HU80 {bone.Hu80:F1} HU120 {bone.Hu120:F1} HU140 {bone.Hu140:F1} ratio {bone.Ratio80To140:F3}"));
        foreach (double f in new[] { 0.30, 0.35, 0.40, 0.45, 0.50 })
        {
            var comp = CtPhantomMaterials.BoneMimicComposition(f);
            double rho = CtNumberFit.DensityForHu(comp, 955, CtNumberReference.Spectrum(120));
            sb.AppendLine(string.Create(c, $"  HA {f:F2}: rho for 955 HU = {rho:F4}"));
        }
        sb.AppendLine(string.Create(c, $"solid water rho for 0 HU = {CtNumberFit.DensityForHu(CtPhantomMaterials.SolidWater.MassFractions, 0, CtNumberReference.Spectrum(120)):F5}"));
        sb.AppendLine(string.Create(c, $"m2 bg rho for 90 HU = {CtNumberFit.DensityForHu(CtPhantomMaterials.AcrModule2Background.MassFractions, 90, CtNumberReference.Spectrum(120)):F5}"));
        sb.AppendLine("material, HU at 80/100/120/140 kV (reference spectrum) | measured go.Top");
        (string Name, PhantomMaterial M, string Measured)[] rows =
        [
            ("polyethylene", CtPhantomMaterials.Ldpe, "-119.8 / -99.1 / -89.4 / -82.0"),
            ("bone", CtPhantomMaterials.BoneMimic, "1268.5 / 1065.3 / 947.1 / 867.3"),
            ("acrylic", BuiltInMaterials.Pmma, "107.8 / 120.7 / 127.9 / 133.3"),
            ("air", BuiltInMaterials.Air, "-998.0 / -995.7 / -997.8 / -995.2"),
            ("solid water", CtPhantomMaterials.SolidWater, "4.1 / 4.3 / 3.3 / 3.4"),
            ("m2 background", CtPhantomMaterials.AcrModule2Background, "+81 to +89 (120 kV)"),
            ("m2 rod", CtPhantomMaterials.AcrModule2Rod, "background + 6"),
        ];
        foreach (var (name, m, measured) in rows)
        {
            double[] hu = new double[] { 80, 100, 120, 140 }.Select(kv => CtNumberReference.Hu(m, kv)).ToArray();
            sb.AppendLine(string.Create(c, $"{name}: {hu[0]:F1} / {hu[1]:F1} / {hu[2]:F1} / {hu[3]:F1} | {measured}"));
        }
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "olympus-ct-number-report.txt"), sb.ToString());
        Assert.NotNull(bone);
    }

    private static void XrayReport(StringBuilder sb, CultureInfo c)
    {
        var unit = Olympus.Simulation.Phantoms.BuiltInDefinitions.Units.Get("generic-ct-64@1");
        foreach (double kv in new[] { 80.0, 100.0, 120.0, 140.0 })
        {
            CtBeam beam = CtBeam.ForUnit(unit, kv);
            sb.AppendLine(string.Create(c, $"{kv} kV: HVL iso {beam.AtIsocentre.Hvl1Mm():F3} mm Al, before bowtie {beam.BeforeBowtie.Hvl1Mm():F3}, mean E ref {CtNumberReference.Spectrum(kv).MeanEnergyKeV:F2}"));
        }
    }
}
