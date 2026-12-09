using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Olympus_2.Views.Simulation.Panels;

/// <summary>
/// The job strip of a running acquisition (step 6.6a); see the markup. In a window shorter than <see cref="CompactBelowHeight"/> it is
/// one line (T3), so the image keeps its height budget while a job runs in every workspace.
/// </summary>
public partial class JobStrip : UserControl
{
    /// <summary>
    /// The window height (logical px) below which the strip is one line: the laptop screen at scale 1 (1366 × 768) is below it, the
    /// app's clamped 0.6 scale on that screen (≈ 1280 high) and anything taller are not (our choice: the 6.10c layout test's sizes).
    /// </summary>
    public const double CompactBelowHeight = 1000;

    public static readonly StyledProperty<bool> IsCompactProperty = AvaloniaProperty.Register<JobStrip, bool>(nameof(IsCompact));

    private TopLevel? _topLevel;

    public JobStrip()
    {
        InitializeComponent();
        Arrange(compact: false);
    }

    /// <summary>The one-line arrangement (set from the window's height).</summary>
    public bool IsCompact
    {
        get => GetValue(IsCompactProperty);
        set => SetValue(IsCompactProperty, value);
    }

    // The window is followed only while the strip is on screen, so a workspace view switched away is not kept alive by it.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is null) return;
        _topLevel.PropertyChanged += OnTopLevelPropertyChanged;
        IsCompact = IsShort(_topLevel.ClientSize.Height);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_topLevel is not null) _topLevel.PropertyChanged -= OnTopLevelPropertyChanged;
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnTopLevelPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TopLevel.ClientSizeProperty && _topLevel is not null) IsCompact = IsShort(_topLevel.ClientSize.Height);
    }

    /// <summary>True for a window height (logical px) that gets the one-line strip.</summary>
    internal static bool IsShort(double windowHeight) => windowHeight > 0 && windowHeight < CompactBelowHeight;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsCompactProperty) Arrange(change.GetNewValue<bool>());
    }

    /// <summary>
    /// Full: the stepper, the progress bar, then the stage and time, with Cancel beside them. One line: the stage, the progress bar, the
    /// time (trimmed, whole in its tooltip) and Cancel; the stepper stays (no steps shown) so a screen reader still hears each stage.
    /// </summary>
    private void Arrange(bool compact)
    {
        StripBorder.Classes.Set("Compact", compact);
        Place(JobStepper, 0, 0, compact ? 1 : 3);
        Place(JobProgress, compact ? 0 : 1, compact ? 1 : 0, compact ? 1 : 3);
        Place(JobStageText, compact ? 0 : 2, 0, 1);
        Place(JobTimeText, compact ? 0 : 2, compact ? 2 : 1, 1);
        JobStageText.TextWrapping = JobTimeText.TextWrapping = compact ? TextWrapping.NoWrap : TextWrapping.Wrap;
        JobTimeText.TextTrimming = compact ? TextTrimming.CharacterEllipsis : TextTrimming.None;
        // one row for the one line (empty rows would still add the row spacing), three for the full strip
        StripGrid.RowDefinitions = new RowDefinitions(compact ? "Auto" : "Auto,Auto,Auto");
        // the one line's stage and time share the room with the progress bar (trimmed, whole in their tooltips): as Auto columns their
        // whole text pushed Cancel past the strip's right edge, under the next column, at 1366 × 768 (review finding 2 of 6B: the hit-test)
        StripGrid.ColumnDefinitions = new ColumnDefinitions(compact ? "*,2*,*,Auto" : "Auto,*,Auto,Auto");
        JobStageText.TextTrimming = compact ? TextTrimming.CharacterEllipsis : TextTrimming.None;
        Grid.SetRowSpan(CancelJobButton, compact ? 1 : 3);
        DevicePillHost.IsVisible = !compact;
    }

    private static void Place(Control control, int row, int column, int columnSpan)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetColumnSpan(control, columnSpan);
    }
}
