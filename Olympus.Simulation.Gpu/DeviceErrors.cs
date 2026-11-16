namespace Olympus.Simulation.Gpu;

/// <summary>
/// The GPU device was lost (driver reset, removed adapter, out of memory) or stopped answering within its timeout. The device never
/// recovers: the running operator finishes on the CPU and the GPU stays off for the rest of the session (plan §2.4, GPU safety).
/// </summary>
public sealed class GpuDeviceLostException : Exception
{
    /// <summary>Creates the exception with the reason shown to the user and logged.</summary>
    public GpuDeviceLostException(string message) : base(message)
    {
    }

    /// <summary>Creates the exception with the reason and the error that revealed it.</summary>
    public GpuDeviceLostException(string message, Exception inner) : base(message, inner)
    {
    }
}
