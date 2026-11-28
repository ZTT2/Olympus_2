using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Tools.IrStrengthCal;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9c: the strength-table generator's command line (tools/IrStrengthCal): its errors and the re-fit mode on the built-in table.
/// The generator's full run on a small grid (byte-identical at any thread count) is the explicit
/// <see cref="IrStrengthCalibrationPhysicsTests.The_generator_writes_byte_identical_tables_at_any_thread_count"/>.
/// </summary>
public class IrStrengthCalTests
{
    [Fact]
    public void Bad_arguments_print_the_usage_and_fail()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        Assert.Equal(1, Cli.Run(["--threads", "2"], output, error));
        Assert.Contains("Missing --out", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("Usage:", error.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, Cli.Run(["--out"], output, error));
        Assert.Equal(1, Cli.Run(["--out", "x.json", "--threads", "-1"], output, error));
        Assert.Equal(1, Cli.Run(["--out", "x.json", "--profile", "iterative"], output, error));
        Assert.Contains("Unknown --profile 'iterative'", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_thread_count_too_large_for_an_int_prints_the_usage_and_fails()
    {
        var error = new StringWriter();
        Assert.Equal(1, Cli.Run(["--out", "x.json", "--threads", "99999999999"], new StringWriter(), error));
        Assert.Contains("IrStrengthCal:", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("Usage:", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_profile_and_merge_options_select_the_admire_style_calibration()
    {
        (GeneratorOptions admire, _) = Cli.ParseArgs(["--out", "a.json", "--profile", "admire", "--merge", "in.json"]);
        Assert.Equal((IrProfile.AdmireStyle, "in.json"), (admire.Profile, admire.MergeWith));
        (GeneratorOptions safire, _) = Cli.ParseArgs(["--out", "a.json"]);
        Assert.Equal((IrProfile.SafireStyle, (string?)null), (safire.Profile, safire.MergeWith));
        Assert.Equal(ProfileSpec.Admire, ProfileSpec.For(IrProfile.AdmireStyle));
        Assert.Equal([0.90, 0.80, 0.70, 0.58, 0.47], ProfileSpec.Admire.Targets);
    }

    [Fact]
    public void The_refit_mode_rewrites_the_built_in_table_unchanged_and_logs_to_the_injected_writer()
    {
        string dir = Directory.CreateTempSubdirectory("irstrengthcal-").FullName;
        try
        {
            string input = Path.Combine(dir, "in.json"), output = Path.Combine(dir, "out.json");
            File.WriteAllText(input, SimulationJson.Write(IrStrengthTable.BuiltIn));
            var log = new StringWriter();
            Assert.Equal(0, Cli.Run(["--refit", input, "--out", output], log, new StringWriter()));
            Assert.Equal(File.ReadAllText(input), File.ReadAllText(output));
            Assert.Contains("Leave-one-out regular", log.ToString(), StringComparison.Ordinal);
            Assert.Contains("Not fitted:", log.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
