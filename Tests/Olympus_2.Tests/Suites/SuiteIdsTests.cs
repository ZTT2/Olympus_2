using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
namespace Olympus_2.Tests.Suites;
public class SuiteIdsTests
{
    private static SuiteDefinition Draft(params (string Id, string[]? Previous)[] tests)
    {
        var d = new SuiteDefinition();
        foreach (var (id, previous) in tests) d.Tests.Add(new SuiteTest { Id = id, Name = id, PreviousIds = previous?.ToList() });
        return d;
    }

    [Fact]
    public void A_free_id_is_kept()
        => Assert.Equal("kvp", SuiteIds.FreeTestId("kvp", Draft(("other", null))));

    [Fact]
    public void A_taken_id_gets_digits_not_an_underscore()
    {
        var d = Draft(("kvp", null), ("kvp2", null));
        Assert.Equal("kvp3", SuiteIds.FreeTestId("kvp", d));
    }

    [Fact]
    public void A_previous_id_of_another_test_is_avoided()
    {
        var d = Draft(("kvp", null), ("renamed", new[] { "kvp2" }));
        Assert.Equal("kvp3", SuiteIds.FreeTestId("kvp", d));
    }

    [Fact]
    public void A_free_id_that_is_only_a_previous_id_is_refused()
        => Assert.Equal("old2", SuiteIds.FreeTestId("old", Draft(("renamed", new[] { "old" }))));

    [Fact]
    public void Case_is_ignored_in_current_and_previous_ids()
    {
        var d = Draft(("KVP", null), ("x", new[] { "Kvp2" }));
        Assert.Equal("kvp3", SuiteIds.FreeTestId("kvp", d));
    }

    [Fact]
    public void A_long_id_is_cut_so_the_digits_still_fit_in_forty_characters()
    {
        var longId = "a" + new string('b', 44);
        var cut = longId[..40];
        var d = Draft((cut, null));
        var free = SuiteIds.FreeTestId(longId, d);
        Assert.Equal(40, free.Length);
        Assert.EndsWith("2", free);
        d.Tests.Add(new SuiteTest { Id = free, Name = "n" });
        var next = SuiteIds.FreeTestId(longId, d);
        Assert.Equal(40, next.Length);
        Assert.EndsWith("3", next);
        Assert.NotEqual(free, next);
    }

    [Fact]
    public void Ten_collisions_on_a_forty_character_id_never_exceed_forty()
    {
        var d = new SuiteDefinition();
        var baseId = "a" + new string('b', 39);
        for (var i = 0; i < 12; i++) d.Tests.Add(new SuiteTest { Id = SuiteIds.FreeTestId(baseId, d), Name = "n" });
        Assert.Equal(12, d.Tests.Select(t => t.Id.ToLowerInvariant()).Distinct().Count());
        Assert.All(d.Tests, t => Assert.True(t.Id.Length <= 40));
    }

    [Theory]
    [InlineData("1abc", "test1abc")]
    [InlineData("Kvp", "kvp")]
    [InlineData("my_test-id", "mytestid")]
    [InlineData("", "test")]
    [InlineData("___", "test")]
    public void The_id_is_letters_and_digits_starting_with_a_lower_case_letter(string input, string expected)
        => Assert.Equal(expected, SuiteIds.FreeTestId(input, new SuiteDefinition()));

    [Fact]
    public void The_library_copy_avoids_another_tests_previous_id()
    {
        var test = new SuiteTest { Id = "cc", Name = "CC", Section = "A", Formula = "1" };
        var draft = Draft(("other", new[] { "cc" }));
        var copy = TestPageCopier.Copy(test, new List<SuitePage>(), draft);
        Assert.Equal("cc2", copy.Test.Id);
    }
}
