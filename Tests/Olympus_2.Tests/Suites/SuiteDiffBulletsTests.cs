using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Suites.Practice;
using Xunit;

namespace Olympus_2.Tests.Suites;

/// <summary>The release notes' bullets for a suite diff (<see cref="SuiteDiffBullets"/>).</summary>
public class SuiteDiffBulletsTests
{
    private static SuiteTest T(string id, string name, string formula = "1") => new() { Id = id, Name = name, Section = "General", Formula = formula };

    private static IReadOnlyList<string> Bullets(SuiteDefinition a, SuiteDefinition b) => SuiteDiffBullets.Build(SuiteDiff.Compare(a, b), a, b);

    [Fact]
    public void Names_with_commas_stay_readable() =>
        Assert.Equal("Integral uniformity, UFOV; Spatial resolution", SuiteDiffBullets.Names(new[] { "Integral uniformity, UFOV", "Spatial resolution" }));

    [Fact]
    public void No_changes_is_one_bullet()
    {
        var d = new SuiteDefinition { Tests = { T("a", "Alpha") } };
        Assert.Equal(new[] { SuiteDiffBullets.NoChanges }, Bullets(d, new SuiteDefinition { Tests = { T("a", "Alpha") } }));
    }

    [Fact]
    public void Tests_are_listed_by_name_with_what_changed()
    {
        var a = new SuiteDefinition { Tests = { T("a", "Alpha"), T("b", "Beta"), T("old", "Old name"), T("gone", "Gone test") }, GeneralNotes = { "x" } };
        var renamed = T("new", "New name");
        renamed.PreviousIds = new List<string> { "old" };
        var b = new SuiteDefinition { Tests = { T("a", "Alpha", "2"), T("b", "Beta"), renamed, T("c", "Gamma") }, GeneralNotes = { "y" } };
        b.Tests[0].Limits = new SuiteLimits { Max = "5" };

        var bullets = Bullets(a, b);

        Assert.Equal(new[]
        {
            "Tests added (1): Gamma",
            "Tests removed (1): Gone test",
            "Tests renamed (1): Old name → New name",
            "Tests changed (2): Alpha (formula, limits); New name (details)",
            "Suite details changed (general notes)"
        }, bullets);
    }

    [Fact]
    public void Long_lists_stop_after_six_names()
    {
        Assert.Equal("A; B; C; D; E; F", SuiteDiffBullets.Names(new[] { "A", "B", "C", "D", "E", "F" }));
        Assert.Equal("A; B; C; D; E; F and 2 more", SuiteDiffBullets.Names(new[] { "A", "B", "C", "D", "E", "F", "G", "H" }));
    }

    [Fact]
    public void Pages_are_named_and_layers_grouped_by_kind()
    {
        var a = new SuiteDefinition
        {
            Pages = { new SuitePage { Id = "keep", Name = "Kept page" }, new SuitePage { Id = "drop", Name = "Dropped page" } },
            Overrides = { new OverrideLayer { Make = "Acme", Note = "old" }, new OverrideLayer { Make = "Gone", Model = "X1" } }
        };
        var b = new SuiteDefinition
        {
            Pages = { new SuitePage { Id = "keep", Name = "Kept page renamed" }, new SuitePage { Id = "fresh", Name = "Fresh page" } },
            Overrides =
            {
                new OverrideLayer { Make = "Acme", Note = "new" },
                new OverrideLayer { Make = "GE", Model = "Alcyone", Ops = { new OverrideOp { Op = OverrideOp.AddPage, Page = new SuitePage { Id = "p1", Name = "P1" } },
                    new OverrideOp { Op = OverrideOp.AddPage, Page = new SuitePage { Id = "p2", Name = "P2" } } } }
            }
        };

        var bullets = Bullets(a, b);

        Assert.Equal(new[]
        {
            "Make/model versions added (1): GE / Alcyone",
            "Make/model versions removed (1): Gone / X1",
            "Make/model versions changed (1): Acme",
            "Input pages added (1): Fresh page",
            "Input pages removed (1): Dropped page",
            "Input pages changed (1): Kept page renamed",
            "Input page edits for makes/models (2): GE / Alcyone (2)"
        }, bullets);
    }

    /// <summary>The user's case: Imported protocols → Practice defaults for the gamma camera, a few short bullets instead of one line per page op.</summary>
    [Fact]
    public void The_imported_to_practice_gamma_camera_change_reads_as_a_few_short_bullets()
    {
        var older = LegacyProtocolMapper.Map(TestProtocolService.Default(Modalities.NMGammaCamera)!).Definition!;
        var newer = PracticeHarness.ReadSuite("nm", "nm-gamma-camera.olympus-suite.json");
        var diff = SuiteDiff.Compare(older, newer);

        var bullets = SuiteDiffBullets.Build(diff, older, newer);

        Assert.InRange(bullets.Count, 4, 10);
        Assert.All(bullets, b => Assert.True(b.Length <= 400, b));
        Assert.Contains(bullets, b => b.StartsWith($"Tests added ({diff.Added.Count}): ", StringComparison.Ordinal) && b.EndsWith($" and {diff.Added.Count - 6} more", StringComparison.Ordinal));
        Assert.Contains($"Input pages added (19): Intrinsic Uniformity & Artifact Evaluation; System Uniformity & Artifact Evaluation; Intrinsic Spatial Resolution; Extrinsic Spatial Resolution; Sensitivity; Energy Resolution and 13 more", bullets);
        Assert.Contains(bullets, b => b.StartsWith("Make/model versions added (", StringComparison.Ordinal) && b.Contains("GE / Alcyone", StringComparison.Ordinal));
        Assert.Single(bullets, b => b.StartsWith("Input page edits for makes/models (", StringComparison.Ordinal));
        Assert.DoesNotContain(bullets, b => b.Contains("intrinsicFlood", StringComparison.Ordinal) || b.Contains("layer ", StringComparison.Ordinal));
    }
}
