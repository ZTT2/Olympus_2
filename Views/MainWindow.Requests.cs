using Avalonia.Controls;
using Avalonia.Threading;
using Olympus_2.Services;

namespace Olympus_2.Views;

/// <summary>What a second start of Olympus asks this window for (Q85, Q86).</summary>
public partial class MainWindow
{
    /// <summary>Takes the requests of later starts; they come on a worker thread.</summary>
    internal void TakeRequests(AppInstance? instance) => instance?.Handle(request => Dispatcher.UIThread.Post(() => Take(request)));

    internal void Take(AppRequest request) => ComeForward();

    /// <summary>Brings the window to the front, out of the taskbar when it is minimised.</summary>
    internal void ComeForward()
    {
        if (!IsVisible) return;   // the wall display hides it; it comes back by itself
        if (WindowState == WindowState.Minimized)
            WindowState = UiScaleService.Settings.StartFullScreen ? WindowState.FullScreen : WindowState.Maximized;
        Activate();
        TaskbarFlash.Flash(this);
    }
}
