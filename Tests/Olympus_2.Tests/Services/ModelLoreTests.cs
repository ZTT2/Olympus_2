using System.Net;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Assistant;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Services;

/// <summary>Model lore (B4.18): the counts come from the rules; Claude may only reword and never changes a number.</summary>
[Collection(FakeClaude.Collection)]
public class ModelLoreTests
{
    private static readonly DateTime Install = new(2015, 1, 1);

    private static ResultPoint R(int unit, int year, string status, string test = "Head Coil SNR") =>
        new(unit, unit * 100 + year, new DateTime(2015 + year, 6, 1), test.Replace(' ', '_'), test, null, null, 1, "", 1, status, null, null);

    private static List<LoreUnit> Units(int n) => Enumerable.Range(1, n).Select(i => new LoreUnit(i, Install)).ToList();

    [Fact]
    public void Four_of_eleven_units_failing_only_after_year_six_reads_as_an_age_line()
    {
        var results = new List<ResultPoint>();
        for (var u = 1; u <= 11; u++)
        {
            results.Add(R(u, 2, TestStatus.Pass));                                  // every unit passed in year 2
            results.Add(R(u, 7, u <= 4 ? TestStatus.Fail : TestStatus.Pass));      // four failed in year 7
        }
        var line = Assert.Single(ModelLore.Build(Units(11), results));
        Assert.Equal(4, line.Failed);
        Assert.Equal(11, line.Tested);
        Assert.Equal(7, line.AfterYear);
        Assert.Equal("4 of 11 units failed Head Coil SNR after year 7 (none of the 11 tested earlier).", line.Text);
        Assert.Equal(["4", "11", "7", "11"], line.Numbers);
        Assert.True(ModelLore.KeepsFacts(line, line.Text));
    }

    [Fact]
    public void Without_earlier_clean_results_the_line_has_no_age_and_a_unit_counts_once()
    {
        var results = new List<ResultPoint>();
        for (var u = 1; u <= 5; u++)
        {
            results.Add(R(u, 1, u <= 2 ? TestStatus.Fail : TestStatus.Pass));
            results.Add(R(u, 3, u <= 2 ? TestStatus.Fail : TestStatus.Pass));   // a second failure on the same unit
        }
        var line = Assert.Single(ModelLore.Build(Units(5), results));
        Assert.Null(line.AfterYear);
        Assert.Equal("2 of 5 units failed Head Coil SNR.", line.Text);
    }

    [Fact]
    public void One_unlucky_unit_or_too_few_units_is_not_lore_and_recorded_results_are_ignored()
    {
        Assert.Empty(ModelLore.Build(Units(6), Enumerable.Range(1, 6).Select(u => R(u, 5, u == 1 ? TestStatus.Fail : TestStatus.Pass))));
        Assert.Empty(ModelLore.Build(Units(2), Enumerable.Range(1, 2).Select(u => R(u, 5, TestStatus.Fail))));
        Assert.Empty(ModelLore.Build(Units(5), Enumerable.Range(1, 5).Select(u => R(u, 5, TestStatus.Recorded))));
    }

    [Fact]
    public void The_most_telling_lines_come_first_and_at_most_three_are_kept()
    {
        var results = new List<ResultPoint>();
        for (var t = 0; t < 5; t++)
            for (var u = 1; u <= 4; u++)
                results.Add(R(u, 0, u <= t % 4 + 1 && u >= 1 && t > 0 ? TestStatus.Fail : TestStatus.Pass, "Test " + t));
        var lines = ModelLore.Build(Units(4), results);
        Assert.True(lines.Count <= ModelLore.MaxLines);
        Assert.Equal(lines.OrderByDescending(l => (double)l.Failed / l.Tested).Select(l => l.TestName), lines.Select(l => l.TestName));
    }

    [Fact]
    public void Age_is_whole_years_and_unknown_without_a_start_date()
    {
        Assert.Equal(6, ModelLore.AgeOf(new DateTime(2015, 6, 2), new DateTime(2021, 6, 2)));
        Assert.Equal(5, ModelLore.AgeOf(new DateTime(2015, 6, 2), new DateTime(2021, 6, 1)));
        Assert.Null(ModelLore.AgeOf(null, DateTime.Today));
        Assert.Null(ModelLore.AgeOf(DateTime.Today.AddDays(1), DateTime.Today));
    }

