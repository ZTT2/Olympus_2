using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// Filter bar (standards S2 and S3, glossary: Filter bar): the one row under a list page's header, in the standard order: the
/// search box on the left, the filter chips with Clear all, then on the right the result count, the view switch and sort. While
/// more than one row is selected it becomes the bulk-action bar: "3 selected", the page's <see cref="BulkActions"/> and Clear
/// selection. All of its state is a <see cref="FilterBarState"/> on the page view model (<see cref="State"/>); the look is the
/// control theme in <c>Controls/FilterBar.axaml</c> and the FND-04 block of <c>Styles/Controls.axaml</c>.
/// <para>Use: <c>&lt;controls:FilterBar x:Name="Filters" State="{Binding Filters}" Watermark="Filter units"&gt;</c>, and on the panel
/// that holds the list <c>controls:ListShortcuts.FilterBox="{Binding #Filters}"</c> so Ctrl+F goes to its search box. Keys in the
/// search box: Enter applies the search at once; Esc empties a box that has text. A choice chip opens a menu of its values with
/// Any at the top.</para>
/// </summary>
public class FilterBar : TemplatedControl
{
    public static readonly StyledProperty<FilterBarState?> StateProperty =
        AvaloniaProperty.Register<FilterBar, FilterBarState?>(nameof(State));

    public static readonly StyledProperty<string> WatermarkProperty =
        AvaloniaProperty.Register<FilterBar, string>(nameof(Watermark), "Filter");

    public static readonly StyledProperty<string> SearchTipProperty =
        AvaloniaProperty.Register<FilterBar, string>(nameof(SearchTip), KeyMap.Tip("Filter the list", KeyMap.Filter));

    public static readonly StyledProperty<object?> BulkActionsProperty =
        AvaloniaProperty.Register<FilterBar, object?>(nameof(BulkActions));

    private TextBox? _searchBox;
    private Grid? _filterRow;
    private Control? _chipRow;
    private Panel? _chipLine;
    private bool _chipsBelow;
    // The width the chips moved below at: they only come back at a wider width, so one width never flips them back and forth.
    private double _belowAtWidth;

    /// <summary>The page's filter state (search, chips, view modes, sort, selection count).</summary>
    public FilterBarState? State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>The search box's placeholder: "Filter units".</summary>
    public string Watermark
    {
        get => GetValue(WatermarkProperty);
        set => SetValue(WatermarkProperty, value);
    }

    /// <summary>The search box's tooltip: what it searches, with its key ("Filter by name, make or serial (Ctrl+F)").</summary>
    public string SearchTip
    {
        get => GetValue(SearchTipProperty);
        set => SetValue(SearchTipProperty, value);
    }

    /// <summary>The bulk-action bar's buttons (Secondary, Destructive last), shown while more than one row is selected.</summary>
    public object? BulkActions
    {
        get => GetValue(BulkActionsProperty);
        set => SetValue(BulkActionsProperty, value);
    }

    /// <summary>Puts the focus in the search box with its text selected (Ctrl+F); false when the box is not on screen.</summary>
    public bool FocusSearch()
    {
        if (_searchBox is not { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } box) return false;
        box.Focus();
        box.SelectAll();
        return true;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _searchBox?.RemoveHandler(KeyDownEvent, OnSearchKeyDown);
        _searchBox = e.NameScope.Find<TextBox>("PART_SearchBox");
        // Tunnel: seen before the text box's own key handling.
        _searchBox?.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        _filterRow = e.NameScope.Find<Grid>("PART_FilterRow");
        _chipRow = e.NameScope.Find<Control>("PART_ChipRow");
        _chipLine = e.NameScope.Find<Panel>("PART_ChipLine");
        _chipsBelow = false;
    }

