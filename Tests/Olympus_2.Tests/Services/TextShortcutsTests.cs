using System;
using System.Collections.Generic;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Services;

public sealed class TextShortcutsTests : IDisposable
{
    private readonly Func<IReadOnlyDictionary<string, string>> _personal = TextShortcuts.Personal;
    private readonly Func<IReadOnlyDictionary<string, string>> _practice = TextShortcuts.Practice;

    public TextShortcutsTests()
    {
        TextShortcuts.Personal = () => new Dictionary<string, string> { ["mine"] = "My own text.", ["nsf"] = "Personal nsf." };
        TextShortcuts.Practice = () => new Dictionary<string, string> { ["lab"] = "Practice lab text.", ["rt"] = "Practice retest." };
    }

    public void Dispose()
    {
        TextShortcuts.Personal = _personal;
        TextShortcuts.Practice = _practice;
    }

    [Fact]
    public void The_word_before_the_caret_is_found_only_at_a_word_start()
    {
        Assert.Equal((0, "nsf"), TextShortcuts.WordBefore(";nsf", 4));
        Assert.Equal((4, "rt"), TextShortcuts.WordBefore("abc ;rt", 7));
        Assert.Equal((4, "rt"), TextShortcuts.WordBefore("abc\n;rt", 7));
        Assert.Null(TextShortcuts.WordBefore("a;rt", 4));
        Assert.Null(TextShortcuts.WordBefore("hello ", 6));
        Assert.Null(TextShortcuts.WordBefore(";", 1));
    }

    [Fact]
    public void Personal_beats_practice_beats_the_starters()
    {
        Assert.Equal("Personal nsf.", TextShortcuts.Lookup("nsf"));
        Assert.Equal("Practice retest.", TextShortcuts.Lookup("rt"));
        Assert.Equal("Practice lab text.", TextShortcuts.Lookup("LAB"));
        Assert.Equal("No findings.", TextShortcuts.Lookup("nf"));
        Assert.Null(TextShortcuts.Lookup("zzz"));
    }

    [Fact]
    public void An_expansion_replaces_the_typed_word_and_an_unknown_word_does_nothing()
    {
        var x = TextShortcuts.TryExpand("Result: ;mine", 13)!;
        Assert.Equal(new ShortcutExpansion(8, 5, "mine", "My own text."), x);
        Assert.Null(TextShortcuts.TryExpand("Result: ;zzz", 12));
    }

    [Fact]
    public void Matches_list_the_words_that_start_with_what_is_typed()
    {
        Assert.Equal(["nf", "nsf"], System.Linq.Enumerable.Select(TextShortcuts.Matches("n"), m => m.Word));
        Assert.Empty(TextShortcuts.Matches("q"));
    }

    [Fact]
    public void The_settings_list_is_read_line_by_line_and_a_bad_line_is_named()
    {
        var ok = SettingsViewModel.ParseShortcuts(";abc Hello there\nxyz = Second\n\n", out var problem);
        Assert.Null(problem);
        Assert.Equal("Hello there", ok["abc"]);
        Assert.Equal("Second", ok["xyz"]);
        SettingsViewModel.ParseShortcuts(";abc", out problem);
        Assert.NotNull(problem);
        SettingsViewModel.ParseShortcuts(";a-b text", out problem);
        Assert.NotNull(problem);
    }

    [Fact]
    public void The_starters_include_the_two_named_phrases()
    {
        Assert.Equal("No significant findings; all tests within limits.", TextShortcuts.Starters["nsf"]);
        Assert.Equal("Retest after service.", TextShortcuts.Starters["rt"]);
    }
}
