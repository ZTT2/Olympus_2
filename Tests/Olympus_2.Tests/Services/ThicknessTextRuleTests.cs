using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>
/// The thickness-text rule (A15-02, D124): a unit must be followed by a non-letter or by "pb" / "lead"; lead equivalence
/// comes only from that group; trailing text holding another number is rejected; a letter after the number that starts
/// no unit makes the text unreadable, never a bare number in mm.
/// </summary>
public class ThicknessTextRuleTests
{
    /// <summary>What the parser gave before the rule (characterised against it first), for every ParserTests row and the new rows.</summary>
    public static TheoryData<string, double, bool> OldReadings => new()
    {
        { "1.5", 1.5, false },
        { "1.5 mm", 1.5, false },
        { "2mm", 2, false },
        { "15 cm", 150, false },
        { "1/16 in", 1.5875, false },
        { "1/32\"", 0.79375, false },
        { "1 1/2\"", 38.1, false },
        { "6 inch", 152.4, false },
        { "6 in concrete", 152.4, false },
        { "0.8 mm Pb", 0.8, true },
        { "2mmPb", 2, true },
        { "1/16 in Pb", 1.5875, true },
        { "1 mm lead", 1, true },
        { "0,5 mm", 0.5, false },
        { "6 masonry", 6000, false },
        { "8 CMU", 80, false },
        { "1.5 metres", 1500, false },
        { "2 in gypsum, lead-lined door", 50.8, true },
        { "1.5 mm (Pb)", 1.5, true },
        { "1.5 mm ( lead )", 1.5, true },
        { "1.5mm[Pb]", 1.5, true },
        { "1.5 mm concrete Pb", 1.5, true },
        { "1.5 mm, Pb", 1.5, true },
    };

    [Theory]
    [MemberData(nameof(OldReadings))]
    public void The_legacy_parser_keeps_the_old_reading(string text, double mm, bool lead)
    {
        Assert.True(LegacyThicknessParser.TryParse(text, out var value, out var isLead));
        Assert.Equal(mm, value, 6);
        Assert.Equal(lead, isLead);
    }

    [Theory]
    [InlineData("6 masonry")]
    [InlineData("8 CMU")]
    [InlineData("1.5 metres")]
    public void A_letter_that_starts_no_unit_makes_the_text_unreadable(string text)
    {
        Assert.False(ThicknessParser.TryParse(text, out var mm, out var isLead, out var problem));
        Assert.Equal(0, mm);
        Assert.False(isLead);
        Assert.Equal($"can't read the unit in '{text}'", problem);
        Assert.False(ThicknessParser.TryParse(text, out _, out _));
    }

    [Fact]
    public void Lead_elsewhere_in_the_text_is_not_a_lead_equivalent()
    {
        Assert.True(ThicknessParser.TryParse("2 in gypsum, lead-lined door", out var mm, out var isLead));
        Assert.Equal(50.8, mm, 6);
        Assert.False(isLead);
    }

    [Theory]
    [InlineData("1.5 mm Pb + 2 mm")]
    [InlineData("6 in concrete, 2 layers")]
    public void Trailing_text_with_another_number_is_rejected(string text)
    {
        Assert.False(ThicknessParser.TryParse(text, out _, out _, out var problem));
        Assert.Equal($"more than one number in '{text}'", problem);
    }

