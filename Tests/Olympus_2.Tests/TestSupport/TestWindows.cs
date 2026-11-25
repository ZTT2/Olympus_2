using Avalonia.Controls;
using Avalonia.Threading;

namespace Olympus_2.Tests.TestSupport;

/// <summary>Shows content in a headless window and runs the queued UI jobs, so the content is laid out.</summary>
public static class TestWindows
{
    public static Window Show(object? content, double width, double height)
    {
        var window = new Window { Width = width, Height = height, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }
}
