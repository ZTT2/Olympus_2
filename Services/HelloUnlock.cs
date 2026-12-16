using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;

namespace Olympus_2.Services;

/// <summary>An account's Windows Hello choice on this computer: a salted mark of what it was turned on for, never a password or a key.</summary>
public sealed class HelloMark
{
    public string Salt { get; set; } = string.Empty;
    public string Mark { get; set; } = string.Empty;
    public bool IsSet => Salt.Length > 0 && Mark.Length > 0;
}

/// <summary>Who turned Windows Hello on, per account, in <c>windows-hello.json</c> (local, never synced).</summary>
public sealed class HelloStore(Func<string> path) : AccountStateStore<HelloMark>(path, FileName)
{
    public const string FileName = "windows-hello.json";

    // No account has this id. Its entry says that an unreadable file was replaced, so a missing entry does not mean "off".
    private static readonly string Lost = Key(0);

    /// <summary>The account's choice; null when nobody can tell any more whether it was on, because the file is or was unreadable.</summary>
    public HelloMark? Find(int userId) =>
        !TryReadAll(out var all) ? null
        : all.GetValueOrDefault(Key(userId)) ?? (all.ContainsKey(Lost) ? null : new HelloMark());

    protected override void AfterLoss(Dictionary<string, HelloMark> all) => all[Lost] = new HelloMark();
}

/// <summary>When the account of this session last gave its password (sign-in, the lock screen, a signature). Memory only: a new start has none.</summary>
public sealed class PasswordSession(TimeProvider time)
{
    /// <summary>After this long without the password, Windows Hello waits for it once more.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromHours(12);

    private (int UserId, DateTimeOffset At)? _last;

    public static PasswordSession Current { get; } = new(TimeProvider.System);

    public void Note(int? userId) => _last = userId is { } id ? (id, time.GetUtcNow()) : null;

    public void End() => _last = null;

    public bool IsOpenFor(int userId)
    {
        if (_last is not { } last || last.UserId != userId) return false;
        var age = time.GetUtcNow() - last.At;
        return age >= TimeSpan.Zero && age < Longest;   // a clock that was set back asks for the password
    }
}

/// <summary>Off: as if there were no Windows Hello. PasswordNeeded: on, but the password has to come first.</summary>
public enum HelloState { Off, On, PasswordNeeded }

/// <summary>
/// The rules of Windows Hello in Olympus (Q33). It lifts the idle lock of a session that a password opened here for the same account,
/// and confirms Sign and Lock for the signed-in person. It never signs in and gives no access to the database. The choice is bound to
/// the account, its present password, the Windows user and the computer: when one of them changes, or the account may no longer sign in, it is off.
/// </summary>
public sealed class HelloUnlock(IWindowsHello hello, HelloStore store, PasswordSession session)
{
    /// <summary>How the audit trail names the two ways to confirm.</summary>
    public const string MethodName = AuditTrail.WindowsHelloMethod;
    public const string PasswordMethodName = AuditTrail.PasswordMethod;

    /// <summary>The app's; <c>AppStart</c> puts Windows Hello in on Windows, so a test never reaches it.</summary>
    public static HelloUnlock Current { get; set; } = For(new NoWindowsHello());

    public static HelloUnlock For(IWindowsHello hello) =>
        new(hello, new HelloStore(() => Path.Combine(GlobalConfig.appFolder, HelloStore.FileName)), PasswordSession.Current);

    public Task<bool> IsAvailableAsync() => hello.IsAvailableAsync();

    /// <summary>Why it went off without the person, for the audit trail.</summary>
    public const string TurnedOffItself = "Off, because the password, the account, the Windows user or the computer changed";

    // The accounts whose automatic turn-off is in the audit trail, so a choice that can't be removed from the file is not written there at each look.
    private readonly ConcurrentDictionary<int, bool> _endedItself = new();

    /// <summary>
    /// The account's choice, checked against the account as it is stored now; a choice that no longer holds is removed. One that can't be
    /// read asks for the password until the person turns it on or off again in Settings.
    /// </summary>
    public HelloState StateFor(User? user)
    {
        if (user?.UserId is not { } id) return HelloState.Off;
        if (store.Find(id) is not { } stored) return HelloState.PasswordNeeded;
        if (!stored.IsSet) return HelloState.Off;
        string? now;
        try
        {
            now = Subject(id);
        }
        catch (SqliteException e)
        {
            LogService.Warn("Windows Hello: the account could not be read", e);
            return HelloState.PasswordNeeded;
        }

        if (now is null || !Matches(stored, now))
        {
            // The audit entry first. Without it the stored choice stays, matches nothing, and the next look tries again.
            if (_endedItself.ContainsKey(id) || TryAudit(user, MethodName, "On", TurnedOffItself))
            {
                _endedItself[id] = true;
                LogService.Info($"Windows Hello: turned off for {user.Username}, because the password, the account, the Windows user or the computer changed");
                if (!Clear(id)) LogService.Warn("Windows Hello: the stored choice could not be removed");
            }
            return HelloState.Off;
        }

        return session.IsOpenFor(id) ? HelloState.On : HelloState.PasswordNeeded;
    }

    /// <summary>
    /// Asks Windows Hello for <paramref name="user"/>. Everything is checked again after the answer, because the account can change or
    /// sign out while Windows asks.
    /// </summary>
    public async Task<HelloResult> ConfirmAsync(User user, string message)
    {
        if (StateFor(user) != HelloState.On) return HelloResult.Unavailable;
        var result = await hello.ConfirmAsync(message);
        return result == HelloResult.Confirmed && StateFor(user) != HelloState.On ? HelloResult.Unavailable : result;
    }

