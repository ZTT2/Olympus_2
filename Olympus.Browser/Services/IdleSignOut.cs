using System;

namespace Olympus.Browser.Services;

public enum IdleState
{
    Active,

    /// <summary>The sign-out is less than <see cref="IdleSignOut.WarningLead"/> away.</summary>
    Warning,
    TimedOut
}

/// <summary>
/// The browser's version of the desktop app's idle lock (D227): the same 15 minutes and the same one-minute warning, but it signs the
/// account out, because a page has no local password check to unlock with. This class is the clock alone; <c>ShellViewModel</c> acts on it.
/// </summary>
public sealed class IdleSignOut(TimeProvider time)
{
    public const int Minutes = 15;
    public static readonly TimeSpan WarningLead = TimeSpan.FromSeconds(60);

    private DateTimeOffset _lastInput = time.GetUtcNow();

    public IdleState State
    {
        get
        {
            var left = TimeSpan.FromMinutes(Minutes) - (time.GetUtcNow() - _lastInput);
            return left <= TimeSpan.Zero ? IdleState.TimedOut : left <= WarningLead ? IdleState.Warning : IdleState.Active;
        }
    }

    /// <summary>
    /// Keyboard or pointer input: the idle time starts again. Not once it has run out: a computer that slept past the limit must
    /// not be revived by the touch that wakes it.
    /// </summary>
    public void NoteInput()
    {
        if (State != IdleState.TimedOut) _lastInput = time.GetUtcNow();
    }
}
