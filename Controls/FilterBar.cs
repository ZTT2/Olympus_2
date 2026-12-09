using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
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
        var items = new[] { (Text: "Any", Value: (string?)null) }
            .Concat(chip.Options.Select(o => (Text: o, Value: (string?)o)))
            .Select(o => new MenuItem
            {
                Header = o.Text,
                Command = chip.ChooseCommand,
                CommandParameter = o.Value,
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = chip.Value == o.Value
            })
            .ToList();
        return new MenuFlyout { ItemsSource = items, Placement = PlacementMode.BottomEdgeAlignedLeft };
    }
}
