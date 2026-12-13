using System.Globalization;

namespace Olympus.SyncService.Accounts;

/// <summary>
/// A sync account. The synced <c>Users</c> records keep the accounts in step (design §10.3, D147): <see cref="UserUid"/> is
/// that record's Uid, null only for the bootstrap administrator before the founding upload. <see cref="ScopeResetRequired"/>:
/// a client account must pull its whole scope again (§6.5). <see cref="Disabled"/>: its Users record is deleted or suspended
/// (ADM.03). <see cref="ActiveUntil"/>: the last day it may sign in (ADM.10), null for no end.
/// </summary>
public sealed record Account(
    string AccountUid,
    string Username,
    string PasswordHash,
    string AccessLevel,
    bool PasswordChangeRequired,
    bool Disabled,
    string? UserUid = null,
    bool ScopeResetRequired = false,
    DateOnly? ActiveUntil = null)
{
    /// <summary>
    /// True when the account may sign in, refresh or use a token at <paramref name="now"/>: not disabled, and its access end
    /// date has not passed. The desktop compares its local date with the end date; the service uses the UTC date with one
    /// day more, so no time zone ends an account before its last local day is over.
    /// </summary>
    public bool CanSignIn(DateTimeOffset now) =>
        !Disabled && (ActiveUntil is not { } last || DateOnly.FromDateTime(now.UtcDateTime) <= last.AddDays(1));

    /// <summary>A Users record's <c>ActiveUntil</c> value read as a day; null when empty or not a date.</summary>
    public static DateOnly? ParseDay(string? text) =>
        text is { Length: >= 10 } && DateOnly.TryParseExact(text[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;

    /// <summary>The stored form of a day (<c>yyyy-MM-dd</c>).</summary>
    public static string? DayText(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
