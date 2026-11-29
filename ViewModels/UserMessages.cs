using System;
using Olympus_2.Data;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Turns an exception into the sentence the user sees; the details go to the log.</summary>
public static class UserMessages
{
    public const string DatabaseBusy = "The database is busy. Try again in a moment.";

    /// <summary>
    /// The sentence for any screen (A20-20, the WP-09f rule as the default): only text Olympus wrote itself is shown — a suite
    /// or template lifecycle rule, or an <see cref="UnauthorizedAccessException"/> (a refused action) /
    /// <see cref="InvalidOperationException"/> / <see cref="ArgumentException"/> thrown by Olympus code (judged by the namespace
    /// of the method that threw it) or of a type Olympus declares — and a busy database gets "try again". An argument error's
    /// text is shown without the framework's " (Parameter 'x')" suffix. A framework access error ("Access to the path … is
    /// denied"), an <see cref="ArgumentNullException"/> / <see cref="ArgumentOutOfRangeException"/> / <see cref="ObjectDisposedException"/>
    /// carrying the framework's own default text (even when Olympus threw it) and every other exception, including one thrown
    /// inside the framework ("Sequence contains no elements"), gets <paramref name="fallback"/>, and the text it replaced is logged.
    /// </summary>
    public static string For(Exception e, string fallback)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e is SuiteLifecycleException or TemplateLifecycleException) return e.Message;
        if (DbErrors.IsBusy(e)) return DatabaseBusy;
        if (e is UnauthorizedAccessException or InvalidOperationException or ArgumentException && WrittenByOlympus(e))
            return TextOf(e);
        LogService.Warn($"Showed \"{fallback}\" in place of {e.GetType().Name}: {e.Message}");
        return fallback;
    }

    /// <summary>
    /// True when <paramref name="e"/>'s text was written by Olympus: thrown by Olympus code or of an Olympus type, and not the
    /// framework's default text of an argument or disposed-object error. Any exception type (a caller rewrapping a library error).
    /// </summary>
    internal static bool WrittenByOlympus(Exception e) => (ThrownByOurCode(e) || IsOurType(e)) && !HasFrameworkDefaultText(e);

    /// <summary><paramref name="e"/>'s message without the framework's " (Parameter 'x')" suffix (and what follows it, such as the actual value).</summary>
    internal static string TextOf(Exception e)
    {
        if (e is not ArgumentException { ParamName: { Length: > 0 } name }) return e.Message;
        var suffix = new ArgumentException(string.Empty, name).Message;
        var at = e.Message.LastIndexOf(suffix, StringComparison.Ordinal);
        return at > 0 ? e.Message[..at] : e.Message;
    }

    /// <summary>True when the message is the one the framework gives these exceptions when no text was passed.</summary>
    private static bool HasFrameworkDefaultText(Exception e) => e switch
    {
        ArgumentNullException n => e.Message == new ArgumentNullException(n.ParamName).Message
                                   || e.Message == new ArgumentNullException(n.ParamName, (string?)null).Message,
        ArgumentOutOfRangeException r => e.Message == new ArgumentOutOfRangeException(r.ParamName).Message
                                         || e.Message == new ArgumentOutOfRangeException(r.ParamName, r.ActualValue, null).Message,
        ObjectDisposedException d => e.Message == new ObjectDisposedException(d.ObjectName).Message
                                     || e.Message == new ObjectDisposedException(d.ObjectName, (string?)null).Message,
        _ => false,
    };

    /// <summary>True when the method that threw <paramref name="e"/> is in an Olympus namespace (our own throw site, so its text was written for the user).</summary>
    private static bool ThrownByOurCode(Exception e) => IsOlympus(e.TargetSite?.DeclaringType);

    /// <summary>True for one of the app's own message types (for example <c>SimulationStorageException</c>), wherever it surfaces.</summary>
    private static bool IsOurType(Exception e) => IsOlympus(e.GetType());

    private static bool IsOlympus(Type? type) => type?.Namespace is { } ns && ns.StartsWith("Olympus", StringComparison.Ordinal);
}
