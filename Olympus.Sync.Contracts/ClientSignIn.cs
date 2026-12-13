using System.Globalization;

namespace Olympus.Sync.Contracts;

/// <summary>What a sign-in answer means for the person at the browser client.</summary>
public enum ClientSignInOutcome
{
    /// <summary>Signed in.</summary>
    Ok,

    /// <summary>The account still has its temporary password: the person chooses a new one (<c>POST /auth/password</c>), then signs in.</summary>
    NewPasswordNeeded,

    /// <summary>Refused: <see cref="ClientSignIn.Message"/> says why, in plain words.</summary>
    Refused
}

/// <summary>
/// The browser client's sign-in answers in plain words: what the person reads for each answer of <c>POST /auth/login</c> and
/// <c>POST /auth/password</c>, never the raw status and error code.
/// </summary>
public static class ClientSignIn
{
    public const string PasswordChangeRequired = "password_change_required";

    /// <summary>What a <c>/auth/login</c> answer means.</summary>
    public static ClientSignInOutcome OutcomeOf(int status, string? error) =>
        status is >= 200 and < 300 ? ClientSignInOutcome.Ok
        : status == 403 && error == PasswordChangeRequired ? ClientSignInOutcome.NewPasswordNeeded
        : ClientSignInOutcome.Refused;

    /// <summary>
    /// The sentence to show for a refused answer of <c>/auth/login</c> or <c>/auth/password</c>. <paramref name="retryAfterSeconds"/> is the
    /// <c>Retry-After</c> header of a 429.
    /// </summary>
    public static string Message(int status, string? error, int? retryAfterSeconds = null) => (status, error) switch
    {
        (401, _) => "Wrong username or password.",
        (429, _) => retryAfterSeconds is > 0
            ? $"Too many sign-in tries. Wait {Wait(retryAfterSeconds.Value)} and try again."
            : "Too many sign-in tries. Wait a few minutes and try again.",
        (403, PasswordChangeRequired) => "Choose a new password to finish signing in.",
        (403, "installation_not_encrypted") => "This sync server does not allow sign-in from a browser. Ask your physicist.",
        (403, _) => "This account may not sign in. Ask your physicist.",
        (400, _) => "Enter your username and password.",
        (>= 500, _) => "The sync server had a problem. Try again in a few minutes.",
        _ => $"Sign-in did not work (error {status.ToString(CultureInfo.InvariantCulture)}). Try again, or ask your physicist."
    };

    /// <summary>The sentence to show when the new password is refused (<c>/auth/password</c> answers 400 for one that is too short).</summary>
    public static string NewPasswordMessage(int status, string? error, int? retryAfterSeconds = null) =>
        status == 400 ? TooShort : Message(status, error, retryAfterSeconds);

    /// <summary>The check the page makes before it sends a new password. Null: it may be sent.</summary>
    public static string? NewPasswordProblem(string? newPassword, string? repeated, string? current)
    {
        if (string.IsNullOrEmpty(newPassword) || newPassword.Length < PasswordHasher.MinSyncPasswordLength) return TooShort;
        if (!string.Equals(newPassword, repeated, StringComparison.Ordinal)) return "The two new passwords are not the same.";
        return string.Equals(newPassword, current, StringComparison.Ordinal) ? "Choose a password that is not the temporary one." : null;
    }

    /// <summary>The sentence to show when the sync server cannot be reached at all.</summary>
    public static string Unreachable(string serviceUrl) => $"Cannot reach the sync server at {serviceUrl}. Check your internet connection and try again.";

    private static string TooShort => $"The new password must have at least {PasswordHasher.MinSyncPasswordLength.ToString(CultureInfo.InvariantCulture)} characters.";

    private static string Wait(int seconds) =>
        seconds < 60 ? $"{seconds.ToString(CultureInfo.InvariantCulture)} seconds"
        : $"{((seconds + 59) / 60).ToString(CultureInfo.InvariantCulture)} minutes";
}
