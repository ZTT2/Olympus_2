using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>
/// The sign-in skeleton (SHL-02, left by FND-05/06): at sign-in the shell draws first with a skeleton where the page goes, and the
/// start page is built and loaded after that first frame. Tests (work inline) open the start page at once, as before.
/// </summary>
public partial class HomeViewModel
{
    /// <summary>The start page is being opened after sign-in: the page area shows a skeleton.</summary>
    [ObservableProperty] private bool _isStartingPage;

    /// <summary>Opens the start page after the shell's first frame in the app; at once where work runs inline (tests).</summary>
    public void ShowStartPageAfterFirstFrame()
    {
        if (Loader.RunHeavyInline)
        {
            ShowStartPage();
            return;
        }
        IsStartingPage = true;
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                ShowStartPage();
            }
            finally
            {
                IsStartingPage = false;
            }
        }, DispatcherPriority.Background);
    }
}
