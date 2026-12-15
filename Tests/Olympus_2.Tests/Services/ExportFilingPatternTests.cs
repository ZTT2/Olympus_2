using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Olympus_2.Services;
using Xunit;

namespace Olympus_2.Tests.Services;

public class ExportFilingPatternTests
{
    private static readonly DateTime Day = new(2026, 12, 15);
    private static readonly ExportContext Ctx = new("Mercy Health", "Mercy North", "GE CT", "CT Dose", Day);

    [Fact]
    public void Tokens_fill_folder_and_name()
    {
        var path = ExportNaming.Build(Path.GetFullPath("base"), "{Client}/{Site}/{Year}", "{Site}_{Unit}_{Test}_{Date}", Ctx, Day, ".pdf", "x", _ => false);
        Assert.Equal(Path.GetFullPath(Path.Combine("base", "Mercy Health", "Mercy North", "2026", "Mercy North_GE CT_CT Dose_2026-12-15.pdf")), path);
    }

    [Theory]
    [InlineData("..\\..\\evil")]
    [InlineData("../../evil")]
    [InlineData("a/b\\c")]
    public void A_token_value_cannot_add_a_folder_or_climb_out(string value)
    {
        var root = Path.GetFullPath("base");
        var path = ExportNaming.Build(root, "{Site}", "{Test}", new ExportContext(Site: value, Test: value), Day, ".csv", "x", _ => false)!;
        Assert.StartsWith(root, path);
        Assert.Equal(root, Path.GetDirectoryName(Path.GetDirectoryName(path)));   // one folder level, no escape
        Assert.DoesNotContain("..", path.Substring(root.Length));
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("nul")]
    [InlineData("LPT1")]
    public void Reserved_windows_names_are_changed(string name) => Assert.NotEqual(name, ExportNaming.CleanPart(name).ToUpperInvariant());

    [Fact]
    public void Unsafe_characters_and_length_are_handled()
    {
        Assert.Equal("a_b_c", ExportNaming.CleanPart("a:b*c"));
        Assert.True(ExportNaming.CleanPart(new string('x', 500)).Length <= 80);
        var path = ExportNaming.Build(Path.GetFullPath("base"), "", new string('y', 400), Ctx, Day, ".pdf", "x", _ => false)!;
        Assert.True(Path.GetFileName(path).Length <= 120);
    }

    [Fact]
    public void A_taken_name_gets_a_number_and_nothing_is_overwritten()
    {
        var taken = new HashSet<string>();
        var first = ExportNaming.Build(Path.GetFullPath("b"), "", "{Site}", Ctx, Day, ".pdf", "x", taken.Contains)!;
        taken.Add(first);
        var second = ExportNaming.Build(Path.GetFullPath("b"), "", "{Site}", Ctx, Day, ".pdf", "x", taken.Contains)!;
        taken.Add(second);
        var third = ExportNaming.Build(Path.GetFullPath("b"), "", "{Site}", Ctx, Day, ".pdf", "x", taken.Contains)!;
        Assert.EndsWith("Mercy North.pdf", first);
        Assert.EndsWith("Mercy North (2).pdf", second);
        Assert.EndsWith("Mercy North (3).pdf", third);
    }

    [Fact]
    public void Without_a_subject_the_usual_name_is_kept_and_blank_tokens_leave_no_gaps()
    {
        var plain = ExportNaming.Build(Path.GetFullPath("b"), "{Client}/{Site}/{Year}", ExportNaming.DefaultFilePattern, new ExportContext(), Day, ".csv", "Audit trail", _ => false)!;
        Assert.Equal(Path.GetFullPath(Path.Combine("b", "2026", "Audit trail.csv")), plain);
        var partial = ExportNaming.Build(Path.GetFullPath("b"), "", ExportNaming.DefaultFilePattern, new ExportContext(Site: "S1", Date: Day), Day, ".pdf", "x", _ => false)!;
        Assert.Equal("S1_2026-12-15.pdf", Path.GetFileName(partial));
    }

    [Fact]
    public void Blank_base_folder_means_off_and_unknown_tokens_are_found()
    {
        Assert.Null(ExportNaming.Build(" ", "", "{Site}", Ctx, Day, ".pdf", "x", _ => false));
        Assert.Equal(new[] { "Size" }, ExportNaming.UnknownTokens("{Site}_{Size}_{site}"));
        Assert.Contains("Mercy North", ExportNaming.Example("D:\\Exports", ExportNaming.DefaultFolderPattern, ExportNaming.DefaultFilePattern, Day));
    }

    [Fact]
    public async Task Filing_writes_without_a_dialog_only_for_pdf_csv_and_zip_and_never_overwrites()
    {
        var dir = Path.Combine(Path.GetTempPath(), "olympus-export-" + Guid.NewGuid().ToString("N"));
        var before = ExportFiling.Current;
        try
        {
            ExportFiling.Current = () => new ExportOptions { BaseFolder = dir };
            ExportFiling.ShiftHeld = () => false;
            Assert.Null(ExportFiling.Plan("scenario.json", Ctx));
            var a = await ExportFiling.TryFileAsync("r.pdf", Ctx, new byte[] { 1 });
            var b = await ExportFiling.TryFileAsync("r.pdf", Ctx, new byte[] { 2 });
            Assert.NotEqual(a, b);
            Assert.Equal(new byte[] { 1 }, await File.ReadAllBytesAsync(a!, TestContext.Current.CancellationToken));
            ExportFiling.ShiftHeld = () => true;
            Assert.Null(ExportFiling.Plan("r.pdf", Ctx));
            ExportFiling.ShiftHeld = () => false;
            ExportFiling.Current = () => new ExportOptions();
            Assert.Null(ExportFiling.Plan("r.pdf", Ctx));
        }
        finally
        {
            ExportFiling.Current = before;
            ExportFiling.ShiftHeld = () => false;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task An_unreachable_base_folder_falls_back_to_Save_As_and_says_why()
    {
        // A file where the base folder should be: the folder can never be made (like a drive that is gone).
        var blocker = Path.Combine(Path.GetTempPath(), "olympus-blocker-" + Guid.NewGuid().ToString("N"));
        await File.WriteAllTextAsync(blocker, "x", TestContext.Current.CancellationToken);
        var before = ExportFiling.Current;
        var notes = new List<string>();
        var noticeBefore = ExportFiling.UnreachableNotice;
        try
        {
            ExportFiling.Current = () => new ExportOptions { BaseFolder = Path.Combine(blocker, "Reports") };
            ExportFiling.ShiftHeld = () => false;
            ExportFiling.UnreachableNotice = notes.Add;
            Assert.Null(await ExportFiling.TryFileAsync("r.pdf", Ctx, new byte[] { 1 }));
            Assert.Null(ExportFiling.PlanFor("r.pdf", Ctx));
            Assert.Equal(2, notes.Count);
            Assert.Equal($"Olympus could not reach {Path.Combine(blocker, "Reports")}, so choose a place.", notes[0]);
        }
        finally
        {
            ExportFiling.Current = before;
            ExportFiling.UnreachableNotice = noticeBefore;
            File.Delete(blocker);
        }
    }
}
