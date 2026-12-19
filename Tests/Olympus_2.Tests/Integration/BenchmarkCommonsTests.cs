using System.Net;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>The benchmark commons (B3.34): off by default, never sends while off, and sends only the anonymised shape.</summary>
public class BenchmarkCommonsTests
{
    /// <summary>Counts every request; answers 200 with an empty benchmark list.</summary>
    private sealed class CountingHandler : HttpMessageHandler
    {
        public int Requests;
        public string? LastBody;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Requests);
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"tests\":[]}", System.Text.Encoding.UTF8, "application/json") };
        }
    }

    private static readonly CommonsSettings On = new(true, "https://commons.example.org", "key-0123456789");

    private static FleetResult Result(int unit, string test, double value, int year, string make = "GE HealthCare", string model = "Revolution") =>
        new(unit, "CT", make, model, "1.0", 2019, test, "CTDI", null, value, 2, "mGy", "Pass", new DateTime(year, 3, 1));

    [Fact]
    public async Task Nothing_is_sent_or_read_while_the_switch_is_off()
    {
        var handler = new CountingHandler();
        var client = new BenchmarkCommonsClient(handler);
        var built = false;
        foreach (var settings in new[] { CommonsSettings.Off, On with { Enabled = false }, On with { Key = null }, On with { Address = "http://commons.example.org" } })
        {
            var sent = await client.SendAsync(settings, () => { built = true; return [new CommonsGroup("ct", "ge", "x", "t", "", 2025, [1])]; }, TestContext.Current.CancellationToken);
            Assert.Equal(CommonsOutcome.Off, sent.Outcome);
            var read = await client.ReadAsync(settings, "CT", "GE", "X", TestContext.Current.CancellationToken);
            Assert.Equal(CommonsOutcome.Off, read.Outcome);
        }

        Assert.Equal(0, handler.Requests);
        Assert.False(built);   // the results are not even read
    }

    [Fact]
    public async Task The_switch_is_off_by_default_and_the_settings_page_sends_nothing()
    {
        using var seed = new ClientSiteSeed();
        Assert.False(FleetCommons.Read().Enabled);
        var handler = new CountingHandler();
        var vm = new BenchmarkCommonsSettingsViewModel(new BenchmarkCommonsClient(handler));
        vm.Load();
        await vm.SendNowCommand.ExecuteAsync(null);
        Assert.Equal(0, handler.Requests);
        Assert.Null(FleetCommons.LastSent());
    }

    [Fact]
    public void Only_an_administrator_turns_it_on()
    {
        using var seed = new ClientSiteSeed();
        using (var connection = Db.Open())   // the test database has no AppSettings table (SyncStore adds its Uid)
        {
            Db.Execute(connection, AppSettings.TableSql);
            Db.Execute(connection, "ALTER TABLE AppSettings ADD COLUMN Uid TEXT");
        }

        var physicist = seed.AddAccount("pat", AccessLevels.Physicist);
        seed.As(physicist);
        Assert.Throws<UnauthorizedAccessException>(() => FleetCommons.Save(On));
        Assert.False(FleetCommons.Read().Enabled);
        seed.As(seed.Admin);
        FleetCommons.Save(On);
        Assert.True(FleetCommons.Read().CanSend);
    }

    private static readonly Dictionary<int, (string Make, string Model)> Linked = new() { [7] = ("GE HealthCare", "Revolution"), [9] = ("GE HealthCare", "Revolution") };

    [Fact]
    public async Task When_on_it_sends_only_models_tests_the_year_and_values()
    {
        var handler = new CountingHandler();
        var groups = FleetCommons.Groups([Result(7, "CTDI", 10, 2025), Result(7, "ctdi", 12, 2025), Result(9, "ctdi", 20.04, 2025), Result(9, "ctdi", 30, 2026),
            Result(11, "ctdi", 99, 2025)], Linked, 2025);
        var sent = await new BenchmarkCommonsClient(handler).SendAsync(On, () => groups, TestContext.Current.CancellationToken);
        Assert.Equal(CommonsOutcome.Sent, sent.Outcome);
        Assert.Equal(1, handler.Requests);
        var body = handler.LastBody!;
        Assert.Contains("\"year\":2025", body);
        Assert.Contains("[11,20]", body);                   // one value per unit, 3 significant figures, sorted: no unit code
        Assert.DoesNotContain("99", body);                  // unit 11 is not linked to a reference model
        Assert.DoesNotContain("2026", body);                // this year is not a full year
        Assert.DoesNotContain("unitId", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("practice", body, StringComparison.OrdinalIgnoreCase);   // the key in the header names the practice
        Assert.DoesNotContain("1.0", body);                  // software version stays home
        Assert.Contains("\"resultUnit\":\"mgy\"", body);
    }

    [Fact]
    public void Groups_are_by_reference_model_test_result_unit_and_year_without_units()
    {
        var linked = new Dictionary<int, (string Make, string Model)>(Linked) { [3] = ("GE  healthcare", "Revolution"), [4] = ("GE HealthCare", "Other") };
        var groups = FleetCommons.Groups([Result(7, "ctdi", 10, 2025), Result(3, "CTDI", 14, 2025), Result(4, "ctdi", 9, 2025)], linked, 2025);
        Assert.Equal(2, groups.Count);
        Assert.Equal([10.0, 14.0], groups.Single(g => g.Model == "revolution").Values);
    }

    [Fact]
    public void A_unit_is_placed_in_the_commons_year_with_its_direction()
    {
        var deciles = BenchmarkCommons.Deciles(Enumerable.Range(0, 101).Select(i => (double)i));
        var places = CommonsPlaces.For(
            [
                new CommonsUnitTest("ctdi", "CTDI", "mgy", new Dictionary<int, double> { [2025] = 25, [2024] = 90 }, false),
                new CommonsUnitTest("noise", "Noise", "hu", new Dictionary<int, double> { [2025] = 1 }, null),
                new CommonsUnitTest("mtf", "MTF", "", new Dictionary<int, double> { [2023] = 1 }, true),
                new CommonsUnitTest("other", "Other", "", new Dictionary<int, double> { [2025] = 1 }, null)
            ],
            new CommonsBenchmarks([new CommonsBenchmark("ctdi", "mgy", true, 2025, 40, 6, deciles), new CommonsBenchmark("CTDI", "mGy", true, 2025, 40, 6, deciles),
                new CommonsBenchmark("noise", "hu", false), new CommonsBenchmark("mtf", "", true, 2025, 12, 5, deciles)]));
        Assert.Equal("Higher than about 25 % of 40 units at 6 practices (yours included), 2025 · lower is better", places[0].Text);
        Assert.Equal("Not enough data in the commons yet.", places[1].Text);
        Assert.Equal("This unit has no result in 2025 to compare.", places[2].Text);
        Assert.Equal("No data in the commons for this test yet.", places[3].Text);
        Assert.Empty(CommonsPlaces.For([], new CommonsBenchmarks(null)));
    }
}
