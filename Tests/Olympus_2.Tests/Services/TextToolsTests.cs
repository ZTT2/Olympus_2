using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Services;

/// <summary>WP-63: the shared small text helpers do exactly what the private copies did.</summary>
public class TextToolsTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("\t\r\n", null)]
    [InlineData(" ", null)]
    [InlineData("abc", "abc")]
    [InlineData("  abc  ", "abc")]
    [InlineData(" a  b ", "a  b")]
    [InlineData(" abc ", "abc")]
    public void NullIfBlank_trims_and_turns_blank_into_null(string? input, string? expected) =>
        Assert.Equal(expected, input.NullIfBlank());

    [Theory]
    [InlineData(null, "General")]
    [InlineData("", "General")]
    [InlineData("  ", "General")]
    [InlineData(" Physics ", "Physics")]
    [InlineData("Phys  ics", "Phys  ics")]
    public void TextOr_trims_and_falls_back_for_blank_text(string? input, string expected) =>
        Assert.Equal(expected, input.TextOr("General"));

    [Theory]
    [InlineData(0, "0 units")]
    [InlineData(1, "1 unit")]
    [InlineData(2, "2 units")]
    [InlineData(-1, "-1 units")]
    public void Plural_counts_the_word(int count, string expected) => Assert.Equal(expected, count.Plural("unit"));

    [Theory]
    [InlineData(1, "1 study")]
    [InlineData(0, "0 studies")]
    [InlineData(5, "5 studies")]
    public void Plural_takes_an_irregular_plural(int count, string expected) => Assert.Equal(expected, count.Plural("study", "studies"));

    [Theory]
    [InlineData(1, "report")]
    [InlineData(0, "reports")]
    [InlineData(3, "reports")]
    public void PluralWord_is_the_bare_word(int count, string expected) => Assert.Equal(expected, count.PluralWord("report"));

    [Fact]
    public void Plural_and_PluralWord_take_a_long_count_as_a_database_count_is()
    {
        Assert.Equal("1 row", 1L.Plural("row"));
        Assert.Equal("3000000000 rows", 3_000_000_000L.Plural("row"));
        Assert.Equal("rows", 0L.PluralWord("row"));
    }

    [Fact]
    public void Plural_formats_the_number_in_the_current_culture_as_the_inline_ternaries_did()
    {
        using var _ = TestCulture.Use("de-DE");
        Assert.Equal($"{-3} things", (-3).Plural("thing"));
        Assert.Equal("1234 things", 1234.Plural("thing"));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("  ", "")]
    [InlineData("  Siemens   Healthineers ", "siemens healthineers")]
    [InlineData("A\tB\r\nC", "a b c")]
    [InlineData("ÄÖ", "äö")]
    public void Norm_trims_collapses_white_space_and_lowers(string? input, string expected) => Assert.Equal(expected, input.Norm());

    [Fact]
    public void ContainsText_is_false_for_null_and_follows_the_comparison_it_is_given()
    {
        Assert.False(((string?)null).ContainsText("a"));
        Assert.True("Siemens Ysio".ContainsText("YSIO"));
        Assert.False("Siemens Ysio".ContainsText("YSIO", StringComparison.Ordinal));
        Assert.True("abc".ContainsText(""));
    }

    [Fact]
    public void Cleanup_deletes_a_folder_and_reports_whether_it_did()
    {
        var folder = Path.Combine(TestEnvironment.Root, $"wp63_{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(folder, "inner"));
        File.WriteAllText(Path.Combine(folder, "inner", "a.txt"), "x");

        Assert.True(Cleanup.TryDeleteFolder(folder, "the test folder"));
        Assert.False(Directory.Exists(folder));
        Assert.False(Cleanup.TryDeleteFolder(folder), "a folder that is already gone is not an error");
    }

    [Fact]
    public void Cleanup_keeps_a_non_empty_folder_when_asked_not_to_recurse_and_does_not_throw()
    {
        var folder = Path.Combine(TestEnvironment.Root, $"wp63_{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.txt"), "x");
        try
        {
            Assert.False(Cleanup.TryDeleteFolder(folder, recursive: false, log: false));
            Assert.True(Directory.Exists(folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Cleanup_deletes_a_file_and_a_missing_file_is_not_an_error()
    {
        var file = Path.Combine(TestEnvironment.Root, $"wp63_{Guid.NewGuid():N}.tmp");
        File.WriteAllText(file, "x");

        Assert.True(Cleanup.TryDeleteFile(file, "the test file"));
        Assert.False(File.Exists(file));
        Assert.True(Cleanup.TryDeleteFile(file), "File.Delete does not throw for a missing file");
    }

    [Fact]
    public void Cleanup_swallows_a_file_that_is_in_use()
    {
        if (!OperatingSystem.IsWindows()) return; // other systems let an open file be deleted
        var file = Path.Combine(TestEnvironment.Root, $"wp63_{Guid.NewGuid():N}.tmp");
        File.WriteAllText(file, "x");
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.False(Cleanup.TryDeleteFile(file, "the locked file", log: false));
        Assert.True(File.Exists(file));
        Assert.True(Cleanup.TryDeleteFile(file));
    }
}
