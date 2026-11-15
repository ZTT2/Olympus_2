using System.Globalization;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Tests;

/// <summary>Step 2.4b: the shipped XCOM tables (embedded xcom.bin), edge handling, and the two independent cross-checks.</summary>
public class CrossSectionTablesTests
{
    private static readonly CrossSectionTables Tables = CrossSectionTables.Load();

    [Fact]
    public void Shipped_tables_hold_z_1_to_100_and_match_their_sha256_file()
    {
        Assert.Equal(Enumerable.Range(1, 100), Tables.AtomicNumbers);
        Assert.Equal(SourceId.NistXcom, Tables.Source);
        Assert.Equal("2026-11-14", Tables.GenerationDate);
        string shaFile = Path.Combine(RepoRoot(), "Olympus.Simulation", "Resources", "xcom.bin.sha256");
        Assert.Equal(File.ReadAllText(shaFile).Trim(), Tables.PayloadSha256);
        foreach (int z in Tables.AtomicNumbers)
        {
            var e = Tables.Element(z);
            Assert.Equal(1.0, e.MinEnergyKeV);
            Assert.Equal(1000.0, e.MaxEnergyKeV);
            Assert.Equal(z <= 92, e.HasMuEn);
        }
    }

    [Theory]
    [InlineData(82, 88.0)]
    [InlineData(74, 69.5)]
    [InlineData(53, 33.2)]
    public void K_edge_is_where_expected_and_jumps_up(int z, double expectedKeV)
    {
        var el = Tables.Element(z);
        var k = Assert.Single(el.Edges, e => e.Shell == "K");
        Assert.Equal(expectedKeV, k.EnergyKeV, 0.06);
        double below = el.MuOverRho(k.EnergyKeV - 1e-9, PhotonProcess.Photoelectric);
        double at = el.MuOverRho(k.EnergyKeV, PhotonProcess.Photoelectric);
        Assert.True(at > 3.0 * below, $"Z={z}: photoelectric at the K edge {at} should jump well above the value just below it, {below}.");
        Assert.True(el.Total(k.EnergyKeV) > el.Total(k.EnergyKeV - 1e-9));
        // Scattering is continuous across the edge.
        Assert.Equal(el.MuOverRho(k.EnergyKeV - 1e-9, PhotonProcess.Incoherent), el.MuOverRho(k.EnergyKeV, PhotonProcess.Incoherent), 1e-6);
    }

    /// <summary>
    /// K-edge jump values (mu/rho with coherent, cm2/g) from NIST X-ray mass attenuation tables (NISTIR 5632, Hubbell and Seltzer),
    /// https://physics.nist.gov/PhysRefData/XrayMassCoef/ElemTab/z82.html (Pb: 8.80045E-02 MeV, 1.910 below, 7.683 above) and
    /// .../z74.html (W: 6.9525E-02 MeV, 2.552 below, 11.23 above; checked against NIST on 2026-11-15, it matches the value in the brief).
    /// </summary>
    [Theory]
    [InlineData(82, 88.0045, 1.910, 7.683)]
    [InlineData(74, 69.525, 2.552, 11.23)]
    public void K_edge_total_attenuation_matches_nist_below_and_above(int z, double edgeKeV, double nistBelow, double nistAbove)
    {
        const double Tolerance = 0.005;
        var el = Tables.Element(z);
        Assert.Equal(edgeKeV, Assert.Single(el.Edges, e => e.Shell == "K").EnergyKeV, 1e-4);
        Assert.Equal(nistBelow, el.Total(edgeKeV - 1e-9), nistBelow * Tolerance);
        Assert.Equal(nistAbove, el.Total(edgeKeV), nistAbove * Tolerance);
    }

    /// <summary>Water mu_en/rho at 100 keV: NISTIR 5632, https://physics.nist.gov/PhysRefData/XrayMassCoef/ComTab/water.html, 2.546E-02 cm2/g.</summary>
    [Fact]
    public void Water_mass_energy_absorption_at_100_keV_matches_nistir_5632()
    {
        double muEn = MaterialMixing.MassEnergyAbsorption(BuiltInMaterials.Water.MassFractions, 100.0, Tables);
        Assert.Equal(0.02546, muEn, 0.02546 * 0.01);
    }

