using System;
using System.Collections.Generic;
using System.Globalization;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// A window that the idle lock never covers (D227): it shows only simulated data, no PHI. The patient monitor window and
/// the Sim Med panel windows the students see.
/// </summary>
public interface IIdleLockExempt;

/// <summary>
/// The idle lock (HIPAA checklist row 19, D227): after <see cref="Minutes"/> without keyboard or pointer input in any Olympus
/// window, the app locks. Nothing is signed out: the open page, unsaved edits, simulations and sync carry on. This class is
/// the clock alone; the lock screen is <c>IdleLockViewModel</c> and the windows are covered by <c>MainWindow</c>. Input comes
/// in through <see cref="NoteInput"/>; <see cref="Check"/> runs on a timer in the app (tests call it after moving the clock).
/// </summary>
public sealed class IdleLock
{
    /// <summary>The <c>AppSettings</c> key: minutes as a number, or <see cref="OffValue"/>. Local to this computer: not a synced key.</summary>
    public const string MinutesKey = "IdleLockMinutes";

    public const string OffValue = "Off";
    public const int DefaultMinutes = 15;
    public const int MinMinutes = 5;
    public const int MaxMinutes = 60;

    /// <summary>The choices the Administration setting offers (null is Off).</summary>
    public static readonly IReadOnlyList<int?> Choices = [null, 5, 10, 15, 20, 30, 45, 60];

    /// <summary>Raised after the setting was saved, so the running lock takes the new value at once.</summary>
    public static event EventHandler? SettingSaved;

    private readonly TimeProvider _time;
    private readonly Func<bool> _isSignedIn;
    private readonly Func<bool> _isHeld;
    private DateTimeOffset _lastInput;

    /// <param name="time">The clock; tests pass one they move by hand.</param>
    /// <param name="isSignedIn">Someone is signed in: the login screen never locks.</param>
    /// <param name="isHeld">The timer doesn't count (a Sim Med scenario is running).</param>
    /// <param name="minutes">The idle time; null is Off. Without it the stored setting is read.</param>
    public IdleLock(TimeProvider time, Func<bool> isSignedIn, Func<bool> isHeld, int? minutes = DefaultMinutes)
    {
        _time = time;
        _isSignedIn = isSignedIn;
        _isHeld = isHeld;
        Minutes = minutes;
        _lastInput = time.GetUtcNow();
    }

    /// <summary>Minutes without input before the app locks; null is Off.</summary>
    public int? Minutes { get; set; }

    public bool IsLocked { get; private set; }

    private static int _timesLocked;

    /// <summary>
    /// How often an Olympus of this process has locked. A question that waits for the person (a password, Windows Hello) reads it before
    /// and after: when it changed, the answer is not used, because another person can sit there now.
    /// </summary>
    public static int TimesLocked => System.Threading.Volatile.Read(ref _timesLocked);

    private void SetLocked()
    {
        IsLocked = true;
        System.Threading.Interlocked.Increment(ref _timesLocked);
    }

    /// <summary>Raised when <see cref="IsLocked"/> changes.</summary>
    public event EventHandler? LockChanged;

    /// <summary>How long before locking the warning shows (SHL-10).</summary>
    public static readonly TimeSpan WarningLead = TimeSpan.FromSeconds(60);

    /// <summary>The lock is less than <see cref="WarningLead"/> away: the app shows "Olympus locks in 60 s" (SHL-10).</summary>
    public bool IsWarning { get; private set; }

    /// <summary>Raised when <see cref="IsWarning"/> changes.</summary>
    public event EventHandler? WarningChanged;