    [Theory]
    [InlineData("1.5", 1.5, false)]
    [InlineData("1.5 Pb", 1.5, true)]
    [InlineData("1.5 m", 1500, false)]
    [InlineData("6 inches", 152.4, false)]
    [InlineData("2 mm (approx.)", 2, false)]
    [InlineData("1.5 mm (Pb)", 1.5, true)]
    [InlineData("1.5 mm ( lead )", 1.5, true)]
    [InlineData("1.5mm[Pb]", 1.5, true)]
    [InlineData("1.5 mm PbEq", 1.5, true)]
    [InlineData("1.5 mm Pbeq", 1.5, true)]
    [InlineData("1.5 mm Pb eq", 1.5, true)]
    [InlineData("1.5 mm Pb-eq", 1.5, true)]
    [InlineData("1.5 mm Pb eq.", 1.5, true)]
    [InlineData("1.5 mm Pb equivalent", 1.5, true)]
    [InlineData("1.5 mm lead eq", 1.5, true)]
    [InlineData("1.5 mm LEAD EQUIVALENT", 1.5, true)]
    [InlineData("1.5 mm (Pb eq)", 1.5, true)]
    [InlineData("1/2 in. Pb", 12.7, true)]
    [InlineData("6\u2033", 152.4, false)]
    [InlineData("6\u201D concrete", 152.4, false)]
    [InlineData("6\"", 152.4, false)]
    [InlineData("1,5 mm", 1.5, false)]
    public void Reads_a_unit_followed_by_a_non_letter_or_lead(string text, double mm, bool lead)
    {
        Assert.True(ThicknessParser.TryParse(text, out var value, out var isLead, out var problem));
        Assert.Null(problem);
        Assert.Equal(mm, value, 6);
        Assert.Equal(lead, isLead);
    }

    [Theory]
    [InlineData("1.5 mm concrete Pb")]
    [InlineData("1.5 mm, Pb")]
    [InlineData("1.5 mm concrete (lead)")]
    [InlineData("1.5 mm concrete PbEq")]
    [InlineData("1.5 mm gypsum, Pb-lined")]
    [InlineData("1.5 mm concrete PbE")]
    [InlineData("1.5 mm concrete pbx")]
    [InlineData("1.5 mm Pbe")]
    [InlineData("1.5 mm Pbx")]
    [InlineData("1.5 mm leadfoo")]
    [InlineData("15 mm leaded glass")]
    [InlineData("15 mm lead-lined plasterboard")]
    [InlineData("1 mm lead-lined")]
    [InlineData("6'")]
    [InlineData("6\u2032")]
    [InlineData("6 (in)")]
    [InlineData("6 - in")]
    [InlineData("6 (mm)")]
    [InlineData("6 concrete \"")]
    public void A_lead_word_apart_from_the_unit_is_ambiguous(string text)
    {
        Assert.False(ThicknessParser.TryParse(text, out _, out _, out var problem));
        Assert.Equal($"can't read the unit in '{text}'", problem);
    }

    [Fact]
    public void A_thousands_comma_is_unreadable()
    {
        Assert.False(ThicknessParser.TryParse("1,500 mm", out _, out _, out var problem));
        Assert.Equal("can't read the number in '1,500 mm'", problem);
    }

    [Theory]
    [InlineData("\u0661\u0665 mm")]
    [InlineData("\uFF11\uFF15 mm")]
    [InlineData("1\u0665 mm")]
    [InlineData("\u0661/\u0662 in")]
    public void Non_ascii_digits_are_unreadable_and_never_throw(string text)
    {
        Assert.False(ThicknessParser.TryParse(text, out _, out _, out var problem));
        Assert.NotNull(problem);
        var design = new Olympus_2.Models.ShieldingDesign
        {
            DesignID = 1, Status = "Approved", Barriers = [new Olympus_2.Models.ShieldingBarrier { Name = "N", Thickness = text }]
        };
        Assert.NotNull(ThicknessTextReview.ReviewDesign(design));   // the legacy reader throws on these; the review must not
    }

    [Fact]
    public void A_huge_number_is_unreadable() =>
        Assert.False(ThicknessParser.TryParse(new string('9', 400) + " mm", out _, out _));

    [Theory]
    [InlineData("thick")]
    [InlineData("1 5")]
    public void Other_unreadable_text_says_so(string text)
    {
        Assert.False(ThicknessParser.TryParse(text, out _, out _, out var problem));
        Assert.False(string.IsNullOrWhiteSpace(problem));
    }
}
