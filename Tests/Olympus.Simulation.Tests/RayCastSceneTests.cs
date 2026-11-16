using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The GPU projector's scene of a compiled phantom (Phase 7 wiring of step 7.2): <c>RayCastScene.Of</c> gives the scene the test-only
/// <see cref="GpuScenes"/> builder gives from the phantom definition, and the CPU projector's output is unchanged by the geometry's
/// read-only accessors (a SHA-256 probe recorded before and after the change).
/// </summary>
public class RayCastSceneTests
{
    [Theory]
    [InlineData("water-200@1")]
    [InlineData("acr-ct-464@1")]
    [InlineData("ctdi-32@1")]
    [InlineData("csg")] // AnalyticProjectorGpuTests' union, intersection and difference phantom
    public void The_scene_of_a_compiled_phantom_equals_the_scene_built_from_its_definition(string key)
    {
        PhantomDefinition phantom = key == "csg" ? AnalyticProjectorGpuTests.CsgPhantom() : BuiltInDefinitions.Phantoms.Get(key);
        PhantomPlacement placement = PhantomPlacement.Default with { OffsetXMm = 3.5, OffsetYMm = -2.0, OffsetZMm = 7.0, RotationZDeg = 12.0 };
        RayCastScene? scene = RayCastScene.Of(CompiledPhantom.Compile(phantom, placement));
        Assert.NotNull(scene);
        RayCastScene expected = GpuScenes.Of(phantom, placement.ToTransform());
        Assert.Equal(expected.Regions.Count, scene.Regions.Count);
        int first = Enumerable.Range(0, scene.Regions.Count).FirstOrDefault(i => scene.Regions[i] != expected.Regions[i], -1);
        Assert.True(first < 0, first < 0 ? "" : $"region {first}: {scene.Regions[first]} vs {expected.Regions[first]}");
        Assert.True(scene.SameAs(expected));
    }

    /// <summary>The SHA-256 of the CPU projector's output for the ACR phantom (2 rows, 100 views, 3 × 3 sub-rays, 70 keV), to a report file.</summary>
    [Fact(Explicit = true)]
    public void Cpu_projector_output_hash_probe()
    {
        string hash = ProjectorHash("acr-ct-464@1");
        File.AppendAllText(Path.Combine(Path.GetTempPath(), "olympus-projector-hash.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} acr-ct-464 {hash}{Environment.NewLine}");
    }

    private static string ProjectorHash(string phantom)
    {
        FanBeamGeometry g = UnitGeometry(100);
        var projector = new AnalyticProjector(CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get(phantom), PhantomPlacement.Default),
            PhantomMaterialLibrary.BuiltIn, g, ProjectorSpectrum.Monoenergetic(70.0, g.Channels), new ProjectorOptions { DetectorSubRays = 3, FocalSpotSubRays = 3 });
        Sinogram s = projector.Project([0.0, 40.0], TestContext.Current.CancellationToken);
        return Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(s.Values.AsSpan())));
    }
}
