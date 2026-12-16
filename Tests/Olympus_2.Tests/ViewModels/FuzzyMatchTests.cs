using Olympus_2.Controls;
using Olympus_2.Models;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The command bar's matching (<see cref="FuzzyMatch"/>): letters in order, word starts and runs first, aliases, no noise.</summary>
public sealed class FuzzyMatchTests
{
    private const string Title = "Open Settings";

    private static int Score(string query, string title) => FuzzyMatch.Match(query, title)!.Score;

    [Theory]
    [InlineData("open settings")]
    [InlineData("settings")]
    [InlineData("SETTINGS open")]
    [InlineData("opset")]
    [InlineData("os")]
    [InlineData("stngs")]
    [InlineData("  ")]
    public void Letters_in_order_match(string query) => Assert.NotNull(FuzzyMatch.Match(query, Title));

    [Theory]
    [InlineData("settingz")]
    [InlineData("tesop")]
    [InlineData("open dosimetry")]
    [InlineData("pns")]          // starts inside a word and is not one run
    [InlineData("open settings and more letters")]
    public void Other_letters_do_not(string query) => Assert.Null(FuzzyMatch.Match(query, Title));

    [Fact]
    public void The_matched_letters_are_the_word_starts_and_runs()
    {
        Assert.Equal([0, 1, 5, 6, 7], FuzzyMatch.Match("opset", Title)!.Positions);
        Assert.Equal([5, 6, 7], FuzzyMatch.Match("set", Title)!.Positions);
        Assert.Equal([7, 8], FuzzyMatch.Match("tt", Title)!.Positions);   // a run inside a word
        Assert.Equal([("Open ", false), ("Set", true), ("tings", false)], MatchedText.Parts(Title, [5, 6, 7]));
    }

    [Fact]
    public void Word_starts_and_runs_score_higher_than_scattered_letters()
    {
        Assert.True(Score("sim", "Open Sim Med") > Score("sim", "Open Site Map"));
        Assert.True(Score("set", "Open Settings") > Score("set", "Open Site Tools"));
        Assert.True(Score("ops", "Open Settings") > Score("ops", "Open Dosimetry Papers"));
    }

    [Fact]
    public void An_alias_word_matches_from_its_start_and_below_the_same_word_in_a_title()
    {
        var alias = FuzzyMatch.Match("pref", Title, ["go to show preferences"])!;
        Assert.Empty(alias.Positions);
        Assert.True(alias.Score < Score("pref", "Open Preferences"));
        Assert.NotNull(FuzzyMatch.Match("go to settings", Title, ["go to show"]));
        Assert.Null(FuzzyMatch.Match("ferences", Title, ["preferences"]));
    }
}
