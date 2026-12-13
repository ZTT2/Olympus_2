using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>
/// The shell's Focus mode layer (glossary: Focus mode): a screen a page shows in place (the Site Workspace's testing screen,
/// SWS-03) is moved here while Focus mode is on, so it covers the whole window, sidebar and header included; the window goes
/// full screen with it. <see cref="Show"/> takes the screen's view model (the app's view locator makes its view); <see cref="Clear"/>
/// gives it back to its page. One screen at a time.
/// </summary>
public sealed partial class FocusLayer : ObservableObject
{
    /// <summary>The one layer of the app's shell (HomeView draws it above everything).</summary>
    public static FocusLayer Shared { get; } = new();

    /// <summary>The screen on the layer; null hides the layer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    private object? _content;

    public bool IsShown => Content is not null;

    /// <summary>Puts <paramref name="screen"/> on the layer.</summary>
    public void Show(object screen) => Content = screen;

    /// <summary>Takes <paramref name="screen"/> off the layer (another screen on it is left alone).</summary>
    public void Clear(object? screen)
    {
        if (screen is not null && ReferenceEquals(Content, screen)) Content = null;
    }
}
