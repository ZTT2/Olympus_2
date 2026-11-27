using System;
using Olympus_2.Data;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;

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

    /// <summary>
    /// The strict form for the test designer screens: only text we wrote ourselves is shown (a refused action, a suite or template
    /// lifecycle rule, or an <see cref="InvalidOperationException"/> / <see cref="ArgumentException"/> thrown by our own code, which
    /// is judged by the namespace of the method that threw it) and a busy database gets "try again". Every other exception, including
    /// one thrown inside the framework ("Sequence contains no elements"), gets <paramref name="fallback"/>; the details are in the log.
    /// </summary>
    public static string ForOwn(Exception e, string fallback)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e is UnauthorizedAccessException or SuiteLifecycleException or TemplateLifecycleException) return e.Message;
        if (DbErrors.IsBusy(e)) return DatabaseBusy;
        if (e is InvalidOperationException or ArgumentException && ThrownByOurCode(e)) return e.Message;
        return fallback;
    }

    /// <summary>True when the method that threw <paramref name="e"/> is in an Olympus namespace (our own throw site, so its text was written for the user).</summary>
    private static bool ThrownByOurCode(Exception e) =>
        e.TargetSite?.DeclaringType?.Namespace is { } ns && ns.StartsWith("Olympus", StringComparison.Ordinal);
}
