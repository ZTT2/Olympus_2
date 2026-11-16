using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;

namespace Olympus_2.Controls;

/// <summary>
/// A numbered cell of the Simulation Notebook (plan §3.0, §3.9): a divider, then the cell's number in the gutter, its kind ("ACQUISITION")
/// and its title as a real heading (so a screen reader can jump from cell to cell), then the cell's content (the children written in
/// markup). Presentation only.
/// </summary>
public sealed class NotebookCell : StackPanel
{
    public static readonly StyledProperty<string?> NumberProperty =
        AvaloniaProperty.Register<NotebookCell, string?>(nameof(Number));

    public static readonly StyledProperty<string?> KindProperty =
        AvaloniaProperty.Register<NotebookCell, string?>(nameof(Kind));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<NotebookCell, string?>(nameof(Title));

    public static readonly StyledProperty<bool> ShowsHeadingProperty =
        AvaloniaProperty.Register<NotebookCell, bool>(nameof(ShowsHeading), defaultValue: true);

    /// <summary>The level of a cell's heading (the study's name in the header is the page's first level).</summary>
    public const int HeadingLevel = 2;

    /// <summary>The token of the gap between the cell's parts.</summary>
    public const string SpacingKey = "SpaceMd";

    private readonly TextBlock _number = new() { Classes = { "Hint" }, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly TextBlock _kind = new() { Classes = { "GroupLabel" } };
    private readonly TextBlock _title = new() { Classes = { "PanelTitle" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly Rectangle _divider = new() { Classes = { "HDivider" } };
    private readonly Grid _heading = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };

    public NotebookCell()
    {
        this.Bind(SpacingProperty, this.GetResourceObservable(SpacingKey));
        var titles = new StackPanel { Children = { _kind, _title } };
        _heading.Bind(Grid.ColumnSpacingProperty, _heading.GetResourceObservable(SpacingKey));
        Grid.SetColumn(titles, 1);
        _heading.Children.Add(_number);
        _heading.Children.Add(titles);
        AutomationProperties.SetHeadingLevel(_title, HeadingLevel);
        Children.Add(_divider);
        Children.Add(_heading);
        UpdateHeading();
    }

    /// <summary>The cell's number in the gutter ("§2").</summary>
    public string? Number
    {
        get => GetValue(NumberProperty);
        set => SetValue(NumberProperty, value);
    }

    /// <summary>What kind of cell it is ("Acquisition"); shown in capitals over the title.</summary>
    public string? Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>The cell's title ("How we scan it"): the heading.</summary>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The divider and the heading are shown (the Notebook's Result cell drops them under Focus Image, so the image has the room).</summary>
    public bool ShowsHeading
    {
        get => GetValue(ShowsHeadingProperty);
        set => SetValue(ShowsHeadingProperty, value);
    }

    /// <summary>The heading's text block (its accessible name reads the number, the kind and the title).</summary>
    public TextBlock Heading => _title;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == NumberProperty || change.Property == KindProperty || change.Property == TitleProperty) UpdateHeading();
        if (change.Property == ShowsHeadingProperty) _divider.IsVisible = _heading.IsVisible = change.GetNewValue<bool>();
    }

    private void UpdateHeading()
    {
        _number.Text = Number;
        _kind.Text = Kind?.ToUpperInvariant();
        _title.Text = Title;
        AutomationProperties.SetName(_title, string.Join(" ", new[] { Number, Kind, Title }.Where(s => !string.IsNullOrWhiteSpace(s))));
    }
}