    /// <summary>
    /// Between-grid check against the NIST XCOM web calculator (https://physics.nist.gov/PhysRefData/Xcom/html/xcom1.html, element mode,
    /// additional energy entered by hand, standard grid not included; retrieved 2026-11-15 by POST to /cgi-bin/Xcom/xcom3_1). Values are
    /// cm2/g to 4 significant figures: Sn 35 keV photoelectric 27.50 and total with coherent 28.15; Pb 70 keV total 3.384; W 55 keV total 4.645.
    /// XCOM interpolates between its grid points with log-log cubic splines, which tools/XsecGen ports, so the shipped tables agree closely.
    /// </summary>
    [Theory]
    [InlineData(50, 35.0, "photoelectric", 27.50)]
    [InlineData(50, 35.0, "total", 28.15)]
    [InlineData(82, 70.0, "total", 3.384)]
    [InlineData(74, 55.0, "total", 4.645)]
    public void Between_grid_energies_agree_with_the_xcom_web_calculator(int z, double kev, string quantity, double xcom)
    {
        var el = Tables.Element(z);
        double shipped = quantity == "total" ? el.Total(kev) : el.MuOverRho(kev, PhotonProcess.Photoelectric);
        Assert.True(Math.Abs(shipped / xcom - 1.0) <= 0.005, $"Z={z} {kev} keV {quantity}: shipped {shipped:G5} vs XCOM web {xcom} ({shipped / xcom - 1.0:P3}).");
    }

    [Fact]
    public void Interpolation_never_crosses_an_edge()
    {
        var pb = Tables.Element(82);
        double edge = pb.Edges.Single(e => e.Shell == "K").EnergyKeV;
        double justBelow = pb.MuOverRho(edge - 1e-9, PhotonProcess.Photoelectric);
        double slightlyBelow = pb.MuOverRho(edge - 0.5, PhotonProcess.Photoelectric);
        double slightlyAbove = pb.MuOverRho(edge + 0.5, PhotonProcess.Photoelectric);
        double at = pb.MuOverRho(edge, PhotonProcess.Photoelectric);
        // Below the edge the curve keeps falling towards the below-edge value; above it, it falls from the above-edge value.
        Assert.True(slightlyBelow > justBelow && slightlyBelow < 1.1 * justBelow);
        Assert.True(slightlyAbove < at && slightlyAbove > 0.9 * at);
    }

