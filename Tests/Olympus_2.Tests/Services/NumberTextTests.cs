using System.Globalization;
using Olympus_2.Models;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Services;

/// <summary>WP-07: the typed and stored number readers in <see cref="NumberText"/>.</summary>
public class NumberTextTests
{
    private static readonly string[] Cultures = ["en-US", "de-DE", "fr-FR", "de-CH", "sv-SE"];

    /// <summary>The reader every stored reference value and stored dose input used before WP-07.</summary>
    private static double? Today(string? text) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var v) ||
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : null;

    private static IEnumerable<string> Corpus()
    {
        // Every text of up to five characters from digits, ",", ".", "-", " " and "E".
        var alphabet = "015,.-E ".ToCharArray();
        var texts = new List<string> { "" };
        for (var length = 1; length <= 5; length++)
            texts.AddRange(texts.Where(t => t.Length == length - 1).SelectMany(t => alphabet.Select(c => t + c)).ToList());
        foreach (var t in texts) yield return t;

        // Up to four characters adding "+", the U+2212 minus, a no-break space, a narrow no-break space, "∞" and "NaN".
        var wider = new[] { "0", "1", "5", ",", ".", "-", "+", "\u2212", "\u00A0", "\u202F", "∞", "NaN", "'", "’" };
        IEnumerable<string> level = [""];
        for (var length = 1; length <= 4; length++)
        {
            level = level.SelectMany(t => wider.Select(w => t + w)).ToList();
            foreach (var t in level) yield return t;
        }

        // Numbers as each culture writes them.
        double[] values = [0, 0.5, -0.5, 7.5, 0.125, 1, 1000, 12500, 125000, 1234.5678, 1.5e-3, 3.75e8];
        string[] formats = ["G", "R", "N0", "N2", "N4", "0.###", "#,0.00", "E2", "F1"];
        foreach (var culture in Cultures)
            foreach (var value in values)
                foreach (var format in formats)
                    yield return value.ToString(format, CultureInfo.GetCultureInfo(culture));
        foreach (var t in new[] { "7,5", "-0,5", ",5", "7,", "1,5E-3", "0,125", "1,000", "12,500", "125,000", "1,0000", "0,12", "1.000",
                     "12.500", "70, 80, 100", "70,80,100", "0.6,1.2", "7; 5", "1234,5", "+0,5", " 7,5 " })
            yield return t;
    }

    /// <summary>
    /// The acceptance test of WP-07: nothing that is stored and reads as a value today reads as a different value
    /// afterwards, on the computer that wrote it (stored numbers and stored number lists).
    /// </summary>
    [Fact]
    public void Nothing_stored_that_reads_today_reads_differently_on_the_computer_that_wrote_it()
    {
        var corpus = Corpus().Distinct().ToList();
        Assert.True(corpus.Count > 60000);
        foreach (var culture in Cultures)
        {
            using var _ = TestCulture.Use(culture);
            foreach (var text in corpus)
            {
                if (Today(text) is { } today)
                    Assert.True(NumberText.ParseStored(text) is { } now && (now.Equals(today)), $"{culture} \"{text}\": {today} became {NumberText.ParseStored(text)}");
                else if (NumberText.ParseStored(text) is not null)
                    Assert.Matches(@"^\s*[+-]?[0-9]+,[0-9]+\s*$", text);

                var oldList = text.Split(new[] { ';', '\n', '\r', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(Today).Where(v => v is { } d && double.IsFinite(d)).Select(v => v!.Value);
                Assert.Equal(oldList, ReferenceModelSchema.NumbersOf(text));
            }
        }
    }

    [Theory]
    [InlineData("7,5", 7.5)]
    [InlineData("-0,5", -0.5)]
    [InlineData("0,12", 0.12)]
    [InlineData("0,1250", 0.125)]
    [InlineData("1,0000", 1.0)]
    [InlineData("1234,500", 1234.5)]
    public void On_an_English_computer_a_stored_decimal_comma_now_reads(string text, double expected)
    {
        using var _ = TestCulture.Use("en-US");
        Assert.Equal(expected, NumberText.ParseStored(text));
    }

    [Theory]
    [InlineData("1,000")]
    [InlineData("12,500")]
    [InlineData("125,000")]
    [InlineData("0,125")]
    [InlineData("1,5E-3")]
    [InlineData(",5")]
    [InlineData("7,")]
    [InlineData("70,80,100")]
    public void On_an_English_computer_a_possible_thousands_form_stays_no_value(string text)
    {
        using var _ = TestCulture.Use("en-US");
        Assert.Null(NumberText.ParseStored(text));
    }

    [Theory]
    [InlineData("en-US", "1,000", 1000.0, true)]
    [InlineData("de-DE", "1,000", 1.0, true)]
    [InlineData("de-DE", "1.000", 1000.0, true)]
    [InlineData("en-US", "0,125", 0.125, false)]
    [InlineData("en-US", "1.234,5", 1234.5, false)]
    [InlineData("de-DE", "7,5", 7.5, false)]
    public void Typed_text_reads_in_either_decimal_mark(string culture, string text, double expected, bool ambiguous)
    {
        var typed = NumberText.ParseTyped(text, CultureInfo.GetCultureInfo(culture));
        Assert.Equal(expected, typed.Value);
        Assert.Equal(ambiguous, typed.Ambiguous);
    }

    [Theory]
    [InlineData("de-DE", "7.5", "7,5")]
    [InlineData("de-DE", "0.60", "0,60")]
    [InlineData("de-DE", "1,5", "1,5")]
    [InlineData("de-DE", "abc", "abc")]
    [InlineData("de-DE", "1E-3", "1E-3")]
    [InlineData("en-US", "7.5", "7.5")]
    [InlineData("en-US", "7,5", "7,5")]
    public void Display_swaps_the_decimal_mark_in_the_text(string culture, string stored, string shown) =>
        Assert.Equal(shown, NumberText.ForDisplay(stored, CultureInfo.GetCultureInfo(culture)));

    [Fact]
    public void A_typed_list_splits_on_a_comma_only_where_it_is_not_the_decimal_mark()
    {
        Assert.Equal(new[] { "7", "5" }, NumberText.SplitTypedList("7,5", CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal(new[] { "7,5", "8", "9" }, NumberText.SplitTypedList("7,5; 8\n9", CultureInfo.GetCultureInfo("de-DE")));
    }

    [Theory]
    [InlineData("7,5", true)]
    [InlineData("-0,5", true)]
    [InlineData("1,000", true)]
    [InlineData("7, 5", false)]
    [InlineData("7,5,6", false)]
    [InlineData("0.6,1.2", false)]
    [InlineData("7; 5", false)]
    public void A_stored_list_of_one_comma_between_digits_is_ambiguous(string text, bool ambiguous) =>
        Assert.Equal(ambiguous, NumberText.IsAmbiguousList(text));

    [Theory]
    [InlineData("0,6 / 1,2", true)]
    [InlineData("0.6 / 1,2", true)]
    [InlineData("0,3", true)]
    [InlineData("0.6 / 1.2", false)]
    [InlineData("0.6, 1.2", false)]
    [InlineData("0.3,0.6", false)]
    [InlineData("1, 2", false)]
    public void Focal_spot_text_with_a_decimal_comma_is_not_upgraded(string text, bool ambiguous) =>
        Assert.Equal(ambiguous, NumberText.IsAmbiguousFocalSpots(text));
}
