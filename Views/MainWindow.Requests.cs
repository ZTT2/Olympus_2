using Avalonia.Controls;
using Avalonia.Threading;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>What a second start of Olympus asks this window for (Q85, Q86).</summary>
public partial class MainWindow
{
    /// <summary>Takes the requests of later starts; they come on a worker thread.</summary>
    internal void TakeRequests(AppInstance? instance)
    {
        if (DataContext is MainViewModel main)
        {
            main.ComeForward = ComeForward;
            main.Take(AppStart.Request);   // this start came from the taskbar list itself
        }
        instance?.Handle(request => Dispatcher.UIThread.Post(() => Take(request)));
    }

    /// <summary>The window comes forward in each case: while it is locked or at sign-in the person sees what is needed first.</summary>
    internal void Take(AppRequest request)
    {
        ComeForward();
        (DataContext as MainViewModel)?.Take(request);
    }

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