    private void SetWarning(bool warning)
    {
        if (IsWarning == warning) return;
        IsWarning = warning;
        WarningChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Keyboard or pointer input in any window: the idle time starts again (and a warning goes).</summary>
    public void NoteInput()
    {
        if (IsLocked) return;
        _lastInput = _time.GetUtcNow();
        SetWarning(false);
    }

    /// <summary>Locks when the idle time has passed, warns in the last <see cref="WarningLead"/>; true when the app is locked.</summary>
    public bool Check()
    {
        if (IsLocked) return true;
        var now = _time.GetUtcNow();
        // Off, nobody signed in, or a running scenario: the timer doesn't count, so the full time is left afterwards.
        if (Minutes is not { } minutes || !_isSignedIn() || _isHeld())
        {
            _lastInput = now;
            SetWarning(false);
            return false;
        }

        var left = TimeSpan.FromMinutes(minutes) - (now - _lastInput);
        if (left > TimeSpan.Zero)
        {
            SetWarning(left <= WarningLead);
            return false;
        }
        SetWarning(false);
        SetLocked();
        LogService.Info($"Idle lock: locked after {minutes} minutes without input");
        LockChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Locks now, without waiting for the idle time (the wall display, Q84); false when nobody is signed in. True when it is locked.</summary>
    public bool LockNow()
    {
        if (IsLocked) return true;
        if (!_isSignedIn()) return false;
        SetWarning(false);
        SetLocked();
        LogService.Info("Idle lock: locked for the wall display");
        LockChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Lifts the lock (after the password, or once the account signed out); the idle time starts again.</summary>
    public void Unlock()
    {
        _lastInput = _time.GetUtcNow();
        SetWarning(false);
        if (!IsLocked) return;
        IsLocked = false;
        LockChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>"Off", or the minutes, as stored.</summary>
    public static string Format(int? minutes) => minutes is { } m ? m.ToString(CultureInfo.InvariantCulture) : OffValue;

    /// <summary>The stored value read back: Off is null, a missing or unreadable value the default, a number kept within 5–60.</summary>
    public static int? Parse(string? stored)
    {
        if (string.Equals(stored?.Trim(), OffValue, StringComparison.OrdinalIgnoreCase)) return null;
        if (!int.TryParse(stored, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes)) return DefaultMinutes;
        return Math.Clamp(minutes, MinMinutes, MaxMinutes);
    }

    /// <summary>The setting of this computer (<see cref="DefaultMinutes"/> when never set).</summary>
    public static int? ReadSetting() => Parse(AppSettings.Get(MinutesKey));

    /// <summary>Stores the setting for this computer and tells the running lock. Called only from the Admin page (administrators only).</summary>
    public static void SaveSetting(int? minutes)
    {
        if (minutes is { } m && (m < MinMinutes || m > MaxMinutes))
            throw new ArgumentOutOfRangeException(nameof(minutes), $"The idle lock takes {MinMinutes} to {MaxMinutes} minutes, or Off.");
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            AppSettings.Set(transaction, MinutesKey, Format(minutes));
            transaction.Commit();
        }

        LogService.Info($"Idle lock: set to {Format(minutes)}");
        SettingSaved?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// The account as it is stored now may sign in today: asked before a PIN or Windows Hello lifts the lock, because they do not
    /// check the account themselves. Null when the database could not be read: the lock then stays.
    /// </summary>
    public static bool? MayContinue(Models.User account)
    {
        try
        {
            return account.UserId is { } id && Models.UserManager.GetUser(id) is { } stored && stored.CanSignIn(DateTime.Today);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Error("The idle lock could not read the account", e);
            return null;
        }
    }

    /// <summary>
    /// The lock screen's check: the same password check as sign-in, for the locking account only. Null when the database could
    /// not be read (busy or locked), so the screen says to try again rather than counting a wrong password. An account that
    /// may no longer sign in (suspended or past its access end date, ADM.03, ADM.10) never unlocks: false, as a wrong password.
    /// </summary>
    public static bool? IsOwnPassword(Models.User account, string password)
    {
        try
        {
            return Models.UserManager.Authenticate(account.Username, password, recordSignIn: false) is { } checkedAccount
                   && checkedAccount.UserId == account.UserId
                   && checkedAccount.CanSignIn(DateTime.Today);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Error("The idle lock's password check failed", e);
            return null;
        }
    }
}
