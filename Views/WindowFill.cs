using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Olympus_2.Views;

/// <summary>
/// Sizes a full-window dialog's card to the window's content area (below the window's own title bar and caption buttons), less a
/// margin on each side: the testing dialog (<see cref="TestSessionEditorView"/>) and the survey (<see cref="SiteSurveyView"/>). The
/// dialog is shown over a page's dialog host, which covers only the page area (not the sidebar or the header), so while it is open
/// that host is stretched over the content area (and the clipping of its ancestors is turned off). The stretch is set at
/// animation priority over the host's own margin and clipping, so putting it back removes it and the host's own values (local or
/// from a style) show again. Without a host (a test window) the window is the area. The card's design-time size stays as the size
/// until the area is known.
/// </summary>
internal sealed class WindowFill
{
    private readonly Control _view;
    private readonly Control _card;

    /// <param name="view">The dialog's view (its ancestors are searched for the dialog host).</param>
    /// <param name="card">The control sized to the area.</param>
    public WindowFill(Control view, Control card)
    {
        _view = view;
        _card = card;
    }

    /// <summary>The gap around the card; null: the <c>EditorWindowMargin</c> resource (focus mode sets 0). Call <see cref="Refit"/> after a change.</summary>
    public double? Margin { get; set; }

    /// <summary>
    /// Fits the card again (after <see cref="Margin"/> changed), once the layout has run: a fit while the host's stretch still waits
    /// for layout would stretch it twice.
    /// </summary>
    public void Refit() => Dispatcher.UIThread.Post(Fit, DispatcherPriority.Background);

    /// <summary>The area the dialog is shown over: the page's dialog host, else the window.</summary>
    private Control? _area;

    /// <summary>True once the dialog is closing: the host is put back and not stretched again.</summary>
    private bool _closing;

    /// <summary>The host's stretched margin (an animation-priority value; disposing it puts the host's own margin back), or null.</summary>
    private IDisposable? _stretch;

    /// <summary>The ancestors' clipping turned off so the host can reach past the page area (disposing each turns it back on).</summary>
    private readonly List<IDisposable> _unclipped = new();

    /// <summary>
    /// How long the host stays stretched after the dialog starts closing: ShadUI's DialogHost fades the dialog and its backdrop
    /// out over 0.2 s and then takes the dialog off the screen, which puts the host back (on detach); this is the fallback should
    /// that not happen. Not at once, so the backdrop does not jump back to the page area while it fades. Zero: at once.
    /// </summary>
    internal static TimeSpan RestoreDelay { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>The view is on screen: finds its area and fits the card to it, and again whenever the area changes size.</summary>
    public void Attach()
    {
        Detach();
        _closing = false;
        // The dialog host covers the page area (not the sidebar); without one (a test window) the window is the area.
        _area = _view.FindAncestorOfType<ShadUI.DialogHost>() ?? (Control?)TopLevel.GetTopLevel(_view);
        if (_area is null) return;
        _area.PropertyChanged += OnAreaPropertyChanged;
        Fit();
    }

    /// <summary>The view left the screen: the host goes back at once (ShadUI takes the dialog off once its fade-out is over).</summary>
    public void Detach()
    {
        if (_area is not null) _area.PropertyChanged -= OnAreaPropertyChanged;
        RestoreHost(now: true);
        _area = null;
    }

    /// <summary>The dialog is closing: the host goes back after <see cref="RestoreDelay"/> and is not stretched again.</summary>
    public void Closing()
    {
        _closing = true;
        RestoreHost(now: false);
    }

    private void OnAreaPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.BoundsProperty || e.Property == TopLevel.ClientSizeProperty) Fit();
    }

    private void Fit()
    {
        if (_area is null || _closing) return;
        var margin = Margin ?? (_view.TryFindResource("EditorWindowMargin", out var m) && m is double d ? d : 24);
        var size = _area is TopLevel top ? top.ClientSize : _area.Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0) return;
        if (_area is not TopLevel && ContentAreaIn(_area) is { } content &&
            (content.X < -0.5 || content.Y < -0.5 || content.Right > size.Width + 0.5 || content.Bottom > size.Height + 0.5))
        {
            // Stretch the host over the content area; the size change calls this again, then with the content area as the area.
            var now = _area.Margin;
            Unclip();
            var previous = _stretch;
            _stretch = _area.SetValue(Layoutable.MarginProperty, new Thickness(now.Left + content.X, now.Top + content.Y,
                now.Right - (content.Right - size.Width), now.Bottom - (content.Bottom - size.Height)), BindingPriority.Animation);
            previous?.Dispose();
            return;
        }

        _card.Width = Math.Max(640, size.Width - 2 * margin);
        _card.Height = Math.Max(480, size.Height - 2 * margin);
    }

    private void Unclip()
    {
        if (_area is null) return;
        foreach (var visual in _area.GetVisualAncestors())
        {
            if (visual is TopLevel) break;
            if (!visual.ClipToBounds) continue;
            if (visual.SetValue(Visual.ClipToBoundsProperty, false, BindingPriority.Animation) is { } undo) _unclipped.Add(undo);
        }
    }

    /// <summary>Puts the page's dialog host back over the page area, <paramref name="now"/> or after <see cref="RestoreDelay"/>; once.</summary>
    private void RestoreHost(bool now)
    {
        var stretch = _stretch;
        var clips = _unclipped.ToList();
        _stretch = null;
        _unclipped.Clear();
        if (stretch is null && clips.Count == 0) return;
        void Restore()
        {
            stretch?.Dispose();
            foreach (var clip in clips) clip.Dispose();
        }

        if (now || RestoreDelay <= TimeSpan.Zero) Restore();
        else DispatcherTimer.RunOnce(Restore, RestoreDelay);
    }

    /// <summary>
    /// The window's content area in the coordinates of <paramref name="area"/>: the window's Content (the app's whole page, below
    /// a title bar drawn by the window's template), else the client area. Null when it cannot be worked out.
    /// </summary>
    internal static Rect? ContentAreaIn(Visual area)
    {
        if (TopLevel.GetTopLevel(area) is not { } top || top.ClientSize.Width <= 0) return null;
        var (from, size) = top is ContentControl { Content: Visual content } && content.Bounds.Width > 0 && content.Bounds.Height > 0
            ? (content, content.Bounds.Size)
            : ((Visual)top, top.ClientSize);
        if (from.TranslatePoint(new Point(0, 0), area) is not { } topLeft ||
            from.TranslatePoint(new Point(size.Width, size.Height), area) is not { } bottomRight) return null;
        var rect = new Rect(topLeft, bottomRight).Normalize();
        return rect.Width > 0 && rect.Height > 0 ? rect : null;
    }
}
