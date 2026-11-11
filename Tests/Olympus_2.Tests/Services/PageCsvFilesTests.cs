using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>The CSV export file names, the numbered suffixes and the disk write of input pages (P5b).</summary>
public sealed class PageCsvFilesTests : IDisposable
{
    // Each test writes into its own folder under the system temp path; Dispose removes it.
    private readonly string folder = Path.Combine(Path.GetTempPath(), "pagecsv-tests-" + Guid.NewGuid().ToString("N"));

    public PageCsvFilesTests() => Directory.CreateDirectory(folder);

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public void FileName_joins_test_page_and_table_with_dashes()
    {
        Assert.Equal("T1-P2-R3.csv", PageCsvFiles.FileName("T1", "P2", "R3"));
    }

    [Fact]
    public void CellsFileName_ends_with_cells_csv()
    {
        Assert.Equal("T1-P2-cells.csv", PageCsvFiles.CellsFileName("T1", "P2"));
    }

    [Fact]
    public void Unsafe_characters_in_ids_are_replaced()
    {
        Assert.Equal("a_b-p_1-t_.csv", PageCsvFiles.FileName("a/b", "p:1", "t?"));
    }

    [Fact]
    public void A_second_equal_name_gets_the_suffix_2_and_a_third_gets_3()
    {
        var names = PageCsvFiles.MakeUnique(new[] { "a.csv", "a.csv", "a.csv" });

        Assert.Equal(new[] { "a.csv", "a-2.csv", "a-3.csv" }, names);
    }

    [Fact]
    public void Names_that_differ_only_in_case_count_as_a_clash()
    {
        var names = PageCsvFiles.MakeUnique(new[] { "A.csv", "a.csv" });

        Assert.Equal(new[] { "A.csv", "a-2.csv" }, names);
    }

    [Fact]
    public void The_suffix_goes_before_the_extension()
    {
        var names = PageCsvFiles.MakeUnique(new[] { "x-y.csv", "x-y.csv" });

        Assert.Equal("x-y-2.csv", names[1]);
    }

    [Fact]
    public void WriteAll_writes_every_file_into_the_folder()
    {
        PageCsvFiles.WriteAll(folder, new[] { ("one.csv", new byte[] { 1 }), ("two.csv", new byte[] { 2, 3 }) }, replaceExisting: false);

        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(Path.Combine(folder, "one.csv")));
        Assert.Equal(new byte[] { 2, 3 }, File.ReadAllBytes(Path.Combine(folder, "two.csv")));
    }

    [Fact]
    public void WriteAll_returns_the_written_paths_in_order()
    {
        var written = PageCsvFiles.WriteAll(folder, new[] { ("one.csv", new byte[] { 1 }), ("two.csv", new byte[] { 2 }) }, replaceExisting: false);

        Assert.Equal(new[] { Path.Combine(folder, "one.csv"), Path.Combine(folder, "two.csv") }, written);
    }

    [Fact]
    public void Existing_lists_the_names_that_already_have_a_file()
    {
        File.WriteAllBytes(Path.Combine(folder, "a.csv"), new byte[] { 1 });

        var existing = PageCsvFiles.Existing(folder, new[] { "a.csv", "b.csv" });

        Assert.Equal(new[] { "a.csv" }, existing);
    }

    [Fact]
    public void Replace_overwrites_an_existing_file()
    {
        File.WriteAllBytes(Path.Combine(folder, "a.csv"), new byte[] { 1 });

        PageCsvFiles.WriteAll(folder, new[] { ("a.csv", new byte[] { 9, 9 }) }, replaceExisting: true);

        Assert.Equal(new byte[] { 9, 9 }, File.ReadAllBytes(Path.Combine(folder, "a.csv")));
    }

    [Fact]
    public void Keep_both_writes_a_numbered_copy_and_leaves_the_old_file_unchanged()
    {
        File.WriteAllBytes(Path.Combine(folder, "a.csv"), new byte[] { 1 });

        var written = PageCsvFiles.WriteAll(folder, new[] { ("a.csv", new byte[] { 9 }) }, replaceExisting: false);

        Assert.Equal(new[] { Path.Combine(folder, "a-2.csv") }, written);
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(Path.Combine(folder, "a.csv")));
        Assert.Equal(new byte[] { 9 }, File.ReadAllBytes(Path.Combine(folder, "a-2.csv")));
    }

    [Fact]
    public void Keep_both_skips_a_suffix_that_is_also_taken()
    {
        File.WriteAllBytes(Path.Combine(folder, "t.csv"), new byte[] { 1 });
        File.WriteAllBytes(Path.Combine(folder, "t-2.csv"), new byte[] { 2 });

        var written = PageCsvFiles.WriteAll(folder, new[] { ("t.csv", new byte[] { 9 }) }, replaceExisting: false);

        Assert.Equal(new[] { Path.Combine(folder, "t-3.csv") }, written);
    }
}
