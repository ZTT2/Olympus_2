using System;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>Turns an exception into the sentence the user sees; the details go to the log.</summary>
public static class UserMessages
{
    public const string DatabaseBusy = "The database is busy. Try again in a moment.";

    /// <summary>
    /// Our own exceptions carry a message written for the user (access refused, an invalid value, a broken rule);
    /// a busy database gets a "try again"; anything else gets <paramref name="fallback"/>.
    /// </summary>
    public static string For(Exception e, string fallback)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e is UnauthorizedAccessException or InvalidOperationException or ArgumentException) return e.Message;
        if (DbErrors.IsBusy(e)) return DatabaseBusy;
        return fallback;
    }
}
