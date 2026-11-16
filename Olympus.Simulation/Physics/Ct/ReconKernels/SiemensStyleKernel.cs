namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// A Siemens-style kernel as a recipe asks for it, e.g. Br40f (plan decisions P14–P16): its target image MTF
/// (<see cref="SiemensStyleKernels.Target"/>) becomes a filter only for a given simulated unit, by <see cref="KernelCalibrator"/>.
/// Its <see cref="Name"/> always carries "-style" (the image's Convolution Kernel reads "Br40f-style"): an Olympus approximation, never
/// Siemens' filter.
/// </summary>
public sealed record SiemensStyleKernel : IReconKernel
{
    /// <summary>The suffix of every Siemens-style kernel's stored name.</summary>
    public const string StyleSuffix = "-style";

    /// <summary>A Siemens-style kernel; throws <see cref="ArgumentException"/> when its family has no target shape in <paramref name="table"/>.</summary>
    public SiemensStyleKernel(KernelName kernel, SiemensStyleTable? table = null)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        Table = table ?? SiemensStyleTable.BuiltIn;
        if (!SiemensStyleKernels.IsOffered(kernel, Table))
            throw new ArgumentException($"{kernel.Text}: the {kernel.Family} kernels are not offered as Siemens-style kernels.", nameof(kernel));
        Kernel = kernel;
    }

    /// <summary>The kernel name (type, sub-type, index, scan mode).</summary>
    public KernelName Kernel { get; }

    /// <summary>The Siemens-style table its target comes from.</summary>
    public SiemensStyleTable Table { get; }

    /// <summary>The stored name, e.g. "Br40f-style" (ASCII).</summary>
    public string Name => Kernel.Text + StyleSuffix;

    /// <summary>"siemens-style:Br40f:siemens-style@1": the name (it is stored with the image) and the table version.</summary>
    public string KeyText() => $"siemens-style:{Kernel.Text}:{Table.KeyAtVersion}";

    /// <summary>The kernel named <paramref name="text"/> ("Br40f", "Br40f-style" or an older name such as "B30f"); throws <see cref="FormatException"/> with the parser's reason.</summary>
    public static SiemensStyleKernel Parse(string text, SiemensStyleTable? table = null)
    {
        SiemensStyleTable t = table ?? SiemensStyleTable.BuiltIn;
        ParsedKernelName p = KernelName.Parse(text, t);
        if (!p.IsOffered)
            throw new FormatException(p.Error is { } e ? $"'{text}', position {e.Position}: {e.Message}" : p.NotOfferedReason ?? $"'{text}' is not an offered kernel.");
        return new SiemensStyleKernel(p.Kernel!, t);
    }

    /// <inheritdoc />
    public bool Equals(SiemensStyleKernel? other) => other is not null && Kernel == other.Kernel && ReferenceEquals(Table, other.Table);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Kernel, Table.KeyAtVersion);
}
