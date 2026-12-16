using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Site Map window (glossary: Site Map), one at a time, over the main window. Esc steps back (placing mode, then the offer of
/// the next site, then the window); Ctrl+S is Save Location. Sign-out closes it (<see cref="CloseAll"/>), so also a restored
/// backup or joining a sync service; the idle lock hides it like every other window, which stops Find All Missing and keeps a marker not yet saved.
/// </summary>
public partial class SiteMapWindow : ShadUI.Window
{
    /// <summary>The part of the main window it opens at.</summary>
    internal const double OwnerShare = 0.9;

    public SiteMapWindow()
    {
        InitializeComponent();
        UiScaleService.FollowScale(this, ScaleHost, ApplyMinimumSize);
        Opened += (_, _) => ApplyMinimumSize(UiScaleService.CurrentScale);
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        // Esc last of all: an open list, a menu or a count mark that is spread out takes it first.
        AddHandler(KeyDownEvent, OnKeyDownAfterContent, RoutingStrategies.Bubble);
    }

    private SiteMapViewModel? Model => DataContext as SiteMapViewModel;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && !change.GetNewValue<bool>()) Model?.OnCovered();   // the idle lock hides the window
    }

    private void ApplyMinimumSize(double scale)
    {
        var screen = (IsVisible ? Screens.ScreenFromWindow(this) : null)
                     ?? (Owner is Window owner ? owner.Screens.ScreenFromWindow(owner) : null);
        (MinWidth, MinHeight) = DicomViewerWindow.MinimumSize(screen?.WorkingArea.Size, screen?.Scaling ?? 1, scale);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (KeyMap.CloseWindow.Matches(e.Key, e.KeyModifiers))
        {
            e.Handled = true;
            Close();
        }
        else if (KeyMap.DialogSave.Matches(e.Key, e.KeyModifiers) && Model is { IsPlacing: true } map)
        {
            e.Handled = true;
            map.SaveLocationCommand.Execute(null);
        }
    }

    private void OnKeyDownAfterContent(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None) return;
        e.Handled = true;
        if (Model?.StepBack() != true) Close();
    }

    /// <summary>The Site Map window open now, if any.</summary>
    internal static SiteMapWindow? OpenNow { get; private set; }

    /// <summary>Brings the open window to the front with its sites read again; false when none is open.</summary>
    public static bool TryActivate()
    {
        if (OpenNow is not { } window) return false;
        window.Model?.ReadAgain();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
        return true;
    }

    /// <summary>Shows <paramref name="map"/> in the window, at <see cref="OwnerShare"/> of the main window's size when there is one.</summary>
    public static SiteMapWindow Show(SiteMapViewModel map)
    {
        CloseAll();
        var owner = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        var window = new SiteMapWindow { DataContext = map, Width = 1200, Height = 800 };
        if (owner is not null)
        {
            var screen = owner.Screens.ScreenFromWindow(owner);
            (window.Width, window.Height) = DicomViewerWindow.InitialSize(owner.Bounds.Size, screen?.WorkingArea.Size, screen?.Scaling ?? 1,
                UiScaleService.CurrentScale, OwnerShare);
        }

        map.CloseRequested += window.Close;
        window.Closed += (_, _) =>
        {
            map.CloseRequested -= window.Close;
            if (ReferenceEquals(OpenNow, window)) OpenNow = null;
            map.Close();
        };
        OpenNow = window;
        if (owner is { IsVisible: true }) window.Show(owner);
        else window.Show();
        return window;
    }

    /// <summary>Closes the window (on sign-out, while the account that opened it is still signed in). A marker not saved is dropped.</summary>
    public static void CloseAll() => OpenNow?.Close();
}
