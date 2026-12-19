using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Olympus_2.Services;

namespace Olympus_2.Views;

/// <summary>
/// The launch update on screen: shown instead of the main window when Olympus starts and the update feed has a newer
/// version. It downloads and installs that version, and Olympus starts again as the new version with no clicks.
/// Start Without Updating (or closing the window, a failure, or a download over <see cref="AppUpdateLaunch.DownloadTimeout"/>)
/// starts Olympus as it is; the background checks then finish the update later.
/// </summary>
public sealed class AppUpdateWindow : Window
{
    private readonly IAppUpdateBackend _backend;
    private readonly AppUpdateOffer _offer;
    private readonly Action _startOlympus;
    private readonly CancellationTokenSource _cancel = new();
    private readonly TextBlock _status;
    private readonly ProgressBar _progress;
    private readonly Button _skip;
    private bool _continued;

    public AppUpdateWindow(IAppUpdateBackend backend, AppUpdateOffer offer, Action startOlympus)
    {
        _backend = backend;
        _offer = offer;
        _startOlympus = startOlympus;

        Title = "Updating Olympus";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Application.Current?.TryFindResource("WindowBackdropBrush", out var brush) == true && brush is IBrush b
            ? b
            : Brushes.Black;
        try { Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Olympus_2/Assets/Icons/Olympus Icon.ico"))); }
        catch { /* no icon in a test run without the assets */ }

        _status = new TextBlock { Text = "Downloading…", Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
        _progress = new ProgressBar { Minimum = 0, Maximum = 100, Value = 0, Height = 6 };
        _skip = new Button { Content = "Start Without Updating", HorizontalAlignment = HorizontalAlignment.Right };
        _skip.Click += (_, _) => Skip();

        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = $"Updating Olympus to {offer.Version}",
                    FontSize = 16,
                    FontWeight = FontWeight.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                },
                new TextBlock
                {
                    Text = "Olympus starts again by itself when the update is installed. Your data is not changed.",
                    TextWrapping = TextWrapping.Wrap,
                },
                _progress,
                _status,
                _skip,
            },
        };

        // Closing the window does what Start Without Updating does: Olympus still starts.
        Closing += (_, e) =>
        {
            if (_continued) return;
            e.Cancel = true;
            Skip();
        };
    }

    /// <summary>The status line (tests read it).</summary>
    public string StatusText => _status.Text ?? string.Empty;

    /// <summary>Runs just before the install: the database snapshot for a roll back (B3.13; the app sets it, tests leave it null).</summary>
    public Action<AppUpdateOffer>? BeforeApply { get; init; }

    /// <summary>Runs before the download: keeps the installed package for a roll back (B3.13; the app sets it, tests leave it null).</summary>
    public Action<AppUpdateOffer>? BeforeDownload { get; init; }

    /// <summary>Downloads and installs the app update. Ends the process on success; otherwise starts Olympus as it is.</summary>
    public async Task RunAsync()
    {
        _cancel.CancelAfter(AppUpdateLaunch.DownloadTimeout);
        var outcome = await AppUpdateLaunch.InstallAsync(_backend, _offer,
            percent => Dispatcher.UIThread.Post(() => ShowProgress(percent)), _cancel.Token, BeforeApply, BeforeDownload);

        if (outcome == LaunchUpdateOutcome.Restarting)
        {
            // Velopack has already ended this process; a fake backend in tests lands here.
            _status.Text = "Installing… Olympus starts again in a moment.";
            _skip.IsEnabled = false;
            return;
        }

        Continue();
    }

    private void ShowProgress(int percent)
    {
        _progress.Value = Math.Clamp(percent, 0, 100);
        _status.Text = percent >= 100 ? "Installing… Olympus starts again in a moment." : $"Downloading… {percent}%";
        if (percent >= 100) _skip.IsEnabled = false;
    }

    private void Skip()
    {
        if (_continued || !_skip.IsEnabled) return;
        _status.Text = "Starting Olympus without the update…";
        _cancel.Cancel();
        // At once: a download that is slow to stop must not hold up the start (RunAsync then finds it cancelled).
        Continue();
    }

    private void Continue()
    {
        if (_continued) return;
        _continued = true;
        _startOlympus();
        Close();
    }
}
