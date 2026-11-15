namespace Olympus.Simulation.Gpu;

/// <summary>A GPU adapter the simulation can run on (placeholder; real members arrive in a later phase).</summary>
public interface IGpuDevice : IDisposable
{
    /// <summary>Human-readable adapter name.</summary>
    string AdapterName { get; }
}