    /// <summary>
    /// The chips sit between the search box and the count while they fit there in one or two lines. When the space left is so
    /// narrow that they would take more (a narrow window with a view switch and sort), they move to a line of their own under the
    /// row, across its full width; they come back once they fit in one line beside the search box again, and only at a wider
    /// width than the one they moved at, so the row cannot flip back and forth. Decided in the measure pass, so the page is laid
    /// out once with the chips in place.
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        if (_filterRow is null || _chipRow is null || _chipLine is null || _searchBox is null || double.IsInfinity(availableSize.Width))
            return size;
        var width = availableSize.Width;
        var line = _searchBox.DesiredSize.Height;
        if (line <= 0) return size;
        // A bar in a narrow pane (not twice its search box wide) keeps the chips beside the box: there is no room for a line of them.
        if (!_chipsBelow && width >= _searchBox.DesiredSize.Width * 2 && _chipRow.DesiredSize.Height > line * 1.6)
        {
            PlaceChips(below: true);
            _belowAtWidth = width;
            size = base.MeasureOverride(availableSize);
        }
        else if (_chipsBelow && width > _belowAtWidth && _chipRow.DesiredSize.Height < line * 1.5)
        {
            var others = _filterRow.Children.Where(c => c.IsVisible).ToList();
            var inline = width - others.Sum(c => c.DesiredSize.Width) - _filterRow.ColumnSpacing * others.Count;
            if (inline >= _chipRow.DesiredSize.Width)
            {
                PlaceChips(below: false);
                size = base.MeasureOverride(availableSize);
            }
        }
        return size;
    }

    // The chips move between the row's chip column and their own line under the row (not a span across the row's columns: a wrap
    // panel spanning star and auto columns sends the grid's layout round in a loop).
    private void PlaceChips(bool below)
    {
        _chipsBelow = below;
        if (below)
        {
            _filterRow!.Children.Remove(_chipRow!);
            _chipLine!.Children.Add(_chipRow!);
        }
        else
        {
            _chipLine!.Children.Remove(_chipRow!);
            _filterRow!.Children.Add(_chipRow!);
        }
        _chipLine.IsVisible = below;
    }

    public FilterBar()
    {
        // A choice chip's button (class FilterChoice) opens its menu; built here so it closes itself after a pick.
        AddHandler(Button.ClickEvent, OnButtonClick);
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (State is not { } state) return;
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            state.CommitSearch();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && !string.IsNullOrEmpty(state.SearchText))
        {
            state.SearchText = string.Empty;
            state.CommitSearch();
            e.Handled = true;
        }
    }

    private void OnButtonClick(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not Button { DataContext: FilterChip { IsChoice: true } chip } button || !button.Classes.Contains("FilterChoice")) return;
        MenuFor(chip).ShowAt(button);
        e.Handled = true;
    }

    /// <summary>A choice chip's menu: Any, then each value; the current one is checked.</summary>
    internal static MenuFlyout MenuFor(FilterChip chip)
    {
        var pictures = chip.Key == SiteGroupFilter.Key && SiteGroupImageCache.HasAny;
        var items = new[] { (Text: "Any", Value: (string?)null, Level: 1) }
            .Concat(chip.Choices.Select(o => (o.Text, Value: (string?)o.Value, o.Level)))
            .Select(o => new MenuItem
            {
                Header = pictures ? WithPicture(o.Value, o.Text, o.Level) : o.Level == 1 ? o.Text : new TextBlock { Text = o.Text, Margin = Views.TreeIndent.Of(o.Level) },
                [AutomationProperties.NameProperty] = o.Text,
                Command = chip.ChooseCommand,
                CommandParameter = o.Value,
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = chip.Value == o.Value
            })
            .ToList();
        return new MenuFlyout { ItemsSource = items, Placement = PlacementMode.BottomEdgeAlignedLeft };
    }

    /// <summary>A site group in the menu with its picture before its name; a group without one keeps the place.</summary>
    private static StackPanel WithPicture(string? groupKey, string text, int level)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = Views.TreeIndent.Of(level) };
        line.Bind(StackPanel.SpacingProperty, line.GetResourceObservable("SpaceSm"));
        var picture = new SiteGroupImageView { GroupKey = groupKey, KeepsPlace = true };
        picture.Bind(SiteGroupImageView.SizeProperty, line.GetResourceObservable("IconSizeMd"));
        line.Children.Add(picture);
        line.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return line;
    }
}
