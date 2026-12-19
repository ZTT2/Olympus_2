using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>What a commons call came to: <see cref="Off"/> means nothing left this computer.</summary>
public enum CommonsOutcome
{
    Off,
    Sent,
    Read,
    Failed
}

public sealed record CommonsSendResult(CommonsOutcome Outcome, int Groups, string Message);

public sealed record CommonsReadResult(CommonsOutcome Outcome, CommonsBenchmarks? Benchmarks, string Message);

/// <summary>
/// Talks to the benchmark commons (B3.34). Every call checks the settings first and returns <see cref="CommonsOutcome.Off"/> without
/// building a request when the switch is off or the address or key is missing: nothing is ever sent then. The handler is a seam for the tests.
/// </summary>
public sealed class BenchmarkCommonsClient(HttpMessageHandler? handler = null)
{
    private static readonly HttpClient Shared = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private HttpClient Http => handler is null ? Shared : new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(20) };

    public const string OffMessage = "The benchmark commons is off. An administrator turns it on in Administration › Practice.";

    /// <summary>
    /// Sends the practice's groups (replacing what it sent before). <paramref name="groups"/> is read only when the commons is on; a failure to
    /// read them or to reach the commons comes back as <see cref="CommonsOutcome.Failed"/>, never as an exception.
    /// </summary>
    public async Task<CommonsSendResult> SendAsync(CommonsSettings settings, Func<IReadOnlyList<CommonsGroup>> groups, CancellationToken cancel = default)
    {
        if (!settings.CanSend) return new CommonsSendResult(CommonsOutcome.Off, 0, OffMessage);
        IReadOnlyList<CommonsGroup> list;
        try
        {
            list = await Task.Run(groups, cancel);
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or System.IO.IOException)
        {
            return new CommonsSendResult(CommonsOutcome.Failed, 0, "Could not read the results to send.");
        }

        if (list.Count == 0)
            return new CommonsSendResult(CommonsOutcome.Failed, 0, "No signed results of units linked to a reference model in the last full year to send.");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(FleetCommons.AddressUri(settings.Address)!, BenchmarkCommons.ContributePath))
        {
            Content = JsonContent.Create(new CommonsContribution(list), options: Json)
        };
        request.Headers.Add(BenchmarkCommons.KeyHeader, settings.Key!.Trim());
        try
        {
            await request.Content.LoadIntoBufferAsync(cancel);
            using var response = await Http.SendAsync(request, cancel);
            return response.IsSuccessStatusCode
                ? new CommonsSendResult(CommonsOutcome.Sent, list.Count, $"Sent {list.Count} model and test groups to the benchmark commons.")
                : new CommonsSendResult(CommonsOutcome.Failed, 0, Refused((int)response.StatusCode));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return new CommonsSendResult(CommonsOutcome.Failed, 0, "Could not reach the benchmark commons.");
        }
    }

    /// <summary>The commons' cut points for one model, per test.</summary>
    public async Task<CommonsReadResult> ReadAsync(CommonsSettings settings, string modality, string manufacturer, string model, CancellationToken cancel = default)
    {
        if (!settings.CanSend) return new CommonsReadResult(CommonsOutcome.Off, null, OffMessage);
        var query = $"{BenchmarkCommons.BenchmarksPath}?modality={Uri.EscapeDataString(BenchmarkCommons.Norm(modality))}" +
                    $"&manufacturer={Uri.EscapeDataString(BenchmarkCommons.Norm(manufacturer))}&model={Uri.EscapeDataString(BenchmarkCommons.Norm(model))}";
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(FleetCommons.AddressUri(settings.Address)!, query));
        request.Headers.Add(BenchmarkCommons.KeyHeader, settings.Key!.Trim());
        try
        {
            using var response = await Http.SendAsync(request, cancel);
            if (!response.IsSuccessStatusCode) return new CommonsReadResult(CommonsOutcome.Failed, null, Refused((int)response.StatusCode));
            var answer = await response.Content.ReadFromJsonAsync<CommonsBenchmarks>(Json, cancel);
            return new CommonsReadResult(CommonsOutcome.Read, new CommonsBenchmarks(answer?.Tests ?? []), "Read the benchmark commons.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            return new CommonsReadResult(CommonsOutcome.Failed, null, "Could not reach the benchmark commons.");
        }
    }

    private static string Refused(int status) => status switch
    {
        401 => "The benchmark commons refused the key.",
        429 => "The benchmark commons takes one send a day, or asked to slow down. Try again tomorrow.",
        404 => "There is no benchmark commons at that address.",
        _ => $"The benchmark commons answered {status}."
    };
}

/// <summary>A unit's place among the same model at other practices, for one test.</summary>
public sealed record CommonsPlace(string TestId, string TestName, string Text);

/// <summary>
/// One test of the unit, as the Compare tab places it: its mean per year by result unit, and which way is better when its limits say
/// (only a maximum: lower is better; only a minimum: higher is better).
/// </summary>
public sealed record CommonsUnitTest(string TestId, string TestName, string ResultUnit, IReadOnlyDictionary<int, double> MeanByYear, bool? HigherIsBetter);

public static class CommonsPlaces
{
    /// <summary>Per test of the unit: where it stands in the year the commons gives, or why there is nothing to show (pure).</summary>
    public static List<CommonsPlace> For(IEnumerable<CommonsUnitTest> unitTests, CommonsBenchmarks benchmarks)
    {
        // Grouped, not a dictionary: a repeated test from the commons must not throw.
        var byTest = (benchmarks.Tests ?? []).Where(t => t is not null)
            .GroupBy(t => (BenchmarkCommons.Norm(t.TestId), BenchmarkCommons.Norm(t.ResultUnit)))
            .ToDictionary(g => g.Key, g => g.First());
        return unitTests.Select(u =>
        {
            if (!byTest.TryGetValue((BenchmarkCommons.Norm(u.TestId), BenchmarkCommons.Norm(u.ResultUnit)), out var b))
                return new CommonsPlace(u.TestId, u.TestName, "No data in the commons for this test yet.");
            if (!b.Enough || b.Year is not { } year || b.Units is not { } units || b.Practices is not { } practices)
                return new CommonsPlace(u.TestId, u.TestName, "Not enough data in the commons yet.");
            if (!u.MeanByYear.TryGetValue(year, out var value) || b.Cuts is not { } cuts || BenchmarkCommons.Percentile(cuts, value) is not { } p)
                return new CommonsPlace(u.TestId, u.TestName, $"This unit has no result in {year} to compare.");
            var direction = u.HigherIsBetter switch { true => " · higher is better", false => " · lower is better", _ => "" };
            return new CommonsPlace(u.TestId, u.TestName, BenchmarkCommons.PlaceText(p, units, practices, year, cuts.Length) + direction);
        }).ToList();
    }
}
