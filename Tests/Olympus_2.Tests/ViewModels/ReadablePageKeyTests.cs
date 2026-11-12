using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Recorded page values that a version's pages do not use are shown in plain words, not as stored keys.</summary>
public class ReadablePageKeyTests
{
    [Theory]
    [InlineData("@page.table.value#1", "page › table › value (row 1)")]
    [InlineData("@page.cell", "page › cell")]
    [InlineData("page.table.col#12", "page › table › col (row 12)")]
    public void A_stored_key_reads_as_a_path(string key, string expected)
        => Assert.Equal(expected, TestEntryViewModel.ReadablePageKey(key));
}
