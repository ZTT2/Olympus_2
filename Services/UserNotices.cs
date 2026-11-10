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

    /// <summary>Tells the user something went wrong that they would otherwise not see.</summary>
    public static void Warn(string title, string message) => Raised?.Invoke(title, message);
}
