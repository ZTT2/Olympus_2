using System.Text.Json;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.7a: Siemens-style kernel names and the resolution index. The fixture <c>Fixtures/kernel-names.json</c> pins the decode line of
/// the user's ten names, other current-scheme names, older names with their mapped kernel (iterative letters through their FBP twins) and
/// the position where each bad name fails; index → ρ50 reproduces Siemens' VB20 table at its entries and the addendum's §2.2 values
/// within 0.5 %.
/// </summary>
public class KernelNameTests
{
    private const double RelativeTolerance = 0.005;

    private static readonly string[] UsersNames = ["Br38f", "Br40f", "Bl57s", "Bl60f", "Hr38s", "Hr40f", "Hr56f", "Hr60f", "Hp38s", "Tr20f"];

    private static JsonDocument Fixture() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "kernel-names.json")));

    private static string? Text(JsonElement e, string property) => e.GetProperty(property).ValueKind == JsonValueKind.Null ? null : e.GetProperty(property).GetString();

    [Fact]
    public void Fixture_names_give_their_pinned_kernel_and_decode_line()
    {
        using JsonDocument fixture = Fixture();
        var failures = new List<string>();
        int count = 0;
        foreach (JsonElement e in fixture.RootElement.GetProperty("names").EnumerateArray())
        {
            count++;
            string name = e.GetProperty("name").GetString()!;
            ParsedKernelName p = KernelName.Parse(name);
            string[] decode = e.GetProperty("decode").EnumerateArray().Select(l => l.GetString()!).ToArray();
            if (p.Error is { } err) { failures.Add($"{name}: error at {err.Position}: {err.Message}"); continue; }
            if (p.Kernel?.Text != Text(e, "kernel")) failures.Add($"{name}: kernel {p.Kernel?.Text ?? "none"}, expected {Text(e, "kernel") ?? "none"}");
            if ((p.Older is not null) != e.GetProperty("older").GetBoolean()) failures.Add($"{name}: older-name flag {p.Older is not null}");
            if (!p.DecodeLines.SequenceEqual(decode)) failures.Add($"{name}: decode [{string.Join(" | ", p.DecodeLines)}], expected [{string.Join(" | ", decode)}]");
            if (p.Warning != Text(e, "warning")) failures.Add($"{name}: warning '{p.Warning}', expected '{Text(e, "warning")}'");
            if (p.NotOfferedReason != Text(e, "notOffered")) failures.Add($"{name}: not offered '{p.NotOfferedReason}', expected '{Text(e, "notOffered")}'");
        }
        Assert.True(count >= 30, $"only {count} fixture names");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void Bad_names_fail_at_their_pinned_position_with_a_message()
    {
        using JsonDocument fixture = Fixture();
        var failures = new List<string>();
        int count = 0;
        foreach (JsonElement e in fixture.RootElement.GetProperty("badNames").EnumerateArray())
        {
            count++;
            string name = e.GetProperty("name").GetString()!;
            int position = e.GetProperty("position").GetInt32();
            ParsedKernelName p = KernelName.Parse(name);
            if (p.Error is not { } err) failures.Add($"'{name}': parsed as {p.Kernel?.Text ?? p.Older?.Text}");
            else if (err.Position != position) failures.Add($"'{name}': fails at {err.Position} ({err.Message}), expected {position}");
            else if (string.IsNullOrWhiteSpace(err.Message) || p.DecodeLines.Single() != err.Message) failures.Add($"'{name}': no message as decode line");
            Assert.False(p.IsOffered);
        }
        Assert.True(count >= 10, $"only {count} bad names");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void The_users_ten_names_parse_and_all_but_Hp38s_and_Tr20f_are_offered()
    {
        using JsonDocument fixture = Fixture();
        string[] pinned = fixture.RootElement.GetProperty("names").EnumerateArray().Select(e => e.GetProperty("name").GetString()!).ToArray();
        foreach (string name in UsersNames)
        {
            Assert.Contains(name, pinned);
            ParsedKernelName p = KernelName.Parse(name);
            Assert.True(p.IsValid, name);
            Assert.Equal(name, p.Kernel!.Text);
            Assert.Equal(name is not ("Hp38s" or "Tr20f"), p.IsOffered);
        }
    }

    [Fact]
    public void Index_to_rho50_reproduces_the_VB20_table_at_its_entries()
    {
        ResolutionIndexTable t = SiemensStyleTable.BuiltIn.ResolutionTable;
        Assert.Equal(23, t.Index.Count);
        for (int k = 0; k < t.Index.Count; k++)
            AssertClose(t.Rho50LpPerCm[k], ResolutionIndex.NominalRho50LpPerCm(t.Index[k]), $"index {t.Index[k]}");
        Assert.Equal(4.0, ResolutionIndex.NominalRho50LpPerCm(40), 12); // "to achieve 4 lp/cm use index 40"
    }

    [Theory]
    [InlineData(32, 2.89)]
    [InlineData(36, 3.37)]
    [InlineData(38, 3.66)]
    [InlineData(40, 4.00)]
    [InlineData(44, 4.66)]
    [InlineData(48, 5.50)]
    [InlineData(56, 7.50)]
    [InlineData(60, 8.50)]
    [InlineData(64, 10.0)]
    [InlineData(69, 12.3)]
    public void Index_to_nominal_rho50_matches_the_addendum(int index, double rho50) =>
        AssertClose(rho50, ResolutionIndex.NominalRho50LpPerCm(index), $"nominal ρ50 at index {index}");

    [Theory]
    [InlineData("Br38", 3.31)]
    [InlineData("Br40", 3.57)]
    [InlineData("Br48", 4.63)]
    [InlineData("Br56", 5.93)]
    [InlineData("Br60", 6.50)]
    [InlineData("Br64", 7.40)]
    [InlineData("Br69", 8.68)]
    public void Target_rho50_is_eta_times_the_table_as_in_the_addendum(string name, double rho50) =>
        AssertClose(rho50, ResolutionIndex.TargetRho50LpPerCm(KernelName.Of(name)), $"target ρ50 of {name}");

    [Fact]
    public void Head_vascular_and_low_index_targets_follow_their_factors()
    {
        double br40 = ResolutionIndex.TargetRho50LpPerCm(KernelName.Of("Br40"));
        AssertClose(1.15 * br40, ResolutionIndex.TargetRho50LpPerCm(KernelName.Of("Bv40")), "Bv40 = 1.15 × Br40");
        Assert.Equal(br40, ResolutionIndex.TargetRho50LpPerCm(KernelName.Of("Qr40")), 12); // quantitative kernels use the body η
        // Head η falls more slowly: Hr60 aims higher than Br60, and both equal η_ref × table at index 38.
        Assert.True(ResolutionIndex.TargetRho50LpPerCm(KernelName.Of("Hr60")) > ResolutionIndex.TargetRho50LpPerCm(KernelName.Of("Br60")));
        Assert.Equal(ResolutionIndex.TargetRho50LpPerCm(KernelName.Of("Br38")), ResolutionIndex.TargetRho50LpPerCm(KernelName.Of("Hr38")), 12);
        // η never exceeds 1: far below index 38 the target is the table itself.
        Assert.Equal(1.0, ResolutionIndex.MeasuredFactor(SiemensKernelType.Body, 10));
        Assert.Equal(ResolutionIndex.NominalRho50LpPerCm(10), ResolutionIndex.TargetRho50LpPerCm(new KernelName(SiemensKernelType.Body, 'r', 10)), 12);
    }

    [Fact]
    public void The_built_in_table_loads_with_thirteen_older_names_that_map_to_offered_kernels()
    {
        SiemensStyleTable t = SiemensStyleTable.BuiltIn;
        Assert.Equal("siemens-style@1", t.KeyAtVersion);
        Assert.Equal(13, t.OlderNames.Count);
        Assert.All(t.OlderNames, m => Assert.True(KernelName.Parse(m.Current).IsOffered, m.Current));
        Assert.Equal("Br38", t.CurrentNameFor("B30"));
        Assert.Equal("Br56", t.CurrentNameFor("B60")); // mapped by measurement (DKFZ MTF10), see OlderKernelMappingTests
        Assert.Null(t.CurrentNameFor("B70"));
    }

    [Fact]
    public void Names_are_normalised_and_round_trip_through_their_text()
    {
        Assert.Equal("Br40f", KernelName.Of(" bR40F-Style ").Text);
        KernelName k = KernelName.Of("Hv36s");
        Assert.Equal((SiemensKernelType.Head, 'v', 36, (char?)'s', "Hv", "Hv36"), (k.Type, k.SubType, k.Index, k.ScanMode, k.Family, k.ShortName));
        Assert.Equal(k, KernelName.Of(k.Text));
        Assert.Equal("fast: no flying focal spot", KernelName.ScanModeMeaning('f'));
        Assert.Null(KernelName.ScanModeMeaning('x'));
    }

    [Fact]
    public void Of_and_the_constructor_refuse_bad_names_naming_the_problem()
    {
        var e = Assert.Throws<FormatException>(() => KernelName.Of("Bx40"));
        Assert.Contains("position 2", e.Message);
        Assert.Throws<FormatException>(() => KernelName.Of("B70f")); // older name without a mapping
        Assert.Throws<ArgumentOutOfRangeException>(() => new KernelName(SiemensKernelType.Quantitative, 'f', 40));
        Assert.Throws<ArgumentOutOfRangeException>(() => new KernelName(SiemensKernelType.Body, 'r', 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => new KernelName(SiemensKernelType.Body, 'r', 40, 'F'));
    }

    private static void AssertClose(double expected, double actual, string what) =>
        Assert.True(Math.Abs(actual - expected) <= RelativeTolerance * Math.Abs(expected), $"{what}: {actual:R}, expected {expected} ± 0.5 %");
}
