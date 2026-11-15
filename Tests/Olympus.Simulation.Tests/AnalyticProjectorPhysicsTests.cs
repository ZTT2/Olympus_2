using System.Diagnostics;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>Step 3.2a (explicit): projecting the ACR phantom with the generic unit's bowtie spectra; reports the time per view to %TEMP%/olympus-projector-report.txt.</summary>
public class AnalyticProjectorPhysicsTests
{
    [Fact(Explicit = true)]
    public void Acr_module_1_projects_with_bowtie_spectra()
    {
        SimulatedUnitDefinition unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");
        FanBeamGeometry full = FanBeamGeometry.FromUnit(unit);
        const int views = 50;
        var g = new FanBeamGeometry(full.SourceToIsocentreMm, full.SourceToDetectorMm, full.Channels, full.ChannelPitchRad, full.QuarterDetectorOffset, views, full.FocalSpotFwhmMm);
        var phantom = CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default);
        ProjectorSpectrum spectrum = ProjectorSpectrum.EnergyIntegrating(CtBeam.ForUnit(unit, 120));
        var proj = new AnalyticProjector(phantom, PhantomMaterialLibrary.BuiltIn, g, spectrum);
        var sw = Stopwatch.StartNew();
        Sinogram s = proj.Project([0.0], TestContext.Current.CancellationToken);
        sw.Stop();
        float centre = s[0, 0, g.Channels / 2];
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "olympus-projector-report.txt"), FormattableString.Invariant(
            $"ACR module 1, 120 kV, 5x5 sub-rays, {spectrum.EnergiesKeV.Count} energies: {sw.Elapsed.TotalMilliseconds / views:F1} ms per view (896 channels, 1 row, {Environment.ProcessorCount} cores); centre p = {centre:F4}"));
        Assert.All(s.Values, v => Assert.True(float.IsFinite(v) && v >= -1e-3f));
        Assert.InRange(centre, 3.0f, 5.0f); // about 200 mm of water-like material at an effective mu near 0.02 /mm
    }
}

