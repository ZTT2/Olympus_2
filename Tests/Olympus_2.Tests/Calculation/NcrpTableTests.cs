using Olympus_2.Data;

namespace Olympus_2.Tests.Calculation;

public class NcrpTableA1Tests
{
    private static readonly string[] Materials =
        { "Lead", "Concrete", "Gypsum Wallboard", "Steel", "Plate Glass", "Wood" };

    [Fact]
    public void Contains_all_146_transcribed_fits() => Assert.Equal(146, NcrpTableA1.Fits.Count);

    [Fact]
    public void Kvp_values_run_from_25_to_150()
    {
        Assert.Equal(25, NcrpTableA1.KvpValues.First());
        Assert.Equal(150, NcrpTableA1.KvpValues.Last());
        Assert.Equal(NcrpTableA1.KvpValues.OrderBy(k => k), NcrpTableA1.KvpValues);
    }

    [Theory]
    [InlineData(35, "Lead", 29.55, 164.7, 0.3948)]
    [InlineData(100, "Lead", 2.5, 15.28, 0.7557)]
    [InlineData(100, "Concrete", 0.03925, 0.08567, 0.4273)]
    [InlineData(80, "Lead", 4.04, 21.69, 0.7187)]
    [InlineData(150, "Wood", 0.00602, -0.001752, 1.483)]
    public void Spot_values_match_the_table(int kvp, string material, double a, double b, double g)
    {
        var fit = NcrpTableA1.Get(kvp, material);
        Assert.NotNull(fit);
        Assert.Equal(a, fit!.Value.Alpha, 9);
        Assert.Equal(b, fit.Value.Beta, 9);
        Assert.Equal(g, fit.Value.Gamma, 9);
    }

    [Fact]
    public void Alpha_falls_with_kvp_for_every_material()
    {
        foreach (var m in Materials)
        {
            // Mo-anode (25–35 kVp) and W-anode fits are separate series.
            foreach (var series in new[] { NcrpTableA1.KvpValues.Where(NcrpTableA1.IsMolybdenumAnode),
                         NcrpTableA1.KvpValues.Where(k => !NcrpTableA1.IsMolybdenumAnode(k)) })
            {
                var alphas = series.Select(k => NcrpTableA1.Get(k, m)).Where(f => f is not null)
                    .Select(f => f!.Value.Alpha).ToList();
                for (var i = 1; i < alphas.Count; i++)
                    Assert.True(alphas[i] < alphas[i - 1], $"{m}: α not decreasing");
            }
        }
    }

    [Fact]
    public void Gaps_and_unknown_inputs_return_null()
    {
        Assert.Null(NcrpTableA1.Get(40, "Lead"));      // table has no lead at 40/45 kVp
        Assert.NotNull(NcrpTableA1.Get(40, "Concrete"));
        Assert.Null(NcrpTableA1.Get(100, "Other"));
        Assert.Null(NcrpTableA1.Get(101, "Lead"));
        Assert.Null(NcrpTableA1.Get(100, null));
    }

    [Theory]
    [InlineData(25, true)]
    [InlineData(35, true)]
    [InlineData(40, false)]
    [InlineData(100, false)]
    public void Molybdenum_anode_range(int kvp, bool expected) => Assert.Equal(expected, NcrpTableA1.IsMolybdenumAnode(kvp));
}

public class NcrpTable45Tests
{
    [Theory]
    [InlineData("Rad Room (chest bucky)", 0.6, 2.3)]
    [InlineData("Rad Room (floor or other barriers)", 1.9, 5.2)]
    [InlineData("Rad Tube (R&F room)", 1.5, 5.9)]
    [InlineData("Chest Room", 0.22, 1.2)]
    public void Primary_kerma_per_patient(string distribution, double wNorm, double kp)
    {
        var row = NcrpTable45.Get(distribution);
        Assert.NotNull(row);
        Assert.Equal(wNorm, row!.WorkloadPerPatient);
        Assert.Equal(kp, row.PrimaryKerma);
    }

    [Theory]
    [InlineData("Rad Room (all barriers)")]
    [InlineData("Mammography Room")]
    [InlineData("Cardiac Angiography")]
    [InlineData(null)]
    public void Distributions_without_primary_values_return_null(string? distribution) =>
        Assert.Null(NcrpTable45.Get(distribution));

    [Fact]
    public void Lookup_ignores_case() => Assert.NotNull(NcrpTable45.Get("chest room"));
}

public class NcrpTable47Tests
{
    [Fact]
    public void Rad_room_all_barriers_row()
    {
        var row = NcrpTable47.Get("Rad Room (all barriers)")!;
        Assert.Equal(2.5, row.WorkloadPerPatient);
        Assert.Equal(1000, row.FieldArea);
        Assert.Equal(5.3e-4, row.Kerma(NcrpTable47.Leakage));
        Assert.Equal(3.4e-2, row.Kerma(NcrpTable47.SideScatter));
        Assert.Equal(3.4e-2, row.Kerma(NcrpTable47.LeakageSideScatter));
        Assert.Equal(4.8e-2, row.Kerma(NcrpTable47.ForwardBackscatter));
        Assert.Equal(4.9e-2, row.Kerma(NcrpTable47.LeakageForwardBackscatter));
        Assert.Null(row.Kerma("nonsense"));
    }

    [Fact]
    public void All_nine_distributions_are_present()
    {
        foreach (var d in new[]
                 {
                     "Rad Room (all barriers)", "Rad Room (chest bucky)", "Rad Room (floor or other barriers)",
                     "Fluoroscopy Tube (R&F room)", "Rad Tube (R&F room)", "Chest Room", "Mammography Room",
                     "Cardiac Angiography", "Peripheral Angiography"
                 })
            Assert.NotNull(NcrpTable47.Get(d));
    }

    [Fact]
    public void Totals_are_never_less_than_their_parts()
    {
        foreach (var d in new[] { "Rad Room (all barriers)", "Chest Room", "Cardiac Angiography", "Mammography Room" })
        {
            var r = NcrpTable47.Get(d)!;
            Assert.True(r.LeakageSideScatter >= r.SideScatter);
            Assert.True(r.LeakageForwardBackscatter >= r.ForwardBackscatter);
            Assert.True(r.ForwardBackscatter >= r.SideScatter);
        }
    }

    [Fact]
    public void Neuroangiography_uses_peripheral_angiography() =>
        Assert.Same(NcrpTable47.Get("Peripheral Angiography"), NcrpTable47.Get("Neuroangiography"));

    [Fact]
    public void Normalize_falls_back_to_the_conservative_default()
    {
        Assert.Equal(NcrpTable47.LeakageForwardBackscatter, NcrpTable47.DefaultComponent);
        Assert.Equal(NcrpTable47.DefaultComponent, NcrpTable47.Normalize(null));
        Assert.Equal(NcrpTable47.DefaultComponent, NcrpTable47.Normalize("bogus"));
        Assert.Equal(NcrpTable47.SideScatter, NcrpTable47.Normalize(NcrpTable47.SideScatter));
        Assert.Equal(5, NcrpTable47.Components.Length);
    }
}
