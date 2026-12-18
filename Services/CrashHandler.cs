using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Olympus_2.Services;

/// <summary>
/// Catches errors nothing else handled: logs them (with the stack trace) to the Logs folder, saves the open
/// test as a draft when there is one, and shows a short message instead of closing the app. Installed only
/// in the desktop app (not in the headless test runner).
/// </summary>
public static class CrashHandler
{
    /// <summary>More than this many UI errors within <see cref="BurstWindow"/> means the app can't recover: let it close.</summary>
    private const int BurstLimit = 5;
    private static readonly TimeSpan BurstWindow = TimeSpan.FromSeconds(10);

    private static readonly object Gate = new();
    private static object? _draftOwner;
    private static Func<string?>? _draftSaver;
    private static DateTime _burstStart;
    private static int _burstCount;
    private static bool _showingMessage;
    private static bool _installed;

    /// <summary>
    /// Registers what to save if Olympus fails while a test is open (the testing dialog registers itself).
    /// <paramref name="save"/> saves the draft and returns a description, or null when nothing was saved.
    /// </summary>
    public static void RegisterDraftSaver(object owner, Func<string?> save)
    {
        lock (Gate)
        {
            _draftOwner = owner;
            _draftSaver = save;
        }
    }

    public static void UnregisterDraftSaver(object owner)
    {
        lock (Gate)
        {
            if (!ReferenceEquals(_draftOwner, owner)) return;
            _draftOwner = null;
            _draftSaver = null;
        }
    }

    public static bool HasDraftSaver
    {
        get
        {
            lock (Gate) return _draftSaver is not null;
        }
    }

    public static void Install()
    {
        if (_installed) return;
        _installed = true;

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            LogService.Error(e.IsTerminating ? "Fatal error: Olympus is closing" : "Unhandled error",
                e.ExceptionObject as Exception);
            TrySaveDraft();
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            LogService.Error("Unobserved error in a background task", e.Exception);
            e.SetObserved();
        };

