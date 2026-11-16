using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>Step 5.7e: the unit lists its kernel families (<see cref="CtKernelFamilies"/>) and <see cref="KernelCatalogue"/> resolves names on it.</summary>
public class KernelCatalogueTests
{
    private static SimulatedUnitDefinition WithKernels(CtKernelFamilies? kernels) => Unit with { Ct = Unit.Ct! with { Kernels = kernels } };

    [Fact]
    public void The_generic_unit_lists_its_generic_kernels_and_siemens_style_families()
    {
        CtKernelFamilies listed = Unit.Ct!.Kernels!;
        Assert.Equal(["Standard", "Bone", "Hann", "SheppLogan", "RamLak"], listed.Generic);
        Assert.Equal(["Br", "Bf", "Bv", "Bl", "Hr", "Hf", "Hv", "Qr"], listed.SiemensStyle);
        KernelCatalogue c = KernelCatalogue.For(Unit);
        Assert.Equal("generic-ct-64@1", c.Unit);
        Assert.Equal(FbpKernel.All, c.GenericKernels);
        Assert.Equal(listed.SiemensStyle, c.SiemensStyleFamilies.Select(f => f.Family));
        // the listed families are exactly the modelled ones
        Assert.Equal(SiemensStyleKernels.OfferedFamilies().Select(f => f.Family).Order(), listed.SiemensStyle.Order());
        string text = SimulatedUnitJson.Write(Unit);
        Assert.Equal(text, SimulatedUnitJson.Write(SimulatedUnitJson.Read(text)));
    }

    [Theory]
    [InlineData("Standard", "Standard")]
    [InlineData("bone", "Bone")]
    [InlineData("Br40f", "Br40f-style")]
    [InlineData("Br40f-style", "Br40f-style")]
    [InlineData("Hr56", "Hr56-style")]
    [InlineData("B30f", "Br38f-style")]
    public void Names_resolve_to_the_kernel_a_request_takes(string name, string stored)
    {
        IReconKernel k = KernelCatalogue.For(Unit).Resolve(name);
        Assert.Equal(stored, k.Name);
        Assert.True(KernelCatalogue.For(Unit).Offers(k));
    }

    [Theory]
    [InlineData("Hc40", "not modelled yet")]
    [InlineData("Tr20f", "topogram")]
    [InlineData("Xr40", "position 1")]
    public void Kernels_olympus_cannot_make_are_refused_with_the_reason(string name, string reason)
    {
        Assert.Null(KernelCatalogue.For(Unit).TryResolve(name, out string? why));
        Assert.Contains(reason, why, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => KernelCatalogue.For(Unit).Resolve(name));
    }

    [Fact]
    public void A_unit_offers_only_what_it_lists_and_a_unit_without_lists_offers_everything()
    {
        SimulatedUnitDefinition bodyOnly = WithKernels(new CtKernelFamilies(["Standard"], ["Br", "Bl"]));
        KernelCatalogue c = KernelCatalogue.For(bodyOnly);
        Assert.Null(c.TryResolve("Hr40", out string? why));
        Assert.Equal("Hr kernels are not offered on generic-ct-64@1; it offers Br, Bl.", why);
        Assert.Null(c.TryResolve("Bone", out why));
        Assert.Contains("not offered", why, StringComparison.Ordinal);
        Assert.NotNull(c.TryResolve("Bl60", out _));

        KernelCatalogue all = KernelCatalogue.For(WithKernels(null));
        Assert.Equal(FbpKernel.All, all.GenericKernels);
        Assert.Equal(SiemensStyleKernels.OfferedFamilies().Count, all.SiemensStyleFamilies.Count);
        Assert.DoesNotContain("\"kernels\"", SimulatedUnitJson.Write(WithKernels(null)));
    }

    [Fact]
    public void Lists_naming_unknown_kernels_or_repeating_one_are_invalid()
    {
        Assert.Throws<InvalidDataException>(() => KernelCatalogue.For(WithKernels(new CtKernelFamilies(["Sharp"], ["Br"]))));
        Assert.Throws<InvalidDataException>(() => KernelCatalogue.For(WithKernels(new CtKernelFamilies([], ["Hc"]))));
        Assert.Throws<InvalidDataException>(() => WithKernels(new CtKernelFamilies(["Bone", "bone"], [])).Validate());
        Assert.Throws<InvalidDataException>(() => WithKernels(new CtKernelFamilies([], [])).Validate());
    }
}
