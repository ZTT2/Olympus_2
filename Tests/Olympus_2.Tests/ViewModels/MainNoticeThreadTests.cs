using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>A notice raised from a worker thread (a GPU lost mid-job) reaches the main window's toasts on the UI thread.</summary>
public class MainNoticeThreadTests
{
    [AvaloniaFact]
    public async Task A_warning_raised_on_a_worker_thread_is_shown_as_a_toast_on_the_UI_thread()
    {
        using var db = TestDatabase.Create();
        PageFactory factory;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            _ => new PageViewModel { PageName = name }
        });
        var main = new MainViewModel(factory);
        var (window, _) = DialogProbe.Show(main.Dialog, main.ToastManager);
        try
        {
            Assert.Equal(0, DialogProbe.ToastCount(window));

            await Task.Run(() => UserNotices.Warn("GPU turned off", "The GPU stays off."), TestContext.Current.CancellationToken);   // before the fix: throws on the worker thread

            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, DialogProbe.ToastCount(window));
        }
        finally
        {
            window.Close();
        }
    }
}