    /// <summary>
    /// Turns it on after <paramref name="password"/> was checked and Windows Hello confirmed once. Null when it is on, otherwise what to tell the person.
    /// </summary>
    public async Task<string?> TurnOnAsync(User user, string password, Func<User, string, Task<bool?>> checkPassword)
    {
        if (user.UserId is not { } id) return "Sign in first.";
        var locks = IdleLock.TimesLocked;
        switch (await checkPassword(user, password))
        {
            case null: return "Could not check the password right now. Wait a moment and try again.";
            case false: return "Incorrect password.";
        }

        switch (await hello.ConfirmAsync("Turn on Windows Hello for Olympus"))
        {
            case HelloResult.Cancelled: return "Windows Hello was cancelled, so it stays off.";
            case HelloResult.Unavailable: return "Windows Hello is not ready on this computer. Set it up in Windows Settings › Accounts › Sign-in options.";
        }

        if (!IsStillThere(user, locks)) return "Olympus was locked or signed out, so Windows Hello stays off.";
        if (Subject(id) is not { } subject) return "This account can't use Windows Hello now.";
        var salt = RandomNumberGenerator.GetBytes(32);
        if (!store.Save(id, new HelloMark { Salt = Convert.ToBase64String(salt), Mark = Convert.ToBase64String(MarkOf(salt, subject)) }))
            return "The choice could not be saved on this computer.";
        _endedItself.TryRemove(id, out _);
        session.Note(id);
        return null;
    }

    /// <summary>
    /// Turns it off after the person gave <paramref name="password"/>, or without one confirmed with Windows Hello. The audit entry is
    /// written first. Null when it is off, otherwise what to tell the person.
    /// </summary>
    public async Task<string?> TurnOffAsync(User user, string? password, Func<User, string, Task<bool?>> checkPassword)
    {
        if (user.UserId is not { } id) return "Sign in first.";
        if (StateFor(user) == HelloState.Off) return null;
        var locks = IdleLock.TimesLocked;
        if (!string.IsNullOrEmpty(password))
        {
            switch (await checkPassword(user, password))
            {
                case null: return "Could not check the password right now. Wait a moment and try again.";
                case false: return "Incorrect password.";
            }
        }
        else
        {
            switch (await ConfirmAsync(user, "Turn off Windows Hello for Olympus"))
            {
                case HelloResult.Cancelled: return "Windows Hello did not confirm, so it stays on.";
                case HelloResult.Unavailable: return "Enter your password to turn Windows Hello off.";
            }
        }

        if (!IsStillThere(user, locks)) return "Olympus was locked or signed out, so Windows Hello stays on.";
        if (!TryAudit(user, MethodName, "On", "Off")) return "The audit trail could not be written, so Windows Hello stays on. Try again.";
        return Clear(id) ? null : "The choice could not be saved on this computer.";
    }

    /// <summary>Takes back a Turn On that could not be audited.</summary>
    internal bool Clear(int userId) => store.Find(userId) is { IsSet: false } || store.Save(userId, new HelloMark());

    /// <summary>
    /// False when an answer came too late: another account, nobody, or the idle lock came on since <paramref name="locksBefore"/>
    /// (<see cref="IdleLock.TimesLocked"/> read before the question).
    /// </summary>
    public static bool IsStillThere(User account, int locksBefore) =>
        GlobalConfig.currentUser?.UserId == account.UserId && IdleLock.TimesLocked == locksBefore;

    /// <summary>Writes the audit row of a change or an unlock; false (logged) when it could not be written: the caller then does not go on.</summary>
    public static bool TryAudit(User user, string field, string? before, string after)
    {
        try
        {
            Audit(user, field, before, after);
            return true;
        }
        catch (SqliteException e)
        {
            LogService.Error("Windows Hello: the audit entry could not be written", e);
            return false;
        }
    }

    private static void Audit(User user, string field, string? before, string after)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        AuditTrail.Record(transaction, "User", user.UserId!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), AuditTrail.Changed, field, before, after,
            user: user.Username);
        transaction.Commit();
    }

    /// <summary>What the choice is bound to, or null when the account may not sign in (gone, suspended, ended, a new password required).</summary>
    private string? Subject(int userId)
    {
        if (hello.WindowsUser is not { Length: > 0 } windowsUser || hello.Computer is not { Length: > 0 } computer) return null;
        if (UserManager.GetUser(userId) is not { PasswordResetRequired: false } account || !account.CanSignIn(DateTime.Today)) return null;
        var stored = Db.Query("SELECT Password FROM Users WHERE ID = $id", r => r.Str(0), ("$id", userId)).FirstOrDefault();
        return string.IsNullOrEmpty(stored) ? null : string.Join('\n', userId.ToString(System.Globalization.CultureInfo.InvariantCulture), account.Username, stored, windowsUser, computer);
    }

    private static byte[] MarkOf(byte[] salt, string subject) => HMACSHA256.HashData(salt, Encoding.UTF8.GetBytes(subject));

    private static bool Matches(HelloMark stored, string subject)
    {
        try
        {
            return CryptographicOperations.FixedTimeEquals(MarkOf(Convert.FromBase64String(stored.Salt), subject), Convert.FromBase64String(stored.Mark));
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