    [Fact]
    public void Energies_outside_the_table_throw_instead_of_extrapolating()
    {
        var water = Tables.Element(8);
        Assert.Throws<ArgumentOutOfRangeException>(() => water.Total(0.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => water.Total(1000.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => water.Total(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => Tables.Element(101));
        Assert.Throws<InvalidOperationException>(() => Tables.Element(93).MuEnOverRho(100.0));
    }

    [Fact]
    public void A_damaged_payload_fails_the_checksum_with_a_clear_message()
    {
        using var resource = typeof(CrossSectionTables).Assembly.GetManifestResourceStream(CrossSectionTables.ResourceName)!;
        using var copy = new MemoryStream();
        resource.CopyTo(copy);
        byte[] bytes = copy.ToArray();
        // The 32-byte SHA-256 follows the magic (4), version (2), count (4) and three length-prefixed strings.
        int shaOffset = 10;
        for (int s = 0; s < 3; s++) shaOffset += 1 + bytes[shaOffset];
        bytes[shaOffset] ^= 0xFF;
        var ex = Assert.Throws<InvalidDataException>(() => CrossSectionTables.Read(new MemoryStream(bytes)));
        Assert.Contains("SHA-256", ex.Message, StringComparison.Ordinal);
        Assert.Contains("XsecGen", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Element totals within 2 % of EPDL97 (ENDF/B-VII.1 photo-atomic, MF23/MT501), 9 elements x 8 energies, 20-150 keV.
    /// One point is a documented exception: Pb at 80 keV, 8 keV below its K edge, where EPDL97's coherent cross section includes
    /// anomalous scattering (89.5 b against XCOM's form-factor 105.9 b) and the totals differ by 2.07 %. That point is held to 2.5 %,
    /// and every point, it included, must agree within 2 % once coherent scattering is left out of both totals.
    /// </summary>
    [Fact]
    public void Element_totals_agree_with_epdl97_within_2_percent()
    {
        const double Tolerance = 0.02;
        const double AnomalousScatteringTolerance = 0.025;
        const double BarnCm2 = 1e-24;
        (int Z, double KeV)[] anomalousScatteringPoints = [(82, 80.0)];
        var failures = new List<string>();
        int rows = 0;
        foreach (string line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "epdl97-totals.csv")))
        {
            if (line.StartsWith('#') || line.StartsWith("Z,", StringComparison.Ordinal) || line.Length == 0) continue;
            string[] f = line.Split(',');
            int z = int.Parse(f[0], CultureInfo.InvariantCulture);
            double kev = double.Parse(f[2], CultureInfo.InvariantCulture);
            double epdlTotal = double.Parse(f[3], CultureInfo.InvariantCulture);
            double epdlCoherent = double.Parse(f[4], CultureInfo.InvariantCulture);
            var el = Tables.Element(z);
            double toBarns = el.AtomicWeight / (MaterialMixing.AvogadroPerMol * BarnCm2);
            double xcomTotal = el.Total(kev) * toBarns;
            double xcomCoherent = el.MuOverRho(kev, PhotonProcess.Coherent) * toBarns;
            double rel = xcomTotal / epdlTotal - 1.0;
            double relWithoutCoherent = (xcomTotal - xcomCoherent) / (epdlTotal - epdlCoherent) - 1.0;
            double limit = anomalousScatteringPoints.Contains((z, kev)) ? AnomalousScatteringTolerance : Tolerance;
            rows++;
            if (Math.Abs(rel) > limit)
                failures.Add($"Z={z} {kev} keV: XCOM {xcomTotal:G5} b vs EPDL97 {epdlTotal:G5} b ({rel:P2})");
            if (Math.Abs(relWithoutCoherent) > Tolerance)
                failures.Add($"Z={z} {kev} keV without coherent: XCOM {xcomTotal - xcomCoherent:G5} b vs EPDL97 {epdlTotal - epdlCoherent:G5} b ({relWithoutCoherent:P2})");
        }
        Assert.Equal(72, rows);
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>
    /// Water mu/rho (with coherent) against the Radiological Health Handbook, US Public Health Service, January 1970, printed p. 138
    /// (PDF p. 146), H2O column, mass attenuation coefficients "with coherent"; source NSRDS-NBS 29 (Hubbell 1969); 3 significant
    /// figures, read from a scanned page. Within 3 % at 30-150 keV and 6 % at 20 keV: the wider 20 keV band is because these are 1969
    /// data (the modern XCOM value, 0.8096 cm2/g, differs from the Handbook's 0.775 by 4.5 % at 20 keV; 30 keV and above agree within 3 %).
    /// </summary>
    [Theory]
    [InlineData(20.0, 0.775, 0.06)]
    [InlineData(30.0, 0.370, 0.03)]
    [InlineData(40.0, 0.267, 0.03)]
    [InlineData(50.0, 0.227, 0.03)]
    [InlineData(60.0, 0.206, 0.03)]
    [InlineData(80.0, 0.184, 0.03)]
    [InlineData(100.0, 0.171, 0.03)]
    [InlineData(150.0, 0.151, 0.03)]
    public void Water_agrees_with_the_radiological_health_handbook(double kev, double handbook, double tolerance)
    {
        double mu = MaterialMixing.MassAttenuation(BuiltInMaterials.Water.MassFractions, kev, Tables);
        Assert.True(Math.Abs(mu / handbook - 1.0) <= tolerance, $"{kev} keV: {mu:G4} cm²/g vs Handbook {handbook} ({mu / handbook - 1.0:P2}).");
    }

    [Fact]
    public void Every_source_id_has_a_citation()
    {
        foreach (SourceId id in Enum.GetValues<SourceId>())
            Assert.False(string.IsNullOrWhiteSpace(Sources.Get(id).Citation));
        Assert.False(Sources.Get(SourceId.Epdl97).Shipped);
        Assert.False(Sources.Get(SourceId.RadiologicalHealthHandbook1970).Shipped);
        Assert.True(Sources.Get(SourceId.NistXcom).Shipped);
    }

    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Olympus_2.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Olympus_2.sln not found above the test output folder.");
    }
}
