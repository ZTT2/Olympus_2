using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Tests;

/// <summary>
/// A09-07: the access log fails closed. When its row cannot be written the request does not succeed: the answer is the
/// service's standard error (500, <c>access_log_unavailable</c>) with nothing of the endpoint's own answer, and the reason
/// is logged on the server.
/// </summary>
public sealed class AccessLogFailureTests : IDisposable
{
    private readonly CapturingLoggerProvider _logs = new();
    private readonly ServiceFixture _s;

    public AccessLogFailureTests() => _s = new ServiceFixture(services: s => s.AddSingleton<ILoggerProvider>(_logs));

    public void Dispose() => _s.Dispose();

    /// <summary>Makes every later access-log insert fail, as a full disk or a damaged table would.</summary>
    private void BreakTheAccessLog()
    {
        using var connection = _s.Get<SqliteDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DROP TABLE AccessLog";
        command.ExecuteNonQuery();
    }

    [Fact]
    public async Task A_request_whose_access_log_row_cannot_be_written_gets_the_standard_500_and_none_of_its_answer()
    {
        var account = _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        BreakTheAccessLog();

        var response = await _s.GetAsync("/sync/hello", session);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(account.AccountUid, body);
        Assert.DoesNotContain("serverTime", body);
        Assert.DoesNotContain("AccessLog", body);   // no exception text reaches the client
        Assert.Equal("access_log_unavailable", await _s.ErrorOf(response));
        Assert.Contains(_logs.Messages, m => m.Contains("access log", StringComparison.OrdinalIgnoreCase) && m.Contains("/sync/hello"));
    }

    [Fact]
    public async Task A_file_download_is_refused_too_when_its_access_log_row_cannot_be_written()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var bytes = Encoding.UTF8.GetBytes("image data that must not leave without its log row");
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        Assert.Equal(HttpStatusCode.Created, (await _s.SendAsync(HttpMethod.Put, "/files/" + hash, session, new ByteArrayContent(bytes))).StatusCode);
        BreakTheAccessLog();

        var response = await _s.GetAsync("/files/" + hash, session);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("image data", await response.Content.ReadAsStringAsync());
        Assert.Equal("access_log_unavailable", await _s.ErrorOf(response));
    }

    [Fact]
    public async Task An_answer_without_a_body_and_an_error_answer_are_refused_too()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");
        var bytes = Encoding.UTF8.GetBytes("stored once");
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        Assert.Equal(HttpStatusCode.Created, (await _s.SendAsync(HttpMethod.Put, "/files/" + hash, session, new ByteArrayContent(bytes))).StatusCode);
        BreakTheAccessLog();

        var again = await _s.SendAsync(HttpMethod.Put, "/files/" + hash, session, new ByteArrayContent(bytes));   // 200 with no body
        var signedOut = await _s.GetAsync("/sync/hello", null);                                                    // 401 invalid_token

        Assert.Equal(HttpStatusCode.InternalServerError, again.StatusCode);
        Assert.Equal("access_log_unavailable", await _s.ErrorOf(again));
        Assert.Equal(HttpStatusCode.InternalServerError, signedOut.StatusCode);
        Assert.Equal("access_log_unavailable", await _s.ErrorOf(signedOut));
    }

    [Fact]
    public async Task With_the_access_log_working_the_answer_is_unchanged_and_logged()
    {
        var account = _s.AddAccount("phys", AccessLevel.Physicist);
        var session = await _s.SignInAsync("phys");

        var response = await _s.GetAsync("/sync/hello", session);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(account.AccountUid, await response.Content.ReadAsStringAsync());
        var row = _s.Get<AccessLogStore>().Recent(1).Single();
        Assert.Equal("/sync/hello", row.Path);
        Assert.Equal(200, row.Status);
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(Messages);

        public void Dispose()
        {
        }

        private sealed class Logger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (IsEnabled(logLevel)) messages.Enqueue(formatter(state, exception));
            }
        }
    }
}
