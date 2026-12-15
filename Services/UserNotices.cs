using System;

namespace Olympus_2.Services;

/// <summary>
/// A notice for the user that must outlive the page that raised it: a page being left can no longer show its own toast,
/// so it raises the notice here and the main window shows it. Nothing happens when nobody listens (tests, start-up).
/// </summary>
public static class UserNotices
{
    /// <summary>Raised with a title and a message; the main window shows a toast.</summary>
    public static event Action<string, string>? Raised;

    /// <summary>
    /// Raised with a title, a message and an optional action (e.g. a finished simulation job); the main window shows an
    /// information toast, with an Open button that runs the action when one is given. May be raised from any thread.
    /// </summary>
    public static event Action<string, string, Action?>? InfoRaised;

    /// <summary>Raised with the path of an export filed by Settings › Exports (Q17); the main window shows a toast with Open and Show in folder.</summary>
    public static event Action<string>? FileSavedRaised;

    public static void FileSaved(string path) => FileSavedRaised?.Invoke(path);

    /// <summary>Tells the user something went wrong that they would otherwise not see.</summary>
    public static void Warn(string title, string message) => Raised?.Invoke(title, message);

    /// <summary>Tells the user something they would otherwise miss (work that finished in the background); <paramref name="open"/> is the toast's Open button.</summary>
    public static void Info(string title, string message, Action? open = null) => InfoRaised?.Invoke(title, message, open);
}
