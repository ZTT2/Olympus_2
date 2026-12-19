using System;
using System.Net.Http;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Olympus.Browser.Services;
using Olympus.Browser.ViewModels;
using Olympus.Browser.Views;
using Olympus.Look;

namespace Olympus.Browser;

public sealed partial class App : Application
{
    /// <summary>The page's address in the browser, set before the app starts.</summary>
    public static string? PageAddress { get; set; }

    /// <summary>Runs with the shell when the app has started (<c>Program</c>: the browser's Back button).</summary>
    public static Action<ShellViewModel>? Started { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        BrowserIcons.Install();
        LookResources.Install(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            var http = new HttpClient { BaseAddress = ServiceAddress.From(PageAddress) };
            var shell = new ShellViewModel(http, TimeProvider.System);
            single.MainView = new ShellView { DataContext = shell };
            // The account's language (B3.10) came with its dashboard: the views are built again from the new text.
            ClientText.Changed += (_, _) => Dispatcher.UIThread.Post(() => single.MainView = new ShellView { DataContext = shell });
            Started?.Invoke(shell);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
