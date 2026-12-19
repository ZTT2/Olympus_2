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
            var sent = await client.SendAsync(settings, new string('a', 64), () => { built = true; return [new CommonsGroup("ct", "ge", "x", "t", 2026, [1])]; }, TestContext.Current.CancellationToken);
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

    [Fact]
    public async Task When_on_it_sends_only_models_tests_years_and_values()
    {
        var handler = new CountingHandler();
        var groups = FleetCommons.Groups([Result(7, "ctdi", 10, 2025), Result(7, "ctdi", 12, 2025), Result(9, "ctdi", 20, 2025), Result(9, "ctdi", 30, 2026)]);
        var sent = await new BenchmarkCommonsClient(handler).SendAsync(On, new string('b', 64), () => groups, TestContext.Current.CancellationToken);
        Assert.Equal(CommonsOutcome.Sent, sent.Outcome);
        Assert.Equal(1, handler.Requests);
        var body = handler.LastBody!;
        Assert.Contains("\"year\":2025", body);
        Assert.Contains("[11,20]", body);                   // each unit's yearly mean, sorted: no unit code
        Assert.DoesNotContain("\"7\"", body);
        Assert.DoesNotContain("unitId", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("month", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("2025-03", body);
        Assert.DoesNotContain("1.0", body);                  // software version stays home
        Assert.Contains("ge healthcare", body);
    }

    [Fact]
    public void Groups_are_by_model_test_and_year_without_units()
    {
        var groups = FleetCommons.Groups([Result(1, "ctdi", 10, 2025), Result(2, "ctdi", 14, 2025, make: "GE  healthcare"), Result(3, "ctdi", 5, 2026),
            Result(4, "ctdi", 9, 2025, model: "Other")]);
        Assert.Equal(3, groups.Count);
        var revolution2025 = groups.Single(g => g.Model == "revolution" && g.Year == 2025);
        Assert.Equal([10.0, 14.0], revolution2025.Values);
    }

    [Fact]
    public void Percentiles_come_from_the_cut_points()
    {
        var cuts = BenchmarkCommons.Cuts(Enumerable.Range(0, 101).Select(i => (double)i));
        Assert.Equal(21, cuts.Length);
        Assert.Equal(50, BenchmarkCommons.Percentile(cuts, 50));
        Assert.Equal(0, BenchmarkCommons.Percentile(cuts, -3));
        Assert.Equal(100, BenchmarkCommons.Percentile(cuts, 300));
        Assert.Null(BenchmarkCommons.Percentile(null, 3));

        var places = CommonsPlaces.For([("ctdi", "CTDI", 25.0), ("noise", "Noise", 1.0)],
            new CommonsBenchmarks([new CommonsBenchmark("ctdi", 6, 40, cuts), new CommonsBenchmark("noise", 3, 9, null)]));
        Assert.Equal("25th percentile of 40 units at 6 practices", places[0].Text);
        Assert.Contains("3 of 5 practices", places[1].Text);
    }
}
