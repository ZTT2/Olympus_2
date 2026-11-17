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

/// <summary>
/// A call needs more than the device allows (a buffer above <see cref="GpuLimits.MaxBufferSize"/> or a binding above
/// <see cref="GpuLimits.MaxStorageBufferBindingSize"/>). Thrown before anything reaches the GPU: the device stays healthy, so that one call
/// runs on the CPU twin and the GPU stays on for the next job.
/// </summary>
public sealed class GpuCapacityException : Exception
{
    /// <summary>Creates the exception with what did not fit.</summary>
    public GpuCapacityException(string message) : base(message)
    {
    }

    /// <summary>Throws when <paramref name="bytes"/> exceeds <paramref name="limitBytes"/> (<paramref name="what"/> names the buffer or binding).</summary>
    public static void ThrowIfOver(ulong bytes, ulong limitBytes, string what)
    {
        if (bytes > limitBytes)
            throw new GpuCapacityException($"{what} needs {bytes >> 20} MiB, more than the GPU allows ({limitBytes >> 20} MiB).");
    }
}
