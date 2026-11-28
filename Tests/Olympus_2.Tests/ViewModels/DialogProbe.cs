using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Shows a page's <see cref="DialogManager"/> (and, when given, its <see cref="ToastManager"/>) in a window, so a test
/// can see whether a command opened a dialog or showed a toast. The host's own parts are counted when it is shown;
/// a dialog is open when the host holds more than that.
/// </summary>
internal static class DialogProbe
{
    private sealed class Baseline(int parts) { public int Parts { get; } = parts; }

    private static readonly ConditionalWeakTable<DialogHost, Baseline> Closed = new();

    private static int Parts(DialogHost host)
    {
        Dispatcher.UIThread.RunJobs();
        return host.GetVisualDescendants().Count();
    }

    public static (Window Window, DialogHost Host) Show(DialogManager manager, ToastManager? toasts = null)
    {
        var host = new DialogHost { Manager = manager };
        var grid = new Grid { Children = { host } };
        if (toasts is not null) grid.Children.Add(new ToastHost { Manager = toasts });
        var window = new Window { Width = 1600, Height = 1000, Content = grid };
        window.Show();
        Closed.Add(host, new Baseline(Parts(host)));
        return (window, host);
    }

    public static bool IsOpen(DialogHost host) => Parts(host) > Closed.GetOrCreateValue(host).Parts;

    /// <summary>The text of every toast the window's toast host is showing.</summary>
    public static IReadOnlyList<string> ToastTexts(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        return window.GetVisualDescendants()
            .Where(c => c.GetType().Name == "Toast")
            .SelectMany(t => t.GetVisualDescendants().OfType<TextBlock>())
            .Select(t => t.Text ?? string.Empty)
            .Where(s => s.Length > 0)
            .ToList();
    }

    /// <summary>How many toasts the window's toast host is showing.</summary>
    public static int ToastCount(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        return window.GetVisualDescendants().Count(c => c.GetType().Name == "Toast");
    }
}
