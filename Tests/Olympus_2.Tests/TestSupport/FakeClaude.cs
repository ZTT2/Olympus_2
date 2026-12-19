using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Services.Assistant;

namespace Olympus_2.Tests.TestSupport;

/// <summary>
/// A fake Claude API for tests (no test reaches the real API): swaps the client's static store and HTTP handler. Every test class that
/// does so is in the "ClaudeClient" collection, so they never run at the same time.
/// </summary>
public static class FakeClaude
{
    public const string Collection = "ClaudeClient";

    /// <summary>Records each request and answers with a fixed status and body.</summary>
    public sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    /// <summary>Fails like a computer with no network.</summary>
    public sealed class Offline : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("No route to host");
    }

    /// <summary>A Messages API answer whose text block is <paramref name="text"/>.</summary>
    public static string Answer(string text) =>
        new JsonObject
        {
            ["stop_reason"] = "end_turn",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text })
        }.ToJsonString();

    /// <summary>Runs <paramref name="body"/> with an in-memory store (a key when <paramref name="withKey"/>) and the handler (offline when null).</summary>
    public static async Task With(bool withKey, HttpMessageHandler? handler, Func<Task> body)
    {
        var previousStore = ClaudeClient.Store;
        var previousHandler = ClaudeClient.Handler;
        var secrets = new InMemorySecrets();
        ClaudeClient.Store = () => ("install-fake", secrets);
        ClaudeClient.Handler = handler is null ? () => new Offline() : () => handler;
        try
        {
            if (withKey) ClaudeClient.Save("sk-ant-test-key-123", null);
            await body();
        }
        finally
        {
            ClaudeClient.Store = previousStore;
            ClaudeClient.Handler = previousHandler;
        }
    }
}
