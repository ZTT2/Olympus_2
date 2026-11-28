using System.Runtime.CompilerServices;
using Olympus.Simulation.Gpu.Shaders;

namespace Olympus.Simulation.Gpu.Operators;

/// <summary>
/// The one place compiled pipelines are cached: once per device, shader file and entry point, whichever operator instance asks, so a
/// shader compiles once for the life of the device however often <see cref="GpuDeviceFactory.Operators"/> builds operators.
/// </summary>
internal static class GpuPipelineCache
{
    private static readonly ConditionalWeakTable<IGpuDevice, Dictionary<string, IGpuPipeline>> Pipelines = new();

    /// <summary>The pipeline of <paramref name="entryPoint"/> in <paramref name="shaderFile"/> on <paramref name="device"/>, compiled on first use.</summary>
    internal static IGpuPipeline Get(IGpuDevice device, string shaderFile, string entryPoint, string label)
    {
        ArgumentNullException.ThrowIfNull(device);
        Dictionary<string, IGpuPipeline> cache = Pipelines.GetValue(device, _ => []);
        string key = shaderFile + "|" + entryPoint;
        lock (cache)
        {
            if (!cache.TryGetValue(key, out IGpuPipeline? pipeline)) cache[key] = pipeline = device.CreatePipeline(ShaderSource.Load(shaderFile), entryPoint, label);
            return pipeline;
        }
    }
}