        Dispatcher.UIThread.UnhandledException += OnUiThreadException;
    }

    private static void OnUiThreadException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogService.Error("Unhandled error on the UI thread", e.Exception);
        var draft = TrySaveDraft();

        var now = DateTime.UtcNow;
        if (now - _burstStart > BurstWindow)
        {
            _burstStart = now;
            _burstCount = 0;
        }

        // A handler that keeps failing would otherwise flood the screen with messages: let it close.
        if (++_burstCount > BurstLimit)
        {
            LogService.Error("Too many errors in a row: Olympus is closing");
            return;
        }

        e.Handled = true;
        // The release smoke test (B3.14) records the error (the log line above) and goes on: no message box waits for a click.
        if (ReleaseSmoke.IsRunning) return;
        ShowMessage(e.Exception, draft);
    }

    /// <summary>Saves the registered draft, if any; returns what was saved. Never throws.</summary>
    public static string? TrySaveDraft()
    {
        Func<string?>? saver;
        lock (Gate) saver = _draftSaver;
        if (saver is null) return null;
        try
        {
            var saved = saver();
            if (saved is not null) LogService.Info($"Saved the open test after an error: {saved}");
            return saved;
        }
        catch (Exception e)
        {
            LogService.Error("Could not save the open test after an error", e);
            return null;
        }
    }

    /// <summary>The message shown after an error (kept separate so it can be tested).</summary>
    public static string MessageFor(Exception error, string? savedDraft) =>
        "Olympus ran into a problem and couldn't finish what it was doing. You can keep working, but if something " +
        "looks wrong, close and reopen Olympus." + Environment.NewLine + Environment.NewLine +
        (savedDraft is null ? "" : $"Your open test was saved as a draft ({savedDraft})." + Environment.NewLine + Environment.NewLine) +
        $"Details were written to the log: {LogService.CurrentFile}" + Environment.NewLine + Environment.NewLine +
        $"{error.GetType().Name}: {error.Message}";

    private static void ShowMessage(Exception error, string? savedDraft)
    {
        if (_showingMessage) return;
        try
        {
            _showingMessage = true;
            var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

            var window = CreateMessageWindow(MessageFor(error, savedDraft), owner, AppResource);
            window.Closed += (_, _) => _showingMessage = false;

            if (owner is { IsVisible: true }) _ = window.ShowDialog(owner);
            else window.Show();
        }
        catch (Exception e)
        {
            _showingMessage = false;
            LogService.Error("Could not show the error message", e);
        }
    }

    /// <summary>Width of the message at the 2560 × 1440 reference canvas; the window is this times the UI scale.</summary>
    internal const double MessageContentWidth = 880;

    private const string IconUri = "avares://Olympus_2/Assets/Icons/Olympus Icon.ico";

    /// <summary>A resource of the running app for its current theme, or null (no app, or the key isn't there).</summary>
    internal static object? AppResource(string key) =>
        Application.Current is { } app && app.TryGetResource(key, app.ActualThemeVariant, out var value) ? value : null;

    /// <summary>
    /// Builds the error window in code (a plain window, not a ShadUI one, so it needs no window template from the theme)
    /// so it still appears when the app is in a bad state. Every theme value comes from <paramref name="resource"/> and
    /// falls back to a fixed value when it is missing, of the wrong type, or the lookup throws.
    /// </summary>
    internal static Window CreateMessageWindow(string message, Window? owner, Func<string, object?> resource)
    {
        T Token<T>(string key, T fallback)
        {
            try
            {
                return resource(key) is T value ? value : fallback;
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        var foreground = Token<IBrush>("ForegroundColor", new SolidColorBrush(Color.FromArgb(0xFF, 0xE7, 0xEE, 0xEE)));
        var background = Token<IBrush>("WindowBackgroundColor", new SolidColorBrush(Color.FromArgb(0xFF, 0x0E, 0x14, 0x16)));

        var text = new SelectableTextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Foreground = foreground,
            FontSize = Token("FontSizeBody", 22d)
        };
        var openLogs = new Button { Content = "Open Log Folder", Classes = { "Outline" } };
        var close = new Button { Content = "Continue", Classes = { "Primary" } };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = Token("SpaceMd", 8d)
        };
        buttons.Children.Add(openLogs);
        buttons.Children.Add(close);

        var panel = new StackPanel { Margin = Token("PagePadding", new Thickness(24)), Spacing = Token("SpaceLg", 20d) };
        panel.Children.Add(text);
        panel.Children.Add(buttons);

        // Drawn at the main window's UI scale, like every other window; unscaled if that can't be read.
        var host = new LayoutTransformControl { Child = panel };
        var scale = 1.0;
        try
        {
            var current = UiScaleService.CurrentScale;
            if (current > 0 && !double.IsInfinity(current))
            {
                UiScaleService.ApplyScale(host, current);
                scale = current;
            }
        }
        catch (Exception e)
        {
            LogService.Warn("Could not read the UI scale for the error message", e);
        }

        var window = new Window
        {
            Title = "Olympus: something went wrong",
            Width = MessageContentWidth * scale,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            Background = background,
            Foreground = foreground,
            Icon = LoadIcon(owner),
            Content = host
        };
        close.Click += (_, _) => window.Close();
        openLogs.Click += async (_, _) => await LauncherService.OpenFolderAsync(window, LogService.Folder);
        return window;
    }

    /// <summary>The app icon: the main window's, else loaded from the app's assets; null (the platform default) if neither works.</summary>
    private static WindowIcon? LoadIcon(Window? owner)
    {
        try
        {
            return owner?.Icon ?? new WindowIcon(AssetLoader.Open(new Uri(IconUri)));
        }
        catch (Exception e)
        {
            LogService.Warn("Could not load the app icon for the error message", e);
            return null;
        }
    }
}
