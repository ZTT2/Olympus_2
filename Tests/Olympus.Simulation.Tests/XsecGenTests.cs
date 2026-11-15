using Olympus.Simulation.Reference;
using Olympus.Tools.XsecGen;

namespace Olympus.Simulation.Tests;

/// <summary>Step 2.4a: the cross-section generator (tools/XsecGen) on a 3-element fixture (H, O, Pb) of raw XCOM 3.1 and NISTIR 5632 files.</summary>
public class XsecGenTests
{
    private static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
    private static readonly int[] FixtureZ = [1, 8, 82];

    /// <summary>XCOM.f's barns/atom to cm²/g factor numerator (Avogadro in 10^24/mol).</summary>
    private const double XcomAvogadro = 0.60221367;

    private static (byte[] Bytes, string Sha) Generate(string date, StringWriter? log = null)
    {
        string dir = Directory.CreateTempSubdirectory("xsecgen-").FullName;
        try
        {
            string output = Path.Combine(dir, "xcom.bin");
            var options = new GeneratorOptions(Path.Combine(Fixtures, "xcom"), Path.Combine(Fixtures, "muen"), output, date, FixtureZ);
            string sha = TableGenerator.Run(options, log ?? new StringWriter());
            Assert.Equal(sha + "\n", File.ReadAllText(output + ".sha256"));
            return (File.ReadAllBytes(output), sha);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Two_runs_give_identical_bytes()
    {
        var first = Generate("2026-11-14");
        var second = Generate("2026-11-14");
        Assert.Equal(first.Bytes, second.Bytes);
        Assert.Equal(first.Sha, second.Sha);
    }

    [Fact]
    public void The_date_is_an_argument_and_does_not_change_the_payload()
    {
        var a = Generate("2026-11-14");
        var b = Generate("2027-01-02");
        Assert.NotEqual(a.Bytes, b.Bytes);
        Assert.Equal(a.Sha, b.Sha);
        Assert.Equal("2027-01-02", CrossSectionTables.Read(new MemoryStream(b.Bytes)).GenerationDate);
    }

    [Fact]
    public void Logging_goes_to_the_injected_writer()
    {
        var log = new StringWriter();
        Generate("2026-11-14", log);
        Assert.Contains("Z= 82", log.ToString(), StringComparison.Ordinal);
        Assert.Contains("Wrote 3 elements", log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Generated_tables_reproduce_xcom_nodes()
    {
        var tables = CrossSectionTables.Read(new MemoryStream(Generate("2026-11-14").Bytes));
        Assert.Equal(FixtureZ, tables.AtomicNumbers);
        var pb = tables.Element(82);
        Assert.Equal(207.2, pb.AtomicWeight, 6);
        // MDATX3.082 at 1.0E+05 eV: coherent 73.20, incoherent 34.04, photoelectric 1802 barns/atom.
        double toMass = XcomAvogadro / 207.2;
        Assert.Equal(1802.0 * toMass, pb.MuOverRho(100.0, PhotonProcess.Photoelectric), 1e-5 * 1802.0 * toMass);
        Assert.Equal(73.20 * toMass, pb.MuOverRho(100.0, PhotonProcess.Coherent), 1e-5 * 73.20 * toMass);
        Assert.Equal(34.04 * toMass, pb.MuOverRho(100.0, PhotonProcess.Incoherent), 1e-5 * 34.04 * toMass);
        // XCOM web output for Pb at 0.1 MeV, total with coherent: 5.549 cm²/g (4 significant figures).
        Assert.Equal(5.549, pb.Total(100.0), 0.0005);
        // H at 60 keV: (1.280e-3 + 0.5444 + 9.455e-6) b x 0.60221367 / 1.00794 = 0.32603 cm²/g.
        Assert.Equal(0.326033, tables.Element(1).Total(60.0), 2e-6);
    }

    [Fact]
    public void Generated_tables_carry_mu_en_where_nist_has_it()
    {
        var tables = CrossSectionTables.Read(new MemoryStream(Generate("2026-11-14").Bytes));
        var pb = tables.Element(82);
        Assert.True(pb.HasMuEn);
        Assert.Equal(SourceId.NistXrayMassCoefElements, pb.MuEnSource);
        // z82.html: 1.00000E-01 MeV mu_en/rho 1.976; K edge 8.80045E-02 MeV: 1.482 below, 2.160 above.
        Assert.Equal(1.976, pb.MuEnOverRho(100.0), 1e-6);
        Assert.Equal(2.160, pb.MuEnOverRho(88.0045), 1e-6);
        Assert.Equal(1.482, pb.MuEnOverRho(88.0045 - 1e-9), 1e-5);
    }

    [Fact]
    public void Mu_en_parser_reads_every_fixture_row_and_fails_loudly_when_rows_stop_matching()
    {
        string pb = File.ReadAllText(Path.Combine(Fixtures, "muen", "z82.html"));
        var (energy, muEn) = MuEnTable.Parse(pb, "z82.html", TableGenerator.MaxKeV);
        Assert.Equal(47, energy.Length); // rows of the Pb fixture up to 1 MeV, edge rows included
        Assert.Equal(energy.Length, muEn.Length);
        Assert.Equal(25, MuEnTable.Parse(File.ReadAllText(Path.Combine(Fixtures, "muen", "z01.html")), "z01.html", TableGenerator.MaxKeV).EnergyKeV.Length);
        // A page whose rows no longer match the row pattern (here: a comma as the decimal separator) must not yield a silently thinner table.
        string broken = pb.Replace(".", ",", StringComparison.Ordinal);
        var ex = Assert.Throws<InvalidDataException>(() => MuEnTable.Parse(broken, "z82.html", TableGenerator.MaxKeV));
        Assert.Contains("table rows parsed", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Spline_passes_through_its_nodes_and_handles_both_grid_directions()
    {
        double[] x = [0.0, 1.0, 2.5, 4.0, 7.0];
        double[] f = [1.0, -2.0, 0.5, 3.0, 2.0];
        var up = new XcomEvaluator.Spline(x, f);
        var down = new XcomEvaluator.Spline(x.Reverse().ToArray(), f.Reverse().ToArray());
        for (int i = 0; i < x.Length; i++)
        {
            Assert.Equal(f[i], up.Evaluate(x[i]), 12);
            Assert.Equal(f[i], down.Evaluate(x[i]), 12);
        }
        Assert.Equal(up.Evaluate(3.3), down.Evaluate(3.3), 12);
        Assert.Equal(2.0, XcomEvaluator.Blin(1.5, [1.0, 2.0], [1.0, 3.0]), 12);
    }

    [Fact]
    public void Parser_ignores_a_dos_end_of_file_mark()
    {
        string text = File.ReadAllText(Path.Combine(Fixtures, "xcom", "MDATX3.001"));
        var plain = XcomElementFile.Parse(text, "MDATX3.001");
        var marked = XcomElementFile.Parse(text + "\u001A", "MDATX3.001");
        Assert.Equal(plain.Coherent, marked.Coherent);
    }

    [Fact]
    public void Atomic_weights_parse_all_100_elements()
    {
        double[] weights = AtomicWeights.Parse(File.ReadAllText(Path.Combine(Fixtures, "xcom", "ATWTS.DAT")));
        Assert.Equal(100, weights.Length);
        Assert.Equal(1.00794, weights[0]);
        Assert.Equal(15.9994, weights[7]);
        Assert.Equal(207.2, weights[81]);
    }

    [Fact]
    public void Bad_arguments_are_reported_on_the_error_writer()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        int code = Cli.Run(["--xcom", Fixtures, "--date", "14/11/2026", "--out", Path.Combine(Path.GetTempPath(), "never.bin")], output, error);
        Assert.Equal(1, code);
        Assert.Contains("yyyy-MM-dd", error.ToString(), StringComparison.Ordinal);
    }
}
