using System.Net;
using System.Net.Http.Json;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The browser client's sign-in in plain words (<see cref="ClientSignIn"/>), checked against the service's real answers: a wrong
/// username or password, an account that still has its temporary password (choose a new one, then sign in), and the back-off.
/// </summary>
public sealed class ClientSignInTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private async Task<(int Status, string? Error, int? RetryAfter)> AnswerAsync(HttpResponseMessage response) =>
        ((int)response.StatusCode, response.IsSuccessStatusCode ? null : await _s.ErrorOf(response),
            response.Headers.RetryAfter?.Delta is { } wait ? (int)wait.TotalSeconds : null);

    [Fact]
    public async Task An_unknown_username_reads_as_wrong_username_or_password()
    {
        _s.AddAccount("test.Client", AccessLevel.Client);

        var (status, error, _) = await AnswerAsync(await _s.LoginAsync("client"));

        Assert.Equal(ClientSignInOutcome.Refused, ClientSignIn.OutcomeOf(status, error));
        Assert.Equal("Wrong username or password.", ClientSignIn.Message(status, error));
    }

    [Fact]
    public async Task A_temporary_password_asks_for_a_new_one_and_the_new_one_signs_in()
    {
        _s.AddAccount("test.Client", AccessLevel.Client, passwordChangeRequired: true);

        var (status, error, _) = await AnswerAsync(await _s.LoginAsync("test.Client"));
        Assert.Equal(ClientSignInOutcome.NewPasswordNeeded, ClientSignIn.OutcomeOf(status, error));

        // Too short: the page refuses it before sending; the service refuses it too, with the same sentence.
        Assert.NotNull(ClientSignIn.NewPasswordProblem("short", "short", ServiceFixture.Password));
        var tooShort = await _s.Client.PostAsJsonAsync("/auth/password",
            new { username = "test.Client", currentPassword = ServiceFixture.Password, newPassword = "short" });
        var refused = await AnswerAsync(tooShort);
        Assert.Equal(ClientSignIn.NewPasswordProblem("short", "short", ServiceFixture.Password), ClientSignIn.NewPasswordMessage(refused.Status, refused.Error));

        const string chosen = "a much longer one";
        Assert.Null(ClientSignIn.NewPasswordProblem(chosen, chosen, ServiceFixture.Password));
        var changed = await _s.Client.PostAsJsonAsync("/auth/password",
            new { username = "test.Client", currentPassword = ServiceFixture.Password, newPassword = chosen });
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);

        var (after, afterError, _) = await AnswerAsync(await _s.LoginAsync("test.Client", chosen));
        Assert.Equal(ClientSignInOutcome.Ok, ClientSignIn.OutcomeOf(after, afterError));
    }

    [Fact]
    public async Task A_wrong_temporary_password_on_the_change_reads_as_wrong_username_or_password()
    {
        _s.AddAccount("test.Client", AccessLevel.Client, passwordChangeRequired: true);

        var response = await _s.Client.PostAsJsonAsync("/auth/password",
            new { username = "test.Client", currentPassword = "not it", newPassword = "a much longer one" });
        var (status, error, _) = await AnswerAsync(response);

        Assert.Equal("Wrong username or password.", ClientSignIn.NewPasswordMessage(status, error));
    }

    [Fact]
    public async Task The_back_off_says_how_long_to_wait()
    {
        _s.AddAccount("test.Client", AccessLevel.Client);
        for (var i = 0; i < 5; i++) await _s.LoginAsync("test.Client", "wrong");

        var (status, error, retryAfter) = await AnswerAsync(await _s.LoginAsync("test.Client", "wrong"));

        Assert.Equal(429, status);
        Assert.Equal($"Too many sign-in tries. Wait {retryAfter} seconds and try again.", ClientSignIn.Message(status, error, retryAfter));
    }

    [Theory]
    [InlineData("", "", "temp", "The new password must have at least 8 characters.")]
    [InlineData("seven77", "seven77", "temp", "The new password must have at least 8 characters.")]
    [InlineData("eight888", "eight889", "temp", "The two new passwords are not the same.")]
    [InlineData("temporary1", "temporary1", "temporary1", "Choose a password that is not the temporary one.")]
    [InlineData("eight888", "eight888", "temp", null)]
    public void The_page_checks_the_new_password_before_sending_it(string chosen, string repeated, string current, string? problem) =>
        Assert.Equal(problem, ClientSignIn.NewPasswordProblem(chosen, repeated, current));

    [Theory]
    [InlineData(500, null, null, "The sync server had a problem. Try again in a few minutes.")]
    [InlineData(503, null, null, "The sync server had a problem. Try again in a few minutes.")]
    [InlineData(429, "too_many_attempts", 300, "Too many sign-in tries. Wait 5 minutes and try again.")]
    [InlineData(429, "too_many_attempts", null, "Too many sign-in tries. Wait a few minutes and try again.")]
    [InlineData(403, "installation_not_encrypted", null, "This sync server does not allow sign-in from a browser. Ask your physicist.")]
    [InlineData(400, "invalid_request", null, "Enter your username and password.")]
    [InlineData(418, null, null, "Sign-in did not work (error 418). Try again, or ask your physicist.")]
    public void Every_other_answer_has_a_plain_sentence(int status, string? error, int? retryAfter, string expected) =>
        Assert.Equal(expected, ClientSignIn.Message(status, error, retryAfter));

    [Fact]
    public void An_unreachable_server_names_the_address() =>
        Assert.Equal("Cannot reach the sync server at https://sync.example.org. Check your internet connection and try again.",
            ClientSignIn.Unreachable("https://sync.example.org"));
}
