using System;
using System.Collections;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using System.Linq;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// A room floor plan (the QC floor plan, the Site Workspace Units tab's Floor Plan view): groups of room tiles, each group
/// in rows. <see cref="Groups"/> holds <see cref="ViewModels.IFloorPlanGroup"/> items whose rows the page cuts to
/// <see cref="Columns"/>; this control sets <see cref="Columns"/> to as many tiles of <c>RoomTileMinWidth</c> as fit its
/// width, so bind it back to the page (<c>Mode=OneWayToSource</c>). <see cref="TileTemplate"/> draws one tile; the tile
/// styles (<c>Button.RoomTile</c>, <c>Border.RoomTileFace</c> and its states) are this control's own.
/// </summary>
public partial class RoomFloorPlan : UserControl
{
    public static readonly StyledProperty<IEnumerable?> GroupsProperty =
        AvaloniaProperty.Register<RoomFloorPlan, IEnumerable?>(nameof(Groups));

    public static readonly StyledProperty<IDataTemplate?> TileTemplateProperty =
        AvaloniaProperty.Register<RoomFloorPlan, IDataTemplate?>(nameof(TileTemplate));

    public static readonly StyledProperty<bool> IsFramedProperty =
        AvaloniaProperty.Register<RoomFloorPlan, bool>(nameof(IsFramed), true);

    public static readonly StyledProperty<int> ColumnsProperty =
        AvaloniaProperty.Register<RoomFloorPlan, int>(nameof(Columns), 1, defaultBindingMode: BindingMode.OneWayToSource);

    public static readonly StyledProperty<bool> IsVirtualizingProperty =
        AvaloniaProperty.Register<RoomFloorPlan, bool>(nameof(IsVirtualizing));

    private static readonly FuncTemplate<Panel?> VirtualPanel = new(() => new VirtualizingStackPanel());
    private readonly ITemplate<Panel?> _stackPanel;

    public RoomFloorPlan()
    {
        InitializeComponent();
        _stackPanel = GroupList.ItemsPanel;
    }

    /// <summary>
    /// Builds only the groups and rows in view (a long floor plan inside a page's scroll, the QC page: QC-09). Off by default:
    /// a short plan, and code that looks a tile up by its container, keep every tile built.
    /// </summary>
    public bool IsVirtualizing
    {
        get => GetValue(IsVirtualizingProperty);
        set => SetValue(IsVirtualizingProperty, value);
    }

    /// <summary>The groups (<see cref="ViewModels.IFloorPlanGroup"/>), in order.</summary>
    public IEnumerable? Groups
    {
        get => GetValue(GroupsProperty);
        set => SetValue(GroupsProperty, value);
    }

    /// <summary>Draws one tile; a <c>Button.RoomTile</c> around a <c>Border.RoomTileFace</c> takes the shared look.</summary>
    public IDataTemplate? TileTemplate
    {
        get => GetValue(TileTemplateProperty);
        set => SetValue(TileTemplateProperty, value);
    }

    /// <summary>Each group is a panel with a header (true, the default), or a banded group heading over its tiles (false).</summary>
    public bool IsFramed
    {
        get => GetValue(IsFramedProperty);
        set => SetValue(IsFramedProperty, value);
    }

    /// <summary>Tiles per row: as many as fit the width at <c>RoomTileMinWidth</c>, at least one.</summary>
    public int Columns
    {
        get => GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == GroupsProperty) GroupList.ItemsSource = change.GetNewValue<IEnumerable?>();
        else if (change.Property == IsFramedProperty) FitColumns(Bounds.Width);
        else if (change.Property == IsVirtualizingProperty)
        {
            var on = change.GetNewValue<bool>();
            GroupList.ItemsPanel = on ? VirtualPanel : _stackPanel;
            GroupList.Classes.Set("Virtual", on);
        }
    }

    /// <summary>
    /// Builds and scrolls to the group whose row shows a detail (a virtualised plan builds only the groups in view); false
    /// when no row shows one.
    /// </summary>
    public bool ShowDetailGroup()
    {
        if (Groups is null) return false;
        var index = 0;
        foreach (var group in Groups)
        {
            if (group is IFloorPlanGroup g && g.Rows.OfType<IFloorPlanRow>().Any(r => r.HasDetail))
            {
                GroupList.ScrollIntoView(index);
                GroupList.UpdateLayout();
                return true;
            }
            index++;
        }
        return false;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.WidthChanged) FitColumns(e.NewSize.Width);
    }

    /// <summary>The tiles per row for <paramref name="width"/>: the width inside a framed group's padding over a tile and its gap.</summary>
    internal void FitColumns(double width)
    {
        if (width <= 0) return;
        var min = Resource("RoomTileMinWidth", 280d);
        var gap = Resource("SpaceMd", 12d);
        if (IsFramed && this.TryFindResource("SectionPadding", ActualThemeVariant, out var p) && p is Thickness padding)
            width -= padding.Left + padding.Right;
        Columns = FitCount(width, min, gap);
    }

    /// <summary>How many tiles of <paramref name="min"/> with <paramref name="gap"/> between them fit <paramref name="width"/> (at least one).</summary>
    internal static int FitCount(double width, double min, double gap) => Math.Max(1, (int)((width + gap) / (min + gap)));

    private double Resource(string key, double fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is double d ? d : fallback;
}
