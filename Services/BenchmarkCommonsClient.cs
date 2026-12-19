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

    /// <summary>Sends the practice's groups (replacing what it sent before). <paramref name="groups"/> is read only when the commons is on.</summary>
    public async Task<CommonsSendResult> SendAsync(CommonsSettings settings, string practiceKey, Func<IReadOnlyList<CommonsGroup>> groups,
        CancellationToken cancel = default)
    {
        if (!settings.CanSend) return new CommonsSendResult(CommonsOutcome.Off, 0, OffMessage);
        var list = groups();
        if (list.Count == 0) return new CommonsSendResult(CommonsOutcome.Failed, 0, "No signed results with a value in the last three years to send.");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(FleetCommons.AddressUri(settings.Address)!, BenchmarkCommons.ContributePath))
        {
            Content = JsonContent.Create(new CommonsContribution(practiceKey, list), options: Json)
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
            return new CommonsReadResult(CommonsOutcome.Read, answer ?? new CommonsBenchmarks([]), "Read the benchmark commons.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new CommonsReadResult(CommonsOutcome.Failed, null, "Could not reach the benchmark commons.");
        }
    }

    private static string Refused(int status) => status switch
    {
        401 => "The benchmark commons refused the key.",
        404 => "There is no benchmark commons at that address.",
        _ => $"The benchmark commons answered {status}."
    };
}

/// <summary>A unit's place among the same model at other practices, for one test.</summary>
public sealed record CommonsPlace(string TestId, string TestName, string Text);

public static class CommonsPlaces
{
    /// <summary>Per test the unit has a value for: its percentile, or why there is none yet (pure).</summary>
    public static List<CommonsPlace> For(IReadOnlyList<(string TestId, string TestName, double Value)> unitValues, CommonsBenchmarks benchmarks)
    {
        var byTest = benchmarks.Tests.ToDictionary(t => t.TestId, StringComparer.OrdinalIgnoreCase);
        return unitValues.Select(u =>
        {
            if (!byTest.TryGetValue(u.TestId, out var b)) return new CommonsPlace(u.TestId, u.TestName, "No other practice has sent this test yet.");
            if (BenchmarkCommons.Percentile(b.Cuts, u.Value) is not { } p)
                return new CommonsPlace(u.TestId, u.TestName,
                    $"{b.Practices} of {BenchmarkCommons.MinimumPractices} practices needed before a percentile is shown.");
            return new CommonsPlace(u.TestId, u.TestName, $"{Ordinal(p)} percentile of {b.Units} units at {b.Practices} practices");
        }).ToList();
    }

    public static string Ordinal(int n) =>
        n + ((n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });
}