    [Fact]
    public void A_rewording_must_keep_exactly_the_numbers()
    {
        var rules = new LoreLine("Head Coil SNR", 4, 11, 6, "4 of 11 units failed Head Coil SNR after year 6 (none of the 9 tested earlier).", 9);
        Assert.True(ModelLore.KeepsFacts(rules, "4 of 11 units failed Head Coil SNR from year 6 on; the 9 tested earlier never did."));
        Assert.False(ModelLore.KeepsFacts(rules, "Roughly 5 of 11 units failed Head Coil SNR after year 6 (none of the 9 tested earlier)."));
        Assert.False(ModelLore.KeepsFacts(rules, "Most units failed Head Coil SNR late in life."));
    }

    [Fact]
    public void A_rewording_must_keep_the_order_the_test_name_the_failures_and_one_sentence()
    {
        var line = new LoreLine("X", 4, 11, null, "4 of 11 units failed X.");
        Assert.True(ModelLore.KeepsFacts(line, "4 of the 11 units tested failed X."));
        Assert.False(ModelLore.KeepsFacts(line, "11 of 4 units passed X."));       // swapped numbers and turned round
        Assert.False(ModelLore.KeepsFacts(line, "11 of 4 units failed X."));       // swapped numbers
        Assert.False(ModelLore.KeepsFacts(line, "4 of 11 units passed X."));       // turned round
        Assert.False(ModelLore.KeepsFacts(line, "4 of 11 units failed the x test."));   // the name changed
        Assert.False(ModelLore.KeepsFacts(line, "4 of 11 units failed X. Replace the coil."));   // advice added
        var digits = new LoreLine("CTDI 32 cm", 2, 5, null, "2 of 5 units failed CTDI 32 cm.");
        Assert.True(ModelLore.KeepsFacts(digits, "On 2 of 5 units, CTDI 32 cm failed."));
        Assert.Equal(["2", "5"], digits.Numbers);
    }

    [Fact]
    public async Task Claude_rewords_only_the_lines_and_a_changed_number_keeps_the_rules_line()
    {
        ModelLoreReader.Forget();
        LoreLine[] lines =
        [
            new("Head Coil SNR", 4, 11, 6, "4 of 11 units failed Head Coil SNR after year 6 (none of the 2 tested earlier).", 2),
            new("Gradient Linearity", 2, 5, null, "2 of 5 units failed Gradient Linearity.")
        ];
        var handler = new FakeClaude.Handler(HttpStatusCode.OK,
            FakeClaude.Answer("""["4 of 11 units failed Head Coil SNR from year 6 on, none of the 2 tested earlier.", "Gradient Linearity failed on 3 of 5 units."]"""));
        await FakeClaude.With(true, handler, async () =>
        {
            var (words, reworded) = await ModelLoreReader.RewordAsync(lines);
            Assert.True(reworded);
            Assert.Equal("4 of 11 units failed Head Coil SNR from year 6 on, none of the 2 tested earlier.", words[0]);
            Assert.Equal(lines[1].Text, words[1]);   // the invented 3 is refused
            Assert.Single(handler.Bodies);
            Assert.DoesNotContain("North Clinic", handler.Bodies[0]);
            await ModelLoreReader.RewordAsync(lines);   // kept for the session: no second call
            Assert.Single(handler.Bodies);
        });
    }

    [Fact]
    public async Task Without_a_key_or_when_the_call_fails_or_the_answer_is_wrong_the_rules_lines_stay()
    {
        ModelLoreReader.Forget();
        LoreLine[] lines = [new("Head Coil SNR", 4, 11, null, "4 of 11 units failed Head Coil SNR.")];
        await FakeClaude.With(false, new FakeClaude.Handler(HttpStatusCode.OK, FakeClaude.Answer("""["x"]""")), async () =>
            Assert.False((await ModelLoreReader.RewordAsync(lines)).Reworded));
        await FakeClaude.With(true, null, async () =>
        {
            var (words, reworded) = await ModelLoreReader.RewordAsync(lines);
            Assert.False(reworded);
            Assert.Equal(lines.Select(l => l.Text), words);
        });
        await FakeClaude.With(true, new FakeClaude.Handler(HttpStatusCode.OK, FakeClaude.Answer("""["a","b"]""")), async () =>
            Assert.False((await ModelLoreReader.RewordAsync(lines)).Reworded));
    }
}
