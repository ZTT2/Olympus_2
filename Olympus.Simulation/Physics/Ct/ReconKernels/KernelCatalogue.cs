using Olympus.Simulation.Phantoms;

namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// The reconstruction kernels a simulated unit offers (plan step 5.7e): its generic kernels (<see cref="FbpKernel"/>) and its Siemens-style
/// kernel families (<see cref="SiemensStyleFamily"/>, each at any resolution index), from the unit's <see cref="CtKernelFamilies"/> or,
/// when it lists none, every generic kernel and every modelled family. <see cref="Resolve"/> turns a typed or stored name ("Standard",
/// "Br40f", "Br40f-style", an older name such as "B30f") into the <see cref="IReconKernel"/> a request takes.
/// </summary>
public sealed class KernelCatalogue
{
    private KernelCatalogue(string unit, IReadOnlyList<FbpKernel> generic, IReadOnlyList<SiemensStyleFamily> families, SiemensStyleTable table)
    {
        Unit = unit;
        GenericKernels = generic;
        SiemensStyleFamilies = families;
        Table = table;
    }

    /// <summary>The unit's key@version.</summary>
    public string Unit { get; }

    /// <summary>The generic kernels the unit offers, in its order.</summary>
    public IReadOnlyList<FbpKernel> GenericKernels { get; }

    /// <summary>The Siemens-style families the unit offers, in its order.</summary>
    public IReadOnlyList<SiemensStyleFamily> SiemensStyleFamilies { get; }

    /// <summary>The Siemens-style table the families come from.</summary>
    public SiemensStyleTable Table { get; }

    /// <summary>
    /// The catalogue of <paramref name="unit"/> (a CT unit); throws <see cref="InvalidDataException"/> when its lists name a generic kernel
    /// the library does not have or a family without a modelled target shape.
    /// </summary>
    public static KernelCatalogue For(SimulatedUnitDefinition unit, SiemensStyleTable? table = null)
    {
        ArgumentNullException.ThrowIfNull(unit);
        CtUnitParameters ct = unit.Ct ?? throw new ArgumentException($"Simulated unit '{unit.KeyAtVersion}' is not a CT unit.", nameof(unit));
        SiemensStyleTable t = table ?? SiemensStyleTable.BuiltIn;
        if (ct.Kernels is not { } listed) return new KernelCatalogue(unit.KeyAtVersion, FbpKernel.All, SiemensStyleKernels.OfferedFamilies(t), t);
        var generic = listed.Generic.Select(n => FbpKernel.TryByName(n)
            ?? throw new InvalidDataException($"Simulated unit '{unit.KeyAtVersion}' lists generic kernel '{n}', which Olympus does not have ({string.Join(", ", FbpKernel.All.Select(k => k.Name))}).")).ToList();
        var families = listed.SiemensStyle.Select(f => t.Family(f) is { Shape: not null } family ? family
            : throw new InvalidDataException($"Simulated unit '{unit.KeyAtVersion}' lists Siemens-style family '{f}', which is not modelled ({string.Join(", ", SiemensStyleKernels.OfferedFamilies(t).Select(x => x.Family))}).")).ToList();
        return new KernelCatalogue(unit.KeyAtVersion, generic, families, t);
    }

    /// <summary>True when the unit offers <paramref name="kernel"/>.</summary>
    public bool Offers(IReconKernel kernel) => kernel switch
    {
        FbpKernel g => GenericKernels.Contains(g),
        SiemensStyleKernel s => ReferenceEquals(s.Table, Table) && SiemensStyleFamilies.Any(f => f.Family == s.Kernel.Family),
        _ => false,
    };

    /// <summary>The kernel named <paramref name="name"/> on this unit, or null with the reason in <paramref name="reason"/>.</summary>
    public IReconKernel? TryResolve(string? name, out string? reason)
    {
        reason = null;
        if (FbpKernel.TryByName(name) is { } generic)
        {
            if (GenericKernels.Contains(generic)) return generic;
            reason = $"{generic.Name} is not offered on {Unit}.";
            return null;
        }
        ParsedKernelName p = KernelName.Parse(name, Table);
        if (!p.IsOffered)
        {
            reason = p.Error is { } e ? $"'{name}', position {e.Position}: {e.Message}" : p.NotOfferedReason ?? $"'{name}' is not a kernel Olympus offers.";
            return null;
        }
        var kernel = new SiemensStyleKernel(p.Kernel!, Table);
        if (Offers(kernel)) return kernel;
        reason = $"{kernel.Kernel.Family} kernels are not offered on {Unit}; it offers {string.Join(", ", SiemensStyleFamilies.Select(f => f.Family))}.";
        return null;
    }

    /// <summary>The kernel named <paramref name="name"/> on this unit; throws <see cref="ArgumentException"/> with the reason.</summary>
    public IReconKernel Resolve(string name) => TryResolve(name, out string? reason) ?? throw new ArgumentException(reason, nameof(name));
}
