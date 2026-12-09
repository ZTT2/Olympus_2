using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// The small "Updated just now" note (feedback kit, FND-05; SHL-02): how fresh a page's data is. A kept page
/// (<see cref="IKeptPage"/>) is shown at once on return and reads again in the background; this note says "Updating…" while
/// it reads and then "Updated just now", "Updated 5 min ago", "Updated at 14:02" (<see cref="LoadState.Freshness"/>). Hidden
/// before the first load. Write <c>&lt;controls:UpdatedNote State="{Binding Loading}" /&gt;</c> in the page header's
/// right-hand side, before the actions. A caption in the muted colour (<c>Controls/Feedback.axaml</c>).
/// </summary>
public class UpdatedNote : TextBlock
{
    /// <summary>How often the note's "5 min ago" is worked out again while it is on screen.</summary>
    internal static readonly TimeSpan Tick = TimeSpan.FromSeconds(30);

    public static readonly StyledProperty<LoadState?> StateProperty =
        AvaloniaProperty.Register<UpdatedNote, LoadState?>(nameof(State));

    private DispatcherTimer? _timer;

    public UpdatedNote()
    {
        Classes.Add("Caption");
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        Update();
    }

    /// <summary>The page's loads (<c>ViewModelBase.Loading</c>).</summary>
    public LoadState? State { get => GetValue(StateProperty); set => SetValue(StateProperty, value); }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != StateProperty) return;
        if (change.OldValue is LoadState old) old.PropertyChanged -= StateChanged;
        if (change.NewValue is LoadState state) state.PropertyChanged += StateChanged;
        Update();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _timer ??= new DispatcherTimer(Tick, DispatcherPriority.Background, (_, _) => Update());
        _timer.Start();
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer?.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void StateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LoadState.IsLoading) or nameof(LoadState.LastLoaded)) Update();
    }

    private void Update()
    {
        var text = State is { } state ? LoadState.Freshness(state.LastLoaded, state.IsLoading, DateTime.Now) : string.Empty;
        Text = text;
        IsVisible = text.Length > 0;
    }
}
