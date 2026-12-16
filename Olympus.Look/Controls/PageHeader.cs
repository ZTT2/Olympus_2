using System;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Lucide.Avalonia;

namespace Olympus.Look;

/// <summary>
/// Page header (FND-01, standards S1): the one header every page starts with, in the desktop app (its subclass adds the key map) and in
/// the browser client. The look is the control theme in
/// <c>Controls/PageHeader.axaml</c>, drawn on the <c>Border.PageBar</c> header bar (<c>Styles/HeaderBars.axaml</c>).
/// <para>Left: the <see cref="Title"/> (PageTitle), an optional scope chip beside it (standards S8: <see cref="ScopeText"/> for a
/// fixed scope such as "All sites", or <see cref="Scope"/> for a picker), the one-line <see cref="Lead"/> under it, and an
/// optional row under the lead (<c>Content</c>: the open record's name and state pill, a save-state line).</para>
/// <para>Right, in the fixed order: the ⋯ overflow (<see cref="MenuItems"/>, with Refresh (F5) first when
/// <see cref="RefreshCommand"/> is set), the <see cref="Secondary"/> buttons, then exactly one Primary button
/// (<see cref="PrimaryText"/>, <see cref="PrimaryIcon"/>, <see cref="PrimaryCommand"/>) whose tooltip names its key
/// (<see cref="PrimaryKey"/>, a key map entry such as "Create" for Ctrl+N).</para>
/// <para>The header shows keys; it does not bind them. The page binds them where they work across the page, usually
/// <c>ListShortcuts.AddCommand</c> (the primary's Ctrl+N) and <c>ListShortcuts.ReloadCommand</c> (F5) on its root.</para>
/// </summary>
public class PageHeader : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<PageHeader, string?>(nameof(Title));

    public static readonly StyledProperty<string?> LeadProperty =
        AvaloniaProperty.Register<PageHeader, string?>(nameof(Lead));

    public static readonly StyledProperty<string?> ScopeTextProperty =
        AvaloniaProperty.Register<PageHeader, string?>(nameof(ScopeText));

    public static readonly StyledProperty<object?> ScopeProperty =
        AvaloniaProperty.Register<PageHeader, object?>(nameof(Scope));

    public static readonly StyledProperty<object?> SecondaryProperty =
        AvaloniaProperty.Register<PageHeader, object?>(nameof(Secondary));

    public static readonly StyledProperty<ICommand?> RefreshCommandProperty =
        AvaloniaProperty.Register<PageHeader, ICommand?>(nameof(RefreshCommand));

    public static readonly StyledProperty<string?> PrimaryTextProperty =
        AvaloniaProperty.Register<PageHeader, string?>(nameof(PrimaryText));

    public static readonly StyledProperty<LucideIconKind> PrimaryIconProperty =
        AvaloniaProperty.Register<PageHeader, LucideIconKind>(nameof(PrimaryIcon), LucideIconKind.Plus);

    public static readonly StyledProperty<ICommand?> PrimaryCommandProperty =
        AvaloniaProperty.Register<PageHeader, ICommand?>(nameof(PrimaryCommand));

    public static readonly StyledProperty<string?> PrimaryKeyProperty =
        AvaloniaProperty.Register<PageHeader, string?>(nameof(PrimaryKey));

    public static readonly StyledProperty<string?> PrimaryTipProperty =
        AvaloniaProperty.Register<PageHeader, string?>(nameof(PrimaryTip));

    public static readonly DirectProperty<PageHeader, bool> HasOverflowProperty =
        AvaloniaProperty.RegisterDirect<PageHeader, bool>(nameof(HasOverflow), h => h.HasOverflow);

    public static readonly DirectProperty<PageHeader, string?> PrimaryToolTipProperty =
        AvaloniaProperty.RegisterDirect<PageHeader, string?>(nameof(PrimaryToolTip), h => h.PrimaryToolTip);

    private readonly MenuItem _refreshItem;
    private readonly Separator _refreshSeparator = new();
    private bool _hasOverflow;
    private string? _primaryToolTip;
    private Border? _bar;
    private Control? _hueIcon, _title, _actions, _content;
    private bool _stacked;

    public PageHeader()
    {
        _refreshItem = new MenuItem
        {
            Name = "PART_RefreshItem",
            Header = "Refresh",
            Icon = new LucideIcon { Kind = LucideIconKind.RefreshCw }
        };
        MenuItems.CollectionChanged += (_, _) => RebuildOverflow();
    }

    /// <summary>Subclasses of other apps draw as this one: one control theme, one set of styles.</summary>
    protected override Type StyleKeyOverride => typeof(PageHeader);

    /// <summary>The key shown beside Refresh in the ⋯ overflow; none unless the app has a key map.</summary>
    protected KeyGesture? RefreshGesture
    {
        get => _refreshItem.InputGesture;
        set => _refreshItem.InputGesture = value;
    }

    /// <summary>The Primary button's tooltip with its key (<see cref="PrimaryKey"/>); the app's key map words it.</summary>
    protected virtual string TipWithKey(string text, string key) => text;

    /// <summary>The page's name, as in the sidebar ("Test Equipment").</summary>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>One line under the title: what the page is for.</summary>
    public string? Lead
    {
        get => GetValue(LeadProperty);
        set => SetValue(LeadProperty, value);
    }

    /// <summary>A fixed scope, drawn as a chip beside the title (S8: "All sites", "Your account"). Hidden when empty.</summary>
    public string? ScopeText
    {
        get => GetValue(ScopeTextProperty);
        set => SetValue(ScopeTextProperty, value);
    }

    /// <summary>A scope the user can change (a site or physicist picker), beside the title in place of the chip.</summary>
    public object? Scope
    {
        get => GetValue(ScopeProperty);
        set => SetValue(ScopeProperty, value);
    }

    /// <summary>Secondary buttons (Button.Secondary), between the ⋯ overflow and the Primary button.</summary>
    public object? Secondary
    {
        get => GetValue(SecondaryProperty);
        set => SetValue(SecondaryProperty, value);
    }

    /// <summary>Reloads the page: the first entry of the ⋯ overflow, "Refresh" with F5 beside it.</summary>
    public ICommand? RefreshCommand
    {
        get => GetValue(RefreshCommandProperty);
        set => SetValue(RefreshCommandProperty, value);
    }

    /// <summary>The Primary button's label: the page's one main action ("Add Instrument").</summary>
    public string? PrimaryText
    {
        get => GetValue(PrimaryTextProperty);
        set => SetValue(PrimaryTextProperty, value);
    }

    public LucideIconKind PrimaryIcon
    {
        get => GetValue(PrimaryIconProperty);
        set => SetValue(PrimaryIconProperty, value);
    }

    /// <summary>What the Primary button runs; with none the button is hidden (a page with nothing to create).</summary>
    public ICommand? PrimaryCommand
    {
        get => GetValue(PrimaryCommandProperty);
        set => SetValue(PrimaryCommandProperty, value);
    }

    /// <summary>The key map entry of the primary's key ("Create" gives Ctrl+N); an unknown name throws.</summary>
    public string? PrimaryKey
    {
        get => GetValue(PrimaryKeyProperty);
        set => SetValue(PrimaryKeyProperty, value);
    }

    /// <summary>The Primary button's tooltip without the key; the label when not set.</summary>
    public string? PrimaryTip
    {
        get => GetValue(PrimaryTipProperty);
        set => SetValue(PrimaryTipProperty, value);
    }

    /// <summary>The ⋯ overflow's page entries (MenuItem, Separator): rare and destructive page actions.</summary>
    public AvaloniaList<object> MenuItems { get; } = new();

    /// <summary>What the ⋯ overflow lists: Refresh first (when set), then <see cref="MenuItems"/>.</summary>
    public AvaloniaList<object> OverflowItems { get; } = new();

    /// <summary>The ⋯ button shows: there is a Refresh or at least one page entry.</summary>
    public bool HasOverflow => _hasOverflow;

    /// <summary>The Primary button's tooltip: "Add Instrument (Ctrl+N)".</summary>
    public string? PrimaryToolTip => _primaryToolTip;

    /// <summary>The ⋯ overflow is made here, not in the template, so its items keep the page's data context.</summary>
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<Button>("PART_OverflowButton") is { } overflow)
            overflow.Flyout = new MenuFlyout { ItemsSource = OverflowItems, Placement = PlacementMode.BottomEdgeAlignedRight };
        _bar = e.NameScope.Find<Border>("PART_Bar");
        _hueIcon = e.NameScope.Find<Control>("PART_HueIcon");
        _title = e.NameScope.Find<Control>("PART_Title");
        _actions = e.NameScope.Find<Control>("PART_Actions");
        _content = e.NameScope.Find<Control>("PART_ContentPresenter");
        _stacked = false;
    }

    /// <summary>Whether the actions sit on their own row under the title (the header is too narrow for both on one row).</summary>
    public bool IsStacked => _stacked;

    /// <summary>
    /// A page with many actions on a narrow window: the actions move to a row under the title, so the title is never cut to
    /// nothing. The test is the title's and the actions' full widths against the header's width.
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (_title is not null && _actions is not null && _content is not null && !double.IsInfinity(availableSize.Width))
        {
            _title.Measure(Size.Infinity);
            _actions.Measure(Size.Infinity);
            var icon = 0.0;
            if (_hueIcon is { IsVisible: true })
            {
                _hueIcon.Measure(Size.Infinity);
                icon = _hueIcon.DesiredSize.Width;
            }
            var padding = _bar is null ? 0 : _bar.Padding.Left + _bar.Padding.Right + _bar.BorderThickness.Left + _bar.BorderThickness.Right;
            var spacing = _actions.Parent is Grid grid ? grid.ColumnSpacing * 2 : 0;
            var stacked = icon + _title.DesiredSize.Width + _actions.DesiredSize.Width + spacing + padding > availableSize.Width;
            if (stacked != _stacked)
            {
                _stacked = stacked;
                Grid.SetRow(_actions, stacked ? 1 : 0);
                Grid.SetColumn(_actions, stacked ? 0 : 2);
                Grid.SetColumnSpan(_actions, stacked ? 3 : 1);
                _actions.HorizontalAlignment = stacked ? Avalonia.Layout.HorizontalAlignment.Right : Avalonia.Layout.HorizontalAlignment.Stretch;
                _actions.Margin = stacked ? _content.Margin : default;
                Grid.SetRow(_content, stacked ? 2 : 1);
            }
        }
        return base.MeasureOverride(availableSize);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RefreshCommandProperty)
        {
            _refreshItem.Command = RefreshCommand;
            RebuildOverflow();
        }
        else if (change.Property == PrimaryTextProperty || change.Property == PrimaryKeyProperty || change.Property == PrimaryTipProperty)
        {
            var text = string.IsNullOrWhiteSpace(PrimaryTip) ? PrimaryText : PrimaryTip;
            var tip = string.IsNullOrWhiteSpace(PrimaryKey) || string.IsNullOrWhiteSpace(text) ? text : TipWithKey(text, PrimaryKey);
            SetAndRaise(PrimaryToolTipProperty, ref _primaryToolTip, tip);
        }
    }

    private void RebuildOverflow()
    {
        OverflowItems.Clear();
        if (RefreshCommand is not null)
        {
            OverflowItems.Add(_refreshItem);
            if (MenuItems.Count > 0) OverflowItems.Add(_refreshSeparator);
        }

        OverflowItems.AddRange(MenuItems.ToList());
        SetAndRaise(HasOverflowProperty, ref _hasOverflow, OverflowItems.Count > 0);
    }
}
